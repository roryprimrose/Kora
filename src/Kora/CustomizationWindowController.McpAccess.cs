using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Mcp;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private CancellationTokenSource? mcpAccessCancellation;

    private void StartMcpAccess(McpDisplayedServer server, McpAccessAction action)
    {
        if (window is not { } opened || !Eligible() || opened.Kind != CustomizationKind.McpServer
            || opened.IsKnowledgeSourcesSelected) { return; }
        if (busy)
        {
            opened.Status.Text = "Wait for the current operation or cancel its review.";
            return;
        }
        if (mcpConversation is not { } conversation || mcpConfiguration is null || lifetime is not { } ownedLifetime
            || !displayedServers.TryGetValue(server.View.ServerId, out var current) || !ReferenceEquals(current, server)
            || server.AccessAction != action || server.SourceRevision != mcpConfiguration.SourceControlRevision(server.View.ServerId)
            || HostActivity.Current is { Request.Origin: not RequestOrigin.LocalUi })
        {
            opened.Status.Text = "This MCP access action is no longer available. Choose Refresh and use the current server row.";
            return;
        }
        RetireVoiceTarget();
        active = RunMcpAccess(opened, server, action, conversation, ownedLifetime.Token);
    }

    private async Task RunMcpAccess(CustomizationView opened, McpDisplayedServer server, McpAccessAction action,
        SessionConversationService conversation, CancellationToken lifetimeToken)
    {
        var native = opened.CapturePresentation();
        var input = main.CaptureInstructionEditorEligibility();
        var owner = ownerRevision;
        var revision = Interlocked.Read(ref capabilityPresentationRevision);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
        var token = cancellation.Token;
        // The service also checks admission off the dispatcher, including while the browser is open.
        bool Presented() => native() && input() && ownsHost() && owner == ownershipRevision();
        bool Admitted() => !token.IsCancellationRequested && revision == Interlocked.Read(ref capabilityPresentationRevision)
            && Presented();
        var approved = action == McpAccessAction.SignOut;
        var declined = false;
        async Task<string?> Present(McpAccessReview review, CancellationToken reviewToken)
        {
            if (!Dispatcher.UIThread.CheckAccess())
            { return await Dispatcher.UIThread.InvokeAsync(() => Present(review, reviewToken)); }
            if (!Admitted()) { return null; }
            if ((action == McpAccessAction.Check && review.Issuer is not null)
                || (action == McpAccessAction.SignIn && review.Issuer is null) || action == McpAccessAction.SignOut)
            { throw new InvalidOperationException("The requested access review does not match the MCP action."); }
            var answer = await opened.ReviewMcpAccess(review, Admitted, reviewToken);
            approved = answer is not null && Admitted();
            declined = !approved;
            if (approved)
            {
                opened.Status.Text = action == McpAccessAction.SignIn
                    ? "Complete sign-in in your browser. To stop waiting, choose Cancel MCP access here."
                    : "Checking whether this server needs sign-in. No tools are being discovered or run.";
            }
            return approved ? answer : null;
        }

        SupersedeObservation();
        busy = true;
        mcpAccessCancellation = cancellation;
        opened.SetMcpAccessPending(true);
        opened.Status.Text = action == McpAccessAction.SignOut
            ? "Removing Kora's saved sign-in from this device. This does not sign you out in the browser."
            : "Opening an MCP access review. Nothing is approved until you choose to continue.";
        using var activity = HostActivity.BeginOperation(HostActivityLayer.Desktop, HostOperation.Request, RequestOrigin.LocalUi);
        try
        {
            RequireCurrent(Admitted, token);
            var result = await conversation.ChangeMcpAccessAsync(server.View.ServerId, action, Present, Admitted, token);
            token.ThrowIfCancellationRequested();
            if (!Admitted())
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            if (declined)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                opened.Status.Text = "MCP access review cancelled.";
                return;
            }
            // After local removal, only a challenge for the current source revision offers Sign in.
            var observed = action == McpAccessAction.SignOut ? conversation.ReadMcpAccess(server.View.ServerId) : result;
            displayedServers[server.View.ServerId] = server with { AccessStatus = observed };
            Interlocked.Increment(ref capabilityPresentationRevision);
            var completed = approved && (action switch
            {
                McpAccessAction.Check => result is McpAccessStatus.Public or McpAccessStatus.SignInRequired,
                McpAccessAction.SignIn => result == McpAccessStatus.SignedIn,
                McpAccessAction.SignOut => result is McpAccessStatus.Unknown or McpAccessStatus.SignInRequired
                    or McpAccessStatus.Public or McpAccessStatus.Unsupported,
                _ => false,
            });
            activity.Complete(completed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            RenderCapabilitySnapshot();
            opened.Status.Text = action switch
            {
                McpAccessAction.SignOut when completed =>
                    "Kora's saved sign-in was removed from this device. This does not sign you out in the browser.",
                McpAccessAction.SignOut =>
                    "Kora couldn't confirm that the saved sign-in was removed. Use Sign out on the current server row to remove it locally.",
                McpAccessAction.SignIn when !completed && result != McpAccessStatus.Unknown =>
                    "Kora couldn't confirm sign-in. If the server changed, choose Refresh and Check access before signing in again.",
                _ => McpAccessPresentation.StatusText(result, server.IsEffective),
            };
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            if (Presented())
            { opened.Status.Text = "MCP access was cancelled. No new access is confirmed. Choose Refresh to see the current sign-in state."; }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or NotSupportedException or HttpRequestException)
        {
            activity.Complete(HostOperationOutcome.Failed);
            CustomizationFailed(logger, exception.GetType().Name);
            if (Presented())
            {
                opened.Status.Text = action == McpAccessAction.SignIn
                    ? "Kora couldn't confirm sign-in. Choose Refresh, then Check access if the server changed."
                    : "Kora couldn't confirm the MCP access change. Choose Refresh to see the current sign-in state.";
            }
        }
        finally
        {
            mcpAccessCancellation = null;
            busy = false;
            if (ReferenceEquals(window, opened)) { opened.SetMcpAccessPending(false); }
            PublishVoiceTarget();
            ScheduleLiveInventory();
        }
    }

    private void CancelMcpAccess() => mcpAccessCancellation?.Cancel();
}
