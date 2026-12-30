using Kora.Application.Configuration;
using Kora.Application.Mcp;
using Kora.Application.Presentation;
using Kora.Core.Mcp;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private IReadOnlyList<McpServerConfigurationSummary> mcpServers = [];
    private IReadOnlyList<McpAccountChoice> mcpAccounts = [];
    private McpServerConfigurationSummary? mcpServer;
    private McpAccountChoice? mcpAccount;
    private long mcpSelectionRevision;
    private long mcpOptionsEpoch = -1;
    private long mcpOptionsControl;
    private bool stagedMcpAccounts;
    private string? mcpOptionsIssue;
    private sealed class McpOptionsException(string message, Exception inner) : InvalidOperationException(message, inner);
    private CancellationTokenSource? mcpCancellation;
    private McpModelResult? observedMcpResult;
    private McpModelResult? mcpResult
    {
        get => observedMcpResult;
        set
        {
            RetireMcpResultFollowUp();
            RetireMcpContent();
            if (value is null)
            {
                mcpResultCapture.Retire();
            }
            observedMcpResult = value;
        }
    }
    private Kora.Core.Hosting.HostRequest? mcpResultRequest;
    private long observedMcpControl;
    private long mcpResultControl
    {
        get => observedMcpControl;
        set { observedMcpControl = value; CaptureMcpResultFollowUp(); }
    }

    private McpApprovalPresenter? mcpPresenter;
    internal McpApprovalPresenter? McpPresenter
    {
        get => mcpPresenter is null ? null : PresentMcpAndCaptureMappingAsync;
        set => mcpPresenter = value;
    }
    internal McpToolSelector? McpSelector { get; set; }
    internal McpArgumentsPresenter? McpInput { get; set; }
    internal McpCapabilitySelector? McpCapabilitySelector { get; set; }
    internal McpContentInputPresenter? McpContentInput { get; set; }
    internal Func<McpCapabilityInventory, Func<bool>, CancellationToken, Task<McpCapabilityChange?>>? McpCapabilityManager { get; set; }
    internal Action<McpCapabilityInventory>? McpCapabilityObserved { get; set; }
    private Task explicitMcpOperation = Task.CompletedTask;
    private bool HasCurrentMcpOptions => !closed && access.CanInspect && access.CanControl
        && mcpOptionsControl == access.ControlRevision && mcpOptionsEpoch == selectionEpoch;
    public IReadOnlyList<McpServerConfigurationSummary> McpServers => HasCurrentMcpOptions ? mcpServers : [];
    public IReadOnlyList<McpAccountChoice> McpAccounts => HasCurrentMcpOptions ? mcpAccounts : [];
    public bool IsMcpActive => mcpCancellation is not null;
    public bool NeedsMcpAccounts => SelectedMcpServer?.IsHttps == true && McpAccounts.Count == 0;
    public bool CanChooseMcpAction => SelectedMcpServer?.Transport is "stdio"
        || SelectedMcpServer?.Transport is "http" && SelectedMcpAccount is not null;
    public string McpOptionsHint => mcpOptionsIssue ?? (SelectedMcpServer?.Transport switch
    {
        "stdio" => "This server runs a program on your PC without a sandbox. Review the program and its access before you allow it.",
        "http" when SelectedMcpServer?.IsHttps != true => "Kora requires HTTPS. Choose a server with a secure address.",
        "http" when NeedsMcpAccounts => "Choose Show access to see how to connect. To check access or sign in, open Customizations > MCP Servers.",
        "http" => "Choose how to access this server, then choose an action. Choosing access doesn't connect.",
        _ => "Choose an included MCP server. Choosing a server doesn't connect or run a tool.",
    });
    public string McpResultText => HasCurrentMcpOptions && mcpResult is { } result
        && mcpResultControl == access.ControlRevision && mcpResultRequest?.SessionId == selected?.Authority.SessionId
        ? "Observed external tool: " + result.ToolId + "\nObserved: " + LocalTimeDisplay.Format(result.ObservedAt)
            + "\nResult from the tool (Kora doesn't follow instructions in it):\n" + result.Text
            + (result.StructuredJson is null ? string.Empty : "\nStructured data:\n" + result.StructuredJson)
        : string.Empty;
    public McpServerConfigurationSummary? SelectedMcpServer
    {
        get => HasCurrentMcpOptions ? mcpServer : null;
        set
        {
            if (ReferenceEquals(mcpServer, value)) { return; }
            mcpServer = value;
            if (stagedMcpAccounts)
            {
                mcpAccounts = [];
                mcpOptionsIssue = null;
                OnPropertyChanged(nameof(McpAccounts));
            }
            SelectedMcpAccount = null;
            mcpResult = null;
            OnPropertyChanged(nameof(McpResultText));
            Interlocked.Increment(ref mcpSelectionRevision);
            OnPropertyChanged();
            NotifyMcpChoices();
        }
    }
    public McpAccountChoice? SelectedMcpAccount
    {
        get => HasCurrentMcpOptions ? mcpAccount : null;
        set
        {
            if (ReferenceEquals(mcpAccount, value)) { return; }
            mcpAccount = value;
            mcpResult = null;
            OnPropertyChanged(nameof(McpResultText));
            Interlocked.Increment(ref mcpSelectionRevision);
            OnPropertyChanged();
            NotifyMcpChoices();
        }
    }

    internal ConversationMcpSourceSelection? CaptureConversationMcpSource(Kora.Core.Hosting.HostId<Kora.Core.Hosting.SessionIdentity> session)
    {
        if (selected?.Authority.SessionId != session || SelectedMcpServer is not { } server
            || server.Transport is not "stdio" && SelectedMcpAccount is null)
        { return null; }
        var revision = mcpSelectionRevision;
        var epoch = selectionEpoch;
        return new(server.Id, SelectedMcpAccount?.Reference, () => HasCurrentMcpOptions
            && selected?.Authority.SessionId == session && selectionEpoch == epoch && mcpSelectionRevision == revision);
    }

    private void NotifyMcpChoices()
    {
        OnPropertyChanged(nameof(NeedsMcpAccounts));
        OnPropertyChanged(nameof(CanChooseMcpAction));
        OnPropertyChanged(nameof(McpOptionsHint));
    }

    internal void RetireMcpOptions()
    {
        mcpOptionsEpoch = -1;
        Interlocked.Increment(ref mcpSelectionRevision);
        mcpServer = null;
        mcpAccount = null;
        mcpServers = [];
        mcpAccounts = [];
        mcpOptionsIssue = null;
        mcpResult = null;
        OnPropertyChanged(nameof(SelectedMcpServer));
        OnPropertyChanged(nameof(SelectedMcpAccount));
        OnPropertyChanged(nameof(McpServers));
        OnPropertyChanged(nameof(McpAccounts));
        OnPropertyChanged(nameof(McpResultText));
        NotifyMcpChoices();
    }

    internal Func<bool> CaptureMcpSelection()
    {
        var revision = mcpSelectionRevision;
        var cancellation = mcpCancellation;
        return () => revision == mcpSelectionRevision && ReferenceEquals(cancellation, mcpCancellation);
    }

    public Task ReadMcpOptionsAsync(bool includeAccounts = true) => RunConversationAsync(async (_, live) =>
    {
        RetireMcpOptions();
        stagedMcpAccounts = !includeAccounts;
        try { mcpServers = conversation!.ReadMcpServers(); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            throw new McpOptionsException("Couldn't read the server list. Check MCP Servers in Customizations before reopening Tools.", exception);
        }
        if (!live()) { throw new OperationCanceledException("The exact MCP session presentation changed."); }
        mcpOptionsEpoch = selectionEpoch;
        mcpOptionsControl = access.ControlRevision;
        if (mcpServers.Count == 0)
        { mcpOptionsIssue = "No MCP servers are included. Check MCP Servers in Customizations before reopening Tools."; }
        OnPropertyChanged(nameof(McpServers));
        if (includeAccounts && mcpServers.Any(server => server.Transport is "http"))
        { await LoadMcpAccountsAsync(live); }
        if (includeAccounts) { conversationStatus = McpOptionsHint; }
    });

    internal Task ReadSelectedMcpAccountsAsync() => RunConversationAsync((_, live) =>
        NeedsMcpAccounts ? LoadMcpAccountsAsync(live)
            : throw new ConversationRecoveryException("Choose an online server before loading accounts."));

    private async Task LoadMcpAccountsAsync(Func<bool> live)
    {
        var current = CaptureMcpSelection();
        const string unavailable = "No access is ready for this server. In Customizations > MCP Servers, choose Check access or Sign in.";
        IReadOnlyList<McpAccountChoice> accounts;
        try { accounts = await conversation!.ReadMcpAccountsAsync(lifetime.Token, SelectedMcpServer?.Id); }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!live() || !current()) { throw new OperationCanceledException("The account request is no longer current.", exception); }
            throw new McpOptionsException("Couldn't read saved HTTPS access. Check the server in Customizations > MCP Servers. Nothing connected.", exception);
        }
        if (!live() || !current()) { return; }
        mcpAccounts = accounts;
        mcpOptionsIssue = McpAccounts.Count == 0 ? unavailable : null;
        OnPropertyChanged(nameof(McpAccounts));
        NotifyMcpChoices();
    }

    public async Task<Kora.Core.Conversation.ConversationMessage?> SubmitMcpConversationAsync(string? originalBody = null,
        Kora.Core.Hosting.RequestOrigin origin = Kora.Core.Hosting.RequestOrigin.LocalUi, Func<bool>? admitted = null)
    {
        if (mcpCancellation is not null || !(originalBody is null ? CanSubmitConversation : CanCompose))
        {
            conversationStatus = $"{AssistantNameDisplay.Current.Name} couldn't use the tool because something else is already running in this conversation. Try again when it finishes.";
            NotifyConversation();
            return null;
        }
        var previous = completedConversationMessage;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        mcpResult = null;
        OnPropertyChanged(nameof(McpResultText));
        mcpCancellation = cancellation;
        OnPropertyChanged(nameof(IsMcpActive));
        try
        {
            await SubmitConversationCoreAsync(allowQuestion: false, useMcp: true, mcpToken: cancellation.Token,
                mcpBody: originalBody, mcpOrigin: origin, mcpCallerAdmission: admitted);
            return ReferenceEquals(previous, completedConversationMessage) ? null : completedConversationMessage;
        }
        finally
        {
            mcpCancellation = null;
            OnPropertyChanged(nameof(IsMcpActive));
        }
    }

    public async Task CancelMcpConversationAsync()
    {
        try
        {
            if (explicitMcpOperation.IsCompleted && CanCancelRunningConversation) { await CancelRunningConversationAsync(); }
            else if (mcpCancellation is { } cancellation) { await cancellation.CancelAsync(); }
#pragma warning disable VSTHRD003 // Joins this presenter's exact already-owned MCP operation, including cancellation-ignoring transport work.
            await explicitMcpOperation;
#pragma warning restore VSTHRD003
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            conversationStatus = $"{AssistantNameDisplay.Current.Name} isn't sure the tool stopped. Check the conversation before trying again.";
            NotifyConversation();
        }
    }

    public Task InvokeSelectedMcpAsync(Kora.Core.Hosting.RequestOrigin origin = Kora.Core.Hosting.RequestOrigin.LocalUi,
        Func<bool>? admitted = null)
    {
        if (IsMcpActive || !CanCompose) { return Task.CompletedTask; }
        explicitMcpOperation = InvokeSelectedMcpCoreAsync(origin, admitted);
        return explicitMcpOperation;
    }

    private async Task InvokeSelectedMcpCoreAsync(Kora.Core.Hosting.RequestOrigin origin, Func<bool>? admitted)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        mcpCancellation = cancellation;
        mcpResult = null;
        OnPropertyChanged(nameof(IsMcpActive));
        OnPropertyChanged(nameof(McpResultText));
        try
        {
            await RunConversationAsync(async (target, live) =>
            {
                var server = SelectedMcpServer ?? throw new InvalidOperationException("Select an exact app-included MCP server.");
                var selection = mcpSelectionRevision;
                bool Current() => live() && (admitted?.Invoke() ?? true) && mcpSelectionRevision == selection;
                var identity = await conversation!.ResolveMcpIdentityAsync(server.Id, SelectedMcpAccount?.Reference, cancellation.Token);
                if (!Current()) { throw new OperationCanceledException("The original MCP selection changed.", cancellation.Token); }
                var result = await conversation!.InvokeMcpAsync(target, server.Id, identity,
                    McpPresenter ?? throw new InvalidOperationException("Native MCP review is unavailable."),
                    McpSelector ?? throw new InvalidOperationException("Native MCP selection is unavailable."),
                    McpInput ?? throw new InvalidOperationException("Native schema-bound MCP input is unavailable."),
                    Current, cancellation.Token, origin);
                if (!Current())
                { throw new OperationCanceledException("The original MCP presentation was retired."); }
                mcpResult = result.Result;
                mcpResultRequest = result.Request;
                mcpResultControl = access.ControlRevision;
                conversationStatus = "Tool result: " + result.Outcome + "."
                    + (result.DurableState == Kora.Core.Hosting.HostTaskState.Unknown
                        ? $" {AssistantNameDisplay.Current.Name} isn't sure whether the tool finished its work. Check before running it again." : string.Empty);
                OnPropertyChanged(nameof(McpResultText));
            }, submission: true, origin: origin);
        }
        finally
        {
            mcpCancellation = null;
            OnPropertyChanged(nameof(IsMcpActive));
        }
    }
}