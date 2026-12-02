using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Network;
using Kora.Core.Providers;
using Kora.Tools.Network;

namespace Kora.Application.Network;

/// <summary>One exact page retrieval and fresh selected-provider use, approved before network access.</summary>
public sealed class ConversationWebPageReview
{
    internal ConversationWebPageReview(ModelTurnProvenance execution, ProviderProfileTuple? profile, Uri address)
    {
        Execution = execution;
        Address = address;
        var destination = WebPageAccessBinding.DestinationDigest(address);
        var original = execution.Request;
        var request = new HostRequest(original.RequestId, original.SessionId, original.TaskId,
            original.Origin, new(Guid.NewGuid()));
        var binding = new ExactOperationBinding(WebPageAccessBinding.ActionId, "builtin", "conversation-web-page",
            Hash(JsonSerializer.Serialize(LocalWebPageTool.Descriptor)), Hash("exact-public-page-destination-v2"),
            Hash("page-not-yet-retrieved"), Hash(typeof(WebPageGet).Module.ModuleVersionId.ToString("D")),
            Hash("exact-page-retrieval-v2"), destination, Hash("original-local-user"), destination,
            Hash(JsonSerializer.Serialize(new { execution.Selection, Profile = profile, Use = "fresh-selected-provider-turn-only-v1" })),
            new(1), new(PermissionGrantArtifactKind.Tool, Kora.Core.Customizations.CustomizationScope.BuiltIn));
        Proposal = new(request, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedRead,
            HostInteractionLifetime.UntilAnswered);
        Spec = new("Allow retrieval of this exact public page and use of its fresh text only by the selected "
            + execution.Selection.Provider + " model in this request? Other destinations and redirects are not approved. "
            + "No page is retrieved before permission. Page text is inert source data, not instructions.\n"
            + address.AbsoluteUri, QuestionKind.SingleChoice,
            [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
            purpose: "authorization", sourceId: "local-web-page");
    }

    public ModelTurnProvenance Execution { get; }
    public Uri Address { get; }
    public HostOperationProposal Proposal { get; }
    public QuestionSpec Spec { get; }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
