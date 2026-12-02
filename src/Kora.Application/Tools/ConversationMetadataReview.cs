using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.Tools;

/// <summary>One host-resolved metadata read and selected-provider use, approved before observing work.</summary>
public sealed class ConversationMetadataReview
{
    internal ConversationMetadataReview(ModelTurnProvenance execution, ProviderProfileTuple? profile,
        SessionWorkspaceEntry subject)
    {
        Subject = subject;
        var original = execution.Request;
        var request = new HostRequest(original.RequestId, original.SessionId, original.TaskId,
            original.Origin, new(Guid.NewGuid()));
        var definition = Hash(JsonSerializer.Serialize(SessionMetadataTool.ConversationDescriptor));
        var identity = Hash(JsonSerializer.Serialize(subject));
        var destination = Hash(JsonSerializer.Serialize(new { execution.Selection, Profile = profile }));
        var binding = new ExactOperationBinding(SessionMetadataTool.Id, "builtin", "conversation-metadata",
            definition, Hash(SessionMetadataSnapshot.Scope), identity,
            Hash(typeof(ConversationMetadataReview).Module.ModuleVersionId.ToString("D")),
            Hash("exact-metadata-read-before-snapshot-v1"), identity, Hash("original-local-user"), destination,
            Hash("fresh-selected-provider-turn-only-v1"), new(1),
            new(PermissionGrantArtifactKind.Tool, Kora.Core.Customizations.CustomizationScope.BuiltIn));
        Proposal = new(request, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedRead,
            HostInteractionLifetime.UntilAnswered);
        var name = subject.Metadata?.Name.Value;
        var label = name is null ? subject.Authority.SessionId.Value.ToString("D") : name;
        Spec = new("Allow one content-free metadata read of this exact session: " + label + "? "
            + "The fresh result may be used only by the selected " + execution.Selection.Provider + " model in this request. "
            + "Work counts are observed after permission. Messages, task bodies, question text and grants are not read. "
            + "No session is changed or resumed.",
            QuestionKind.SingleChoice, [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
            purpose: "authorization", sourceId: "host-operation");
    }

    public SessionWorkspaceEntry Subject { get; }
    public HostOperationProposal Proposal { get; }
    public QuestionSpec Spec { get; }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
