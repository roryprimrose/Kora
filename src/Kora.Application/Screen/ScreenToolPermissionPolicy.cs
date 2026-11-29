using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.Screen;

/// <summary>
/// Acquires one exact grant per screen/inventory tool and destination provider before any native access.
/// A grant for one tool or provider never authorizes another. The permission card has no time limit: it retires only
/// when answered or when its owner loses the request, session or turn.
/// </summary>
public sealed class ScreenToolPermissionPolicy(IHostInteractionStore store, ISessionWorkspaceStore workspace, TimeProvider time)
{
    private ScreenToolPermissionPresenter? present;

    public void BindPresenter(ScreenToolPermissionPresenter presenter) =>
        Volatile.Write(ref present, presenter ?? throw new ArgumentNullException(nameof(presenter)));

    internal async Task<SessionPermissionAdmission?> AcquireAsync(string toolId, ModelProviderIdentity destination,
        Func<bool> current, CancellationToken token)
    {
        var binding = CreateBinding(toolId, destination);
        var presenter = Volatile.Read(ref present);
        var host = HostActivity.RequireCurrent();
        var request = host.Request;
        if (presenter is null || !ClipboardCommand.IsDeliberateOrigin(request.Origin) || !current()) { return null; }
        var session = await workspace.ReadMetadataAsync(request.SessionId, token).ConfigureAwait(false);
        if (!current() || !session.Authority.IsActive || session.Authority.SessionId != request.SessionId) { return null; }
        var use = new HostRequest(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid()));
        using var activity = HostActivity.BeginRoot(use, HostActivityLayer.Application, HostOperation.Policy,
            [new ActivityLink(host.Activity!.Context)]);
        var proposal = new HostOperationProposal(use, new(Guid.NewGuid()), new(1), binding,
            HostOperationEffect.BoundedRead, HostInteractionLifetime.UntilAnswered);
        var decision = await presenter(proposal, session.Authority.Generation, current, token).ConfigureAwait(false);
        if (!current() || decision is not { Outcome: HostInteractionOutcome.Consumed, Admission: { } admitted }
            || admitted.Proposal != proposal
            || !(admitted.Basis == SessionPermissionBasis.ApproveAll && decision.Grant is null && admitted.GrantId is null
                || admitted.Basis == SessionPermissionBasis.ExistingGrant && decision.Grant is { } grant
                    && admitted.GrantId == grant.Id && admitted.GrantRevision == grant.Revision
                    && grant.ApprovedProposal.Binding == proposal.Binding
                    // Activated voice can create only Once/This session grants, through the exact spoken-approval route.
                    && grant.CreatorChannel is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        {
            activity.Complete(HostOperationOutcome.Failed);
            return null;
        }
        var dispatched = await new HostAuthorizationService(store, time).DispatchAsync(use, admitted, token).ConfigureAwait(false);
        if (!current() || dispatched is not { Outcome: HostInteractionOutcome.Consumed, Admission: { } receipt })
        {
            activity.Complete(HostOperationOutcome.Failed);
            return null;
        }
        activity.Complete(HostOperationOutcome.Completed);
        return receipt;
    }

    /// <summary>Revalidates an admission immediately before disclosure; revoked or expired authority throws.</summary>
    internal async Task ValidateAsync(SessionPermissionAdmission receipt, CancellationToken token)
    {
        var host = HostActivity.RequireCurrent();
        var use = receipt.Proposal.Request;
        using var activity = HostActivity.BeginRoot(use, HostActivityLayer.Application, HostOperation.Policy,
            [new ActivityLink(host.Activity!.Context)]);
        var decision = await new HostAuthorizationService(store, time).ValidateAdmissionAsync(use, receipt, token)
            .ConfigureAwait(false);
        if (decision.Outcome != HostInteractionOutcome.Approved)
        {
            activity.Complete(HostOperationOutcome.Failed);
            throw new InvalidOperationException("The exact screen tool permission was revoked, expired or retired.");
        }
        activity.Complete(HostOperationOutcome.Completed);
    }

    public static ExactOperationBinding CreateBinding(string toolId, ModelProviderIdentity destination)
    {
        if (!Enum.IsDefined(destination)) { throw new ArgumentOutOfRangeException(nameof(destination)); }
        var actionId = ScreenTools.GrantActionId(toolId);
        // A reusable grant covers this built-in operation for one destination provider, never captured content.
        var definition = Hash("builtin." + actionId + ".v1");
        return new(actionId, "builtin", "screen", definition, definition, definition,
            Hash(typeof(ScreenToolPermissionPolicy).Module.ModuleVersionId.ToString("D")),
            Hash("model-tool-request"), Hash(toolId), Hash("original-local-user"),
            Hash("model:" + destination.ToString().ToLowerInvariant()), Hash("volatile-model-turn-retained-session"), new(1),
            new(PermissionGrantArtifactKind.Tool, Kora.Core.Customizations.CustomizationScope.BuiltIn));
    }

    /// <summary>The permission card's question source for one tool; spoken approval requires the exact pairing.</summary>
    public static string QuestionSourceId(string toolId) => ScreenTools.GrantActionId(toolId).Replace('.', '-');

    /// <summary>Whether <paramref name="sourceId"/> is the exact card source for the screen tool bound by <paramref name="proposal"/>.</summary>
    public static bool IsQuestionSource(string? sourceId, HostOperationProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        return TryDescribe(proposal.Binding, out var toolId, out _)
            && string.Equals(sourceId, QuestionSourceId(toolId), StringComparison.Ordinal);
    }

    /// <summary>Recovers the tool and destination for an exact binding created by this policy.</summary>
    public static bool TryDescribe(ExactOperationBinding binding, out string toolId, out ModelProviderIdentity destination)
    {
        ArgumentNullException.ThrowIfNull(binding);
        foreach (var descriptor in ScreenTools.Descriptors)
        {
            foreach (var provider in Enum.GetValues<ModelProviderIdentity>())
            {
                if (binding == CreateBinding(descriptor.Id, provider))
                {
                    toolId = descriptor.Id;
                    destination = provider;
                    return true;
                }
            }
        }
        toolId = string.Empty;
        destination = default;
        return false;
    }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
