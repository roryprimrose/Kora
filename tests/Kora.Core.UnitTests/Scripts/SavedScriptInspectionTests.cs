using System.Security.Cryptography;
using System.Text;

using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Scripts;

namespace Kora.Core.UnitTests.Scripts;

public sealed class SavedScriptInspectionTests
{
    private const string Source = "  'original'\r\n";

    [Fact]
    public void An_active_session_choice_requires_the_same_live_session_and_generation()
    {
        var proposal = Proposal();
        var session = proposal.Request.SessionId;
        var grant = new OperationGrant(new(Guid.NewGuid()), new(1), proposal, OperationGrantScope.Session,
            new(1), RequestOrigin.LocalUi, DateTimeOffset.UnixEpoch);
        var current = new ExactGrantInspection("store", grant, new(session, new(1), true), false);
        SavedScriptInspection.IsCurrent(current, session).Should().BeTrue();
        SavedScriptInspection.IsCurrent(current, null).Should().BeFalse();
        SavedScriptInspection.IsCurrent(current, new HostId<SessionIdentity>(Guid.NewGuid())).Should().BeFalse();
        foreach (var stale in new[]
        {
            current with { OriginSessionRemoved = true },
            current with { OriginSession = null },
            current with { OriginSession = new(session, new(1), false) },
            current with { OriginSession = new(session, new(2), true) },
            current with { Grant = grant.Revoke("ended") },
            current with { Grant = grant with { Scope = OperationGrantScope.Once } },
        })
        {
            SavedScriptInspection.IsCurrent(stale, session).Should().BeFalse();
        }
    }

    [Fact]
    public void Changed_content_or_attribution_cannot_be_disclosed_as_the_reviewed_script()
    {
        var proposal = Proposal();
        var script = new SavedScriptInspection(Source, "model-a", "Display a value.", "Claude");
        script.Validate(proposal);
        script.ToString().Should().NotContain(Source).And.NotContain(script.Purpose);
        foreach (var invalid in new[]
        {
            script with { ScriptText = Source.Trim() },
            script with { ScriptText = Source.ReplaceLineEndings("\n") },
            script with { ScriptText = "" },
            script with { ScriptText = new string('a', 32769) },
            script with { Model = "" },
            script with { Model = new string('a', 129) },
            script with { Model = "untrusted\nmodel" },
            script with { Writer = "another model" },
            script with { Writer = "" },
            script with { Writer = new string('a', 129) },
            script with { Writer = "model\t" },
            script with { Purpose = "Another purpose." },
            script with { Purpose = "" },
            script with { Purpose = new string('a', 201) },
            script with { Purpose = "untrusted\npurpose" },
        })
        {
            invalid.Invoking(item => item.Validate(proposal)).Should().Throw<InvalidDataException>();
        }
    }

    private static HostOperationProposal Proposal()
    {
        var root = HostRequest.Create(RequestOrigin.LocalUi);
        var request = new HostRequest(root.RequestId, root.SessionId, root.TaskId, root.Origin, new(Guid.NewGuid()));
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Source)));
        var binding = new ExactOperationBinding("script.run", "script-host", "model-script." + digest[..32],
            digest, digest, digest, digest, digest, digest, digest, digest, digest, new(1),
            new(PermissionGrantArtifactKind.Tool, label: "Script written by Claude: \"Display a value.\""));
        return new(request, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedWrite, DateTimeOffset.MaxValue);
    }
}
