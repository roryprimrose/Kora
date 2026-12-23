using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Interaction;
using Kora.Application.Mcp;
using Kora.Application.Screen;
using Kora.Application.Scripts;
using Kora.Core.Scripts;
using Kora.Application.Skills;
using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Mcp;
using Kora.Core.Network;
using Kora.Core.Tools;
using Kora.Core.Skills;

namespace Kora.Application.UnitTests.Interaction;

[Collection("Host tracing")]
public sealed class SpokenApprovalReadbackTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PolicyExplanationSpeaksOnlyTheDisplayedReasonAndNeverPayloadOrGrantIdentity(bool grant)
    {
        using var f = new InteractionFixture();
        f.ChangeProposal(Kora.Application.Context.ClipboardPermissionSourceUsePolicy.CreateReadBinding());
        var question = (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request,
            new("private request C:\\Secret", QuestionKind.SingleChoice, [new("once", "Once")],
                purpose: "authorization", sourceId: "clipboard-read"), CancellationToken.None))).Question!;
        var explanation = new PendingOperationExplanation(question.Key, question.SessionGeneration,
            question.ExpiresAt, question.Proposal!, Kora.Core.Authorization.SessionPermission.SessionPermissionPolicy.Default(f.Store.Snapshot.Session),
            f.Store.Snapshot.Policy, grant ? new(new(Guid.NewGuid()), new(1), question.Proposal!,
                OperationGrantScope.Session, question.SessionGeneration, RequestOrigin.LocalUi, f.Time.Now) : null);
        var readback = SpokenApprovalReadback.ForPolicyExplanation(question, explanation);
        readback.Text.Should().Be("Explanation only. The built-in clipboard read shows plain text in a temporary native preview. "
            + "Session permission level: Review all. "
            + (grant ? "A matching exact Session grant was observed. It has not been reserved or consumed."
                : "No applicable exact grant was observed. This read still needs Once, This session or Always approval.")
            + " Exact clipboard-read permission is required independently of the session level. "
            + "No clipboard content has been read. This explanation gives no permission to run the action or use the content in a model, speech or history.");
        readback.Text.Should().Contain("temporary native preview").And.Contain("Review all")
            .And.NotContain(question.Spec.Text).And.NotContain(question.Key.QuestionId.Value.ToString());
        if (explanation.ApplicableGrant is { } exact)
        { readback.Text.Should().Contain("Session grant").And.NotContain(exact.Id.Value.ToString()); }
        else { readback.Text.Should().Contain("No applicable exact grant"); }
        readback.Matches(question).Should().BeTrue();
        Action stale = () => SpokenApprovalReadback.ForPolicyExplanation(question with { Key = question.Key.Next() }, explanation);
        stale.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task OrdinaryApprovalReadbacksRemainByteIdentical()
    {
        using var f = new InteractionFixture();
        var question = (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        SpokenApprovalReadback.ReplyWindowText(question, null).Should().Be(
            question.Spec.Text + " Operation: " + question.Proposal!.Binding.ActionId
            + ". Say approve once, approve for session, approve always, deny. One reply only.");
        var page = await PresentPage(f);
        SpokenApprovalReadback.ForWebPage(page, PageAddress).Text.Should().Be(
            page.Spec.Text + "\nExact URL: " + PageAddress.AbsoluteUri + "\nHost: " + PageAddress.IdnHost);
    }

    [Theory]
    [InlineData("unsupported")]
    [InlineData("source")]
    [InlineData("generation")]
    [InlineData("expiry")]
    [InlineData("proposal")]
    [InlineData("binding")]
    public async Task PolicyExplanationRefusesForeignOrChangedEvidence(string change)
    {
        using var f = new InteractionFixture();
        f.ChangeProposal(Kora.Application.Context.ClipboardPermissionSourceUsePolicy.CreateReadBinding());
        var question = (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request,
            new("Private", QuestionKind.SingleChoice, [new("once", "Once")],
                purpose: "authorization", sourceId: "clipboard-read"), CancellationToken.None))).Question!;
        var explanation = new PendingOperationExplanation(question.Key, question.SessionGeneration,
            question.ExpiresAt, question.Proposal!, Kora.Core.Authorization.SessionPermission.SessionPermissionPolicy.Default(f.Store.Snapshot.Session),
            f.Store.Snapshot.Policy, null);
        switch (change)
        {
            case "unsupported": question = question with { Proposal = null }; break;
            case "source":
                question = question with { Spec = new("Private", QuestionKind.SingleChoice, [new("once", "Once")],
                    purpose: "authorization", sourceId: "host-operation") };
                break;
            case "generation": explanation = explanation with { SessionGeneration = new(99) }; break;
            case "expiry": explanation = explanation with { QuestionExpiresAt = explanation.QuestionExpiresAt.AddMinutes(1) }; break;
            case "proposal":
                f.ChangeProposal(revision: new(99));
                explanation = explanation with { Proposal = f.Store.Snapshot.Proposal! };
                break;
            default:
                f.ChangeProposal(InteractionFixture.Binding());
                question = question with { Proposal = f.Store.Snapshot.Proposal };
                explanation = explanation with { Proposal = question.Proposal! };
                break;
        }
        Action read = () => SpokenApprovalReadback.ForPolicyExplanation(question, explanation);
        read.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("script-review", "effect")]
    [InlineData("script-review", "partition")]
    [InlineData("script-review", "action")]
    [InlineData("script-access", "effect")]
    [InlineData("script-access", "partition")]
    [InlineData("script-access", "action")]
    public async Task ScriptSpokenAdmissionRejectsRelabeledEffectsPartitionsAndActions(string source, string fault)
    {
        using var fixture = new InteractionFixture();
        var identity = ScriptIdentity.ForReviewedText("Test", "'x'");
        var review = source is "script-review"
            ? ScriptPermissionReview.ForScript(fixture.Request, identity, new("Test", "'x'", TimeSpan.FromMinutes(1)), new([], []))
            : ScriptPermissionReview.ForAccess(fixture.Request, "Test",
                HostAuthorizationServiceScriptTests.Access(ScriptResourceKind.Program, @"C:\a.exe"), identity);
        fixture.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
        var question = (await fixture.RunAsync(() =>
            fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None))).Question!;
        var binding = review.Proposal.Binding;
        var changed = new ExactOperationBinding(fault is "action" ? "other.action" : binding.ActionId,
            fault is "partition" ? "other-partition" : binding.SourcePartition, binding.SkillId, binding.DefinitionDigest,
            binding.DeclaredResourceDigest, binding.TrackedContentDigest, binding.ImplementationDigest, binding.InvocationDigest,
            binding.ResourceDigest, binding.IdentityDigest, binding.DestinationDigest, binding.TransformationDigest, binding.PolicyRevision);
        question = question with { Proposal = new(review.Proposal.Request, review.Proposal.ProposalId, review.Proposal.Revision,
            changed, fault is "effect" ? HostOperationEffect.BoundedRead : HostOperationEffect.BoundedWrite, review.Proposal.ExpiresAt) };
        HostAuthorizationService.SupportsSpokenReply(question).Should().BeFalse();
        FluentActions.Invoking(() => SpokenApprovalReadback.ForScript(question, review)).Should().Throw<InvalidOperationException>();
        fixture.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("none")]
    [InlineData("program")]
    [InlineData("website")]
    [InlineData("multiple")]
    [InlineData("long-name")]
    [InlineData("unsafe-name")]
    [InlineData("access-program")]
    [InlineData("access-website")]
    public async Task ScriptReadbackInterpretsKnownAccessWithoutRecitingSourceOrPaths(string kind)
    {
        using var fixture = new InteractionFixture();
        const string source = "Write-Output 'private script source'";
        var identity = ScriptIdentity.ForModelText("Test model", source, "Untrusted model purpose");
        var program = HostAuthorizationServiceScriptTests.Access(ScriptResourceKind.Program,
            kind is "long-name" ? @"C:\Private\" + new string('x', 60) + ".exe"
                : kind is "unsafe-name" ? @"C:\Private\do something.exe" : @"C:\Private\notes.exe");
        var website = HostAuthorizationServiceScriptTests.Access(ScriptResourceKind.WebAddress, "https://example.com");
        ScriptAccessRequest[] resources = kind switch
        {
            "none" => [],
            "website" => [website],
            "multiple" => [program, website],
            _ => [program],
        };
        var review = kind.StartsWith("access-", StringComparison.Ordinal)
            ? ScriptPermissionReview.ForAccess(fixture.Request, "Test script", kind is "access-program" ? program : website, identity)
            : ScriptPermissionReview.ForScript(fixture.Request, identity, new("Test", source, TimeSpan.FromMinutes(1)), new(resources, []));
        fixture.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
        var question = (await fixture.RunAsync(() =>
            fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None))).Question!;
        var readback = SpokenApprovalReadback.ForScript(question, review);
        if (kind is "none")
        {
            readback.Text.Should().Be("I found no program or website requests in this script."
                + " Scripts cannot use files or folders directly. I cannot tell everything this script will do from these checks."
                + " Anything it works out while running is checked when used. The full script is on screen in Review details."
                + " Kora saves the script, model and purpose with your choice. "
                + "Allow in this session keeps them until the conversation ends or you remove the permission. "
                + "Always allow and Never keep them even after you delete the conversation, until the permission is removed. "
                + "Allow once and Cancel don't save a copy in Permissions.");
        }
        var speech = SpokenApprovalReadback.ReplyWindowText(question, readback);
        speech.Should().NotContain(source).And.NotContain(@"C:\Private").And.NotContain("Untrusted model purpose")
            .And.NotContain(identity.ContentDigest).And.Contain("Review details")
            .And.Contain("approve once, approve for session, deny").And.NotContain("approve always")
            .And.Contain("Never remains available on screen");
        if (kind is "program" or "access-program")
        { speech.Should().Contain("run program notes.exe").And.Contain("can change files or contact the network"); }
        if (kind is "website" or "access-website")
        { speech.Should().Contain("contact website example.com").And.Contain("may send data"); }
        if (kind is "multiple") { speech.Should().Contain("1 programs and contact 1 websites"); }
        if (kind is "none") { speech.Should().Contain("found no program or website requests"); }
        if (kind is "long-name" or "unsafe-name") { speech.Should().Contain("program shown on screen"); }
        if (!kind.StartsWith("access-", StringComparison.Ordinal))
        { speech.Should().Contain("full script is on screen").And.Contain("cannot tell everything"); review.ReviewText.Should().Be(source); }
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        readback.MatchesScript(question, review).Should().BeTrue();
        readback.MatchesScript(question with { Key = question.Key.Next() }, review).Should().BeFalse();
        var always = SpokenApprovalReadback.ForScript(question, review, allowSpokenAlways: true);
        SpokenApprovalReadback.ReplyWindowText(question, always).Should().Contain("approve always");
    }

    [Theory]
    [InlineData("null-question")]
    [InlineData("null-review")]
    [InlineData("source")]
    [InlineData("proposal")]
    [InlineData("missing-digest")]
    [InlineData("changed-script")]
    public async Task ScriptReadbackRejectsMissingOrChangedCardAndScriptBinding(string fault)
    {
        using var fixture = new InteractionFixture();
        var identity = ScriptIdentity.ForReviewedText("Test", "'one'");
        var script = new ScriptRunDefinition("Test", "'one'", TimeSpan.FromMinutes(1));
        var review = ScriptPermissionReview.ForScript(fixture.Request, identity, script, new([], []));
        fixture.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
        var question = (await fixture.RunAsync(() =>
            fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None))).Question!;
        var readback = SpokenApprovalReadback.ForScript(question, review);
        var changed = ScriptPermissionReview.ForScript(fixture.Request,
            ScriptIdentity.ForReviewedText("Test", "'two'"), new("Test", "'two'", TimeSpan.FromMinutes(1)), new([], []));
        readback.MatchesScript(question, changed).Should().BeFalse();
        var relabeled = new QuestionSpec(question.Spec.Text, QuestionKind.SingleChoice, question.Spec.Options,
            purpose: "authorization", sourceId: "script-access");
        readback.MatchesScript(question with { Spec = relabeled }, review).Should().BeFalse();
        if (fault is "source") { question = question with { Spec = relabeled }; }
        if (fault is "proposal") { question = question with { Proposal = changed.Proposal }; }
        if (fault is "missing-digest")
        {
            review = ScriptPermissionReview.ForAccess(fixture.Request, "Test",
                HostAuthorizationServiceScriptTests.Access(ScriptResourceKind.Program, @"C:\a.exe"));
            question = question with { Proposal = review.Proposal, Spec = review.CreateSpec(_ => ScriptPermissionState.Ask) };
        }
        Action action = fault is "changed-script"
            ? () => ScriptPermissionReview.ForScript(fixture.Request, identity, new("Test", "'two'", TimeSpan.FromMinutes(1)), new([], []))
            : () => SpokenApprovalReadback.ForScript(fault is "null-question" ? null! : question, fault is "null-review" ? null! : review);
        if (fault.StartsWith("null-", StringComparison.Ordinal)) { action.Should().Throw<ArgumentNullException>(); }
        else { action.Should().Throw<InvalidOperationException>(); }
    }

    [Theory]
    [InlineData("bound")]
    [InlineData("missing")]
    [InlineData("stale")]
    [InlineData("ordinary")]
    [InlineData("unsupported-option")]
    public async Task ReplyWindowRequiresExactReadbackAndNamesOnlyTheOfferedDecisions(string boundary)
    {
        using var f = new InteractionFixture();
        var question = boundary is "ordinary" ? await f.QuestionAsync() : await PresentBundled(f, always: false);
        var readback = boundary is "ordinary" ? null : ForWindow();
        SpokenApprovalReadback ForWindow() => SpokenApprovalReadback.ForBundledScript(question, BundledScript());
        if (boundary is "missing") { readback = null; }
        if (boundary is "stale") { question = question with { Key = question.Key.Next() }; }
        if (boundary is "unsupported-option")
        {
            question = question with { Spec = new("Exact", QuestionKind.SingleChoice, [new("unexpected", "Unexpected")],
                purpose: "authorization", sourceId: "host-operation") };
            readback = null;
        }
        if (boundary is "bound")
        {
            SpokenApprovalReadback.ReplyWindowText(question, readback).Should().Contain(readback!.Text)
                .And.Contain("approve once, approve for session, deny").And.NotContain("approve always");
        }
        else
        {
            var action = () => SpokenApprovalReadback.ReplyWindowText(question, readback);
            action.Should().Throw<InvalidOperationException>();
        }
    }

    internal static readonly Uri PageAddress = new("https://example.com/exact?item=42");

    internal static BundledFixedScript BundledScript(FixedSessionAction action = FixedSessionAction.Lock)
    {
        var manifest = """
            {"schemaVersion":1,"id":"test.fixed","version":"1","name":"Fixed test package","description":"Test",
            "action":"session.lock","entryPoint":"entry.ps1","parameterContract":"fixed.v1","runtime":"powershell7",
            "dependencies":["test"],"helperLoadOrder":["helper.ps1"],"files":[
            {"name":"skill.md","resourceId":"Kora.Instructions","kind":"instructions"},
            {"name":"entry.ps1","resourceId":"Kora.Entry","kind":"entry"},
            {"name":"helper.ps1","resourceId":"Kora.Helper","kind":"helper"}]}
            """;
        var package = new SkillPackageCatalogue(["Kora.Manifest"],
        [
            new("manifest.json", "Kora.Manifest", Encoding.UTF8.GetBytes(manifest)),
            new("skill.md", "Kora.Instructions", "# Test"u8.ToArray()),
            new("entry.ps1", "Kora.Entry", "private-entry-source"u8.ToArray()),
            new("helper.ps1", "Kora.Helper", "private-helper-source"u8.ToArray()),
        ]).Packages[0];
        return new(package, action);
    }

    internal static async Task<HostQuestionRecord> PresentBundled(InteractionFixture f, bool always = true)
    {
        f.ChangeProposal(binding: BundledActionBinding.Create(BundledScript(), Hash("runtime"), Hash("identity")),
            effect: HostOperationEffect.BoundedWrite);
        var options = new List<QuestionOption> { new("once", "Once"), new("session", "This session") };
        if (always) { options.Add(new("perpetual", "Always")); }
        return (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request,
            new("Grant this fixed package?", QuestionKind.SingleChoice, options,
                purpose: "authorization", sourceId: "bundled-fixed-script"), CancellationToken.None))).Question!;
    }

    [Fact]
    public async Task BundledReadbackPinsPackageFixedActionAndEveryDeclaredFileWithoutSpeakingSource()
    {
        using var f = new InteractionFixture();
        var question = await PresentBundled(f);
        var script = BundledScript();
        var readback = SpokenApprovalReadback.ForBundledScript(question, script);
        readback.Text.Should().Be(question.Spec.Text + "\nPackage: Fixed test package"
            + "\nPackage identity: test.fixed version 1\nFixed action: Lock (session.lock)"
            + "\nEntry: entry.ps1\nHelper load order: helper.ps1\nManifest and declared file identities:\n"
            + string.Join("\n", script.Package.Files.Select(file => file.Name + " [" + file.ResourceId + "] SHA-256: " + file.Digest))
            + "\nContained runtime SHA-256: " + question.Proposal!.Binding.ImplementationDigest
            + "\nInteractive identity SHA-256: " + question.Proposal.Binding.IdentityDigest);
        readback.Text.Should().Contain(question.Spec.Text).And.Contain("Package: Fixed test package")
            .And.Contain("Package identity: test.fixed version 1").And.Contain("Fixed action: Lock (session.lock)")
            .And.Contain("Entry: entry.ps1").And.Contain("Helper load order: helper.ps1");
        foreach (var file in script.Package.Files)
        {
            readback.Text.Should().Contain(file.Name + " [" + file.ResourceId + "] SHA-256: " + file.Digest)
                .And.NotContain(file.Text);
        }
        readback.Text.Should().Contain(question.Proposal!.Binding.ImplementationDigest)
            .And.Contain(question.Proposal.Binding.IdentityDigest);
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        readback.Matches(question).Should().BeTrue();
        readback.Matches(question with { Key = question.Key.Next() }).Should().BeFalse();
    }

    [Theory]
    [InlineData("null-question")]
    [InlineData("null-script")]
    [InlineData("ordinary")]
    [InlineData("source")]
    [InlineData("action")]
    [InlineData("binding")]
    public async Task BundledReadbackRejectsMissingRelabeledOrChangedIdentity(string boundary)
    {
        using var f = new InteractionFixture();
        var question = boundary is "ordinary" ? await f.QuestionAsync() : await PresentBundled(f);
        if (boundary is "source")
        { question = question with { Spec = new("Relabeled", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "host-operation") }; }
        if (boundary is "binding")
        {
            var proposal = question.Proposal!;
            var b = proposal.Binding;
            question = question with { Proposal = new(proposal.Request, proposal.ProposalId, proposal.Revision,
                new(b.ActionId, b.SourcePartition, b.SkillId, b.DefinitionDigest, b.DeclaredResourceDigest,
                    Hash("changed-script"), b.ImplementationDigest, b.InvocationDigest, b.ResourceDigest,
                    b.IdentityDigest, b.DestinationDigest, b.TransformationDigest, b.PolicyRevision),
                proposal.Effect, proposal.ExpiresAt) };
        }
        Action readback = () => SpokenApprovalReadback.ForBundledScript(
            boundary is "null-question" ? null! : question,
            boundary is "null-script" ? null! : BundledScript(boundary is "action" ? FixedSessionAction.Restart : FixedSessionAction.Lock));
        if (boundary.StartsWith("null-", StringComparison.Ordinal)) { readback.Should().Throw<ArgumentNullException>(); }
        else { readback.Should().Throw<InvalidOperationException>(); }
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    internal static async Task<HostQuestionRecord> PresentPage(InteractionFixture f)
    {
        BindUntilAnswered(f);
        var binding = f.Store.Snapshot.Proposal!.Binding;
        f.ChangeProposal(binding: new(WebPageAccessBinding.ActionId, binding.SourcePartition, binding.SkillId,
            binding.DefinitionDigest, binding.DeclaredResourceDigest, binding.TrackedContentDigest, binding.ImplementationDigest,
            binding.InvocationDigest, binding.ResourceDigest, binding.IdentityDigest,
            WebPageAccessBinding.DestinationDigest(PageAddress), binding.TransformationDigest, binding.PolicyRevision));
        return (await f.RunAsync(() => f.Authorization.PresentWebPageOnceAsync(f.Request, PageAddress, CancellationToken.None))).Question!;
    }

    internal static McpReview Mcp(bool stdio, bool source = true)
    {
        var identity = stdio
            ? new McpConnectionIdentity(new McpStdioEndpoint(@"C:\Installed\reference.exe", ["--stdio"],
                @"C:\Workspace", new Dictionary<string, string>(StringComparer.Ordinal)))
            : new McpConnectionIdentity(new McpAccountReference(Guid.NewGuid(), new(1), Guid.NewGuid(),
                new(new Uri("https://example.com/mcp"))));
        return new(McpReviewStage.Invocation, identity, "Synthetic account", "search", """{"type":"object"}""",
            """{"query":"private-native-argument"}""")
        { Source = source ? new("reference", @"C:\Workspace\mcp.json", Hash("source")) : null };
    }

    internal static void BindMcp(InteractionFixture f, McpReview review)
    {
        BindUntilAnswered(f);
        var source = review.Source;
        f.ChangeProposal(binding: new(review.ProcessAction is null ? "mcp.read-only" : "mcp.process." + review.ProcessAction, "mcp", "search",
            Hash(review.InputSchema ?? "connection"), source is null ? Hash("source") : Hash(JsonSerializer.Serialize(source)),
            source?.Revision ?? Hash("source"), Hash("implementation"), review.InvocationDigest,
            Hash(review.ToolName ?? "connection"), review.Identity.Digest,
            review.Identity.Account?.Destination.Digest ?? review.Identity.Digest, Hash("transform"), new(1)),
            effect: review.ProcessAction is null ? HostOperationEffect.BoundedRead : HostOperationEffect.BoundedWrite);
    }

    internal static async Task<HostQuestionRecord> PresentMcp(InteractionFixture f, McpReview review)
    {
        BindMcp(f, review);
        return (await f.RunAsync(() => f.Authorization.PresentMcpOnceAsync(f.Request, review, CancellationToken.None))).Question!;
    }

    internal static McpReview ProcessReview(string action = "launch", bool source = true) => Mcp(true, source) with
    {
        Stage = McpReviewStage.Connection, ToolName = null, InputSchema = null, Arguments = null,
        ProcessAction = action, NativeProcessIdentity = "held-binary-and-directory",
        Identity = new(new McpStdioEndpoint(@"C:\Installed\reference.exe", ["--stdio", "private-argument-value"],
            @"C:\Workspace", new Dictionary<string, string>(StringComparer.Ordinal) { ["LANG"] = "private-environment-value" })),
    };

    [Theory]
    [InlineData("launch", true)]
    [InlineData("cleanup", false)]
    public async Task ProcessReadbackPinsExactActionAndBinaryWithoutArgumentOrEnvironmentValues(string action, bool source)
    {
        using var f = new InteractionFixture();
        var review = ProcessReview(action, source);
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForMcpProcess(question, review)!;
        readback.Text.Should().Be(question.Spec.Text
            + "\nServer: " + (source ? "reference" : "local stdio server")
            + "\nProcess action: " + action + "\nExecutable: " + review.Identity.Stdio!.Executable
            + "\nHeld installed binary/directory identity: held-binary-and-directory"
            + "\nWorking directory: " + review.Identity.Stdio.WorkingDirectory
            + "\nLiteral argument count (values shown on screen): 2"
            + "\nEnvironment values are shown on screen only." + review.ProcessConsentText
            + "\nThis installed process is not contained. Launch authority does not classify its tools or authorize hosted-model disclosure.");
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        readback.Text.Should().Contain(question.Spec.Text).And.Contain("Process action: " + action)
            .And.Contain("Server: " + (source ? "reference" : "local stdio server"))
            .And.Contain("Executable: " + review.Identity.Stdio!.Executable)
            .And.Contain(review.NativeProcessIdentity!).And.Contain("Working directory: " + review.Identity.Stdio.WorkingDirectory)
            .And.Contain("Literal argument count (values shown on screen): 2")
            .And.NotContain("private-argument-value").And.NotContain("private-environment-value");
        if (action is "cleanup")
        { readback.Text.Should().Contain("No tree kill").And.Contain("Unknown exit or pipe drain retains ownership"); }
        readback.Matches(question).Should().BeTrue();
        readback.Matches(question with { Key = question.Key.Next() }).Should().BeFalse();
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("source")]
    [InlineData("action")]
    [InlineData("binary")]
    [InlineData("identity")]
    [InlineData("stage")]
    public async Task ProcessReadbackRejectsChangedOrUnboundCards(string boundary)
    {
        using var f = new InteractionFixture();
        var review = ProcessReview();
        var question = boundary is "ordinary" ? await f.QuestionAsync() : await PresentMcp(f, review);
        if (boundary is "source")
        { question = question with { Spec = new("Relabeled", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-process-cleanup") }; }
        review = boundary switch
        {
            "action" => review with { ProcessAction = "cleanup" },
            "binary" => review with { NativeProcessIdentity = "changed-binary" },
            "identity" => review with { Identity = Mcp(false).Identity },
            "stage" => review with { Stage = McpReviewStage.Invocation },
            _ => review,
        };
        FluentActions.Invoking(() => SpokenApprovalReadback.ForMcpProcess(question, review))
            .Should().Throw<InvalidOperationException>();
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task NonProcessCardDoesNotAcquireProcessReadback()
    {
        using var f = new InteractionFixture();
        var review = Mcp(true);
        var question = await PresentMcp(f, review);
        SpokenApprovalReadback.ForMcpProcess(question, review).Should().BeNull();
    }

    private static void BindUntilAnswered(InteractionFixture f) =>
        f.Store.Change(snapshot => snapshot with
        {
            Proposal = new(f.Request, snapshot.Proposal!.ProposalId, snapshot.Proposal.Revision,
                snapshot.Proposal.Binding, snapshot.Proposal.Effect, HostInteractionLifetime.UntilAnswered),
        });

    [Fact]
    public async Task PageReadbackPinsTheCompleteUrlHostAndCard()
    {
        using var f = new InteractionFixture();
        var question = await PresentPage(f);
        var readback = SpokenApprovalReadback.ForWebPage(question, PageAddress);
        readback.Text.Should().Contain(question.Spec.Text).And.Contain("Exact URL: " + PageAddress.AbsoluteUri)
            .And.Contain("Host: example.com");
        readback.Matches(question).Should().BeTrue();
        readback.Matches(question with { Key = question.Key.Next() }).Should().BeFalse();
        readback.ToString().Should().Be(nameof(SpokenApprovalReadback));
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("generic")]
    [InlineData("source")]
    [InlineData("destination")]
    public async Task PageReadbackRefusesUnboundOrRelabeledCards(string boundary)
    {
        using var f = new InteractionFixture();
        var question = boundary is "ordinary" ? await f.QuestionAsync()
            : boundary is "generic" ? (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!
            : await PresentPage(f);
        if (boundary is "source")
        { question = question with { Spec = new("Relabeled", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "host-operation") }; }
        Action readback = () => SpokenApprovalReadback.ForWebPage(question,
            boundary is "destination" ? new("https://other.example/") : PageAddress);
        readback.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task McpReadbackNamesServerToolAndDisclosureWithoutToolArguments(bool stdio, bool source)
    {
        using var f = new InteractionFixture();
        var review = Mcp(stdio, source);
        var question = await PresentMcp(f, review);
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        var readback = SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        readback.Text.Should().Be(question.Spec.Text
            + "\nServer: " + (source ? "reference" : review.Identity.NativeDestination)
            + "\nDestination: " + review.Identity.NativeDestination + "\nTool: search");
        readback.Text.Should().Contain(question.Spec.Text).And.Contain("Tool: search")
            .And.Contain("Server: " + (source ? "reference" : review.Identity.NativeDestination))
            .And.Contain("Destination: " + review.Identity.NativeDestination)
            .And.NotContain(review.Arguments!).And.NotContain(review.InputSchema!);
        readback.Matches(question).Should().BeTrue();
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("source")]
    [InlineData("tool")]
    public async Task McpReadbackRejectsChangedOrRelabeledReview(string boundary)
    {
        using var f = new InteractionFixture();
        var review = Mcp(false);
        var question = boundary is "ordinary" ? await f.QuestionAsync() : await PresentMcp(f, review);
        if (boundary is "source")
        { question = question with { Spec = new("Changed", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-stdio-read-only") }; }
        Action readback = () => SpokenApprovalReadback.ForMcpToolCall(question,
            boundary is "tool" ? review with { ToolName = "other" } : review);
        readback.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("process")]
    [InlineData("capability")]
    [InlineData("missing-tool")]
    [InlineData("selection-missing-tool")]
    [InlineData("selection-capability")]
    public async Task NonToolMcpConsentNeverAcquiresSpokenReadback(string boundary)
    {
        using var f = new InteractionFixture();
        var review = Mcp(true);
        var question = await PresentMcp(f, review);
        review = boundary switch
        {
            "process" => review with { ProcessAction = "launch" },
            "capability" => review with { Capability = new(McpCapabilityKind.Tool, "search", "search", review.InputSchema!) },
            "selection-missing-tool" => review with { Stage = McpReviewStage.ToolSelection, ToolName = null },
            "selection-capability" => review with { Stage = McpReviewStage.ToolSelection,
                Capability = new(McpCapabilityKind.Tool, "search", "search", review.InputSchema!) },
            _ => review with { ToolName = null },
        };
        SpokenApprovalReadback.ForMcpToolCall(question, review).Should().BeNull();
    }

    [Theory]
    [InlineData(false, McpReviewStage.Connection)]
    [InlineData(true, McpReviewStage.Connection)]
    [InlineData(false, McpReviewStage.ToolSelection)]
    [InlineData(true, McpReviewStage.ToolSelection)]
    public async Task PreparationReadbackPinsDestinationAccountAndSelectionWithoutInvokingTools(bool stdio, McpReviewStage stage)
    {
        using var f = new InteractionFixture();
        var review = Mcp(stdio) with { Stage = stage, Arguments = null };
        if (stage == McpReviewStage.Connection) { review = review with { ToolName = null, InputSchema = null }; }
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        readback.Text.Should().Be(question.Spec.Text + "\nServer: reference"
            + "\nDestination: " + review.Identity.NativeDestination + "\nAccount or local profile: Synthetic account"
            + (stage == McpReviewStage.Connection
                ? "\nConnection and bounded discovery only; no tool invocation is approved."
                : "\nTool: search\nSchema SHA-256: " + Hash(review.InputSchema!)
                    + "\nTool selection only; no tool invocation is approved."));
        readback.Text.Should().Contain("Server: reference").And.Contain("Destination: " + review.Identity.NativeDestination)
            .And.Contain("Account or local profile: Synthetic account").And.Contain("no tool invocation is approved.");
        if (stage == McpReviewStage.ToolSelection)
        {
            readback.Text.Should().Contain("Tool: search").And.Contain("Schema SHA-256: " + Hash(review.InputSchema!))
                .And.NotContain(review.InputSchema!);
        }
        else { readback.Text.Should().Contain("Connection and bounded discovery only").And.NotContain("Tool:"); }
        readback.Matches(question with { Key = question.Key.Next() }).Should().BeFalse();
        var changed = review with { Identity = Mcp(!stdio).Identity };
        FluentActions.Invoking(() => SpokenApprovalReadback.ForMcpToolCall(question, changed))
            .Should().Throw<InvalidOperationException>();
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    internal static async Task<HostQuestionRecord> PresentScreen(InteractionFixture f, string? sourceId = null,
        HostOperationEffect? effect = null)
    {
        BindUntilAnswered(f);
        f.ChangeProposal(binding: ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Capture, ModelProviderIdentity.Claude),
            effect: effect);
        var spec = new QuestionSpec("Allow screen capture for Claude?", QuestionKind.SingleChoice,
            [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
            purpose: "authorization", sourceId: sourceId ?? ScreenToolPermissionPolicy.QuestionSourceId(ScreenTools.Capture));
        return (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request, spec, CancellationToken.None))).Question!;
    }

    [Fact]
    public async Task ScreenReadbackNamesTheExactToolAndDestinationOfItsCard()
    {
        using var f = new InteractionFixture();
        var question = await PresentScreen(f);
        HostAuthorizationService.SupportsSpokenReply(question).Should().BeTrue();
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        var readback = SpokenApprovalReadback.ForScreenTool(question);
        readback.Text.Should().Be(question.Spec.Text + "\nTool: " + ScreenTools.Capture + "\nDestination: Claude");
        readback.Text.Should().Contain(question.Spec.Text).And.Contain("Tool: " + ScreenTools.Capture)
            .And.Contain("Destination: Claude");
        readback.Matches(question).Should().BeTrue();
    }

    [Theory]
    [InlineData("ordinary", false)]
    [InlineData("generic", false)]
    [InlineData("relabeled", false)]
    [InlineData("effect", true)]
    public async Task ScreenReadbackRefusesUnboundRelabeledOrWideningCards(string boundary, bool required)
    {
        using var f = new InteractionFixture();
        var question = boundary switch
        {
            "ordinary" => await f.QuestionAsync(),
            "generic" => (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!,
            "relabeled" => await PresentScreen(f, ScreenToolPermissionPolicy.QuestionSourceId(ScreenTools.Monitors)),
            _ => await PresentScreen(f, effect: HostOperationEffect.BoundedWrite),
        };
        SpokenApprovalReadback.IsRequired(question).Should().Be(required);
        if (boundary is not ("ordinary" or "generic")) { HostAuthorizationService.SupportsSpokenReply(question).Should().BeFalse(); }
        Action readback = () => SpokenApprovalReadback.ForScreenTool(question);
        readback.Should().Throw<InvalidOperationException>();
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SkillToolReadbackNamesTheExactSkillWithoutOriginalArguments(bool stdio)
    {
        using var f = new InteractionFixture();
        var review = Mcp(stdio) with { Skill = new("reference-skill", Hash("skill"), "original private request", Hash("arguments")) };
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        readback.Text.Should().Contain("Skill: reference-skill").And.Contain("Tool: search")
            .And.NotContain(review.Arguments!).And.NotContain(review.Skill.OriginalRequest);
    }

    internal static McpReview Continuation(bool structured = true) => Mcp(false) with
    {
        Stage = McpReviewStage.ResultContinuation,
        Continuation = new(new("mcp.search", Hash("source"), DateTimeOffset.UnixEpoch, "complete private result",
            structured ? """{"value":42}""" : null), "original task", "conversation", RequestOrigin.LocalUi, 1),
    };

    internal static McpReview CapabilityReview(McpCapabilityKind kind = McpCapabilityKind.Prompt,
        McpReviewStage stage = McpReviewStage.Invocation, bool stdio = false)
    {
        var review = Mcp(stdio);
        var capability = new McpCapability(kind, "reference-id", "Reference capability", """{"name":"Reference capability"}""");
        return review with
        {
            Stage = stage, ToolName = capability.Id, InputSchema = capability.DefinitionJson, Capability = capability,
            Arguments = kind == McpCapabilityKind.ResourceTemplate
                ? """{"Parameters":"{\"query\":\"private-native-argument\"}","ResourceUri":"data://private-native-argument"}"""
                : """{"query":"private-native-argument"}""",
            ContentContinuation = stage == McpReviewStage.ResultContinuation
                ? new(capability, new([new("first complete private block", "data://item", "text/plain", "user"),
                    new("last complete private block", null, null, "assistant")]),
                    DateTimeOffset.UnixEpoch, "original task", "conversation", RequestOrigin.LocalUi, 1)
                : null,
        };
    }

    [Theory]
    [InlineData(McpCapabilityKind.Resource, McpReviewStage.Invocation, false)]
    [InlineData(McpCapabilityKind.ResourceTemplate, McpReviewStage.Invocation, false)]
    [InlineData(McpCapabilityKind.Prompt, McpReviewStage.Invocation, true)]
    [InlineData(McpCapabilityKind.Resource, McpReviewStage.ToolSelection, true)]
    [InlineData(McpCapabilityKind.Prompt, McpReviewStage.Invocation, false, false)]
    [InlineData(McpCapabilityKind.Prompt, McpReviewStage.Invocation, false, true, true)]
    public async Task CapabilityReadbackNamesTheExactCapabilityAndOnlyArgumentNames(
        McpCapabilityKind kind, McpReviewStage stage, bool stdio, bool source = true, bool provider = false)
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview(kind, stage, stdio);
        if (!source) { review = review with { Source = null }; }
        if (provider) { review = ForSelectedProvider(f, review); }
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForMcpCapability(question, review)!;
        readback.Text.Should().Be(question.Spec.Text
            + "\nServer: " + (source ? "reference" : review.Identity.NativeDestination)
            + "\nDestination: " + review.Identity.NativeDestination
            + "\nCapability: " + kind + " Reference capability"
            + (stage == McpReviewStage.ToolSelection
                ? "\nCapability selection only; no invocation is approved."
                : "\nArgument names (values shown on screen): " + (kind == McpCapabilityKind.Resource ? "(none)" : "query"))
            + (provider ? "\nResult-use provider: Claude" : string.Empty));
        readback.Text.Should().Contain("Server: " + (source ? "reference" : review.Identity.NativeDestination))
            .And.Contain("Capability: " + kind + " Reference capability")
            .And.NotContain("private-native-argument").And.NotContain(review.InputSchema!);
        if (provider) { readback.Text.Should().Contain("Result-use provider: Claude"); }
        if (stage == McpReviewStage.ToolSelection)
        { readback.Text.Should().Contain("Capability selection only; no invocation is approved."); }
        else
        { readback.Text.Should().Contain("Argument names (values shown on screen): " + (kind == McpCapabilityKind.Resource ? "(none)" : "query")); }
        readback.Matches(question).Should().BeTrue();
        foreach (var changed in new[]
        {
            review with { Capability = review.Capability! with { Name = "Substitute" } },
            review with { Capability = review.Capability! with { Kind = McpCapabilityKind.Tool } },
            review with { Arguments = "{}" },
        })
        { changed.IsBoundTo(question.Proposal!).Should().BeFalse(); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ContentContinuationReadbackDescribesShapeWithoutBlocksRolesOrResourceIdentities(bool provider, bool noSource)
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview(stage: McpReviewStage.ResultContinuation);
        if (provider) { review = ForSelectedProvider(f, review); }
        if (noSource) { review = review with { Source = null }; }
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForResultContinuation(question, review)!;
        readback.Text.Should().Contain("Capability: Prompt Reference capability")
            .And.Contain("Result size: 55 characters, 2 lines")
            .And.Contain("Text blocks: 2. Resource identities: 1. Template roles: 2.")
            .And.Contain("Once only. The complete result is shown on screen and will not be spoken.")
            .And.NotContain(review.ContentContinuation!.Document.Display)
            .And.NotContain("first complete private block").And.NotContain("last complete private block")
            .And.NotContain("data://item").And.NotContain("assistant").And.NotContain("user")
            .And.NotContain("reference-id").And.NotContain("private-native-argument");
        review.NativeText.Should().Contain(review.ContentContinuation.Document.Json);
        SpokenApprovalReadback.ReplyWindowText(question, readback).Should().Be(
            readback.Text + " Say approve once, deny. One reply only.");
        if (provider) { readback.Text.Should().Contain("Result-use provider: Claude"); }
        readback.Matches(question with { Key = question.Key.Next() }).Should().BeFalse();
        var altered = review with { ContentContinuation = review.ContentContinuation with
            { Document = new([new("substituted", null, null, null)]) } };
        altered.IsBoundTo(question.Proposal!).Should().BeFalse();
        FluentActions.Invoking(() => SpokenApprovalReadback.ForResultContinuation(question, altered))
            .Should().Throw<InvalidOperationException>();
        (review with { Capability = review.Capability! with { Name = "Changed" } })
            .IsBoundTo(question.Proposal!).Should().BeFalse();
        question.Spec.Options.Select(option => option.Id).Should().Equal("once");
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("relabeled")]
    [InlineData("transport")]
    [InlineData("changed")]
    [InlineData("tool")]
    [InlineData("process")]
    [InlineData("missing")]
    public async Task CapabilityReadbackRejectsUnboundOrIneligibleCards(string boundary)
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview();
        var question = boundary is "ordinary" ? await f.QuestionAsync() : await PresentMcp(f, review);
        if (boundary is "relabeled")
        { question = question with { Spec = new("Changed", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-native-review") }; }
        if (boundary is "transport")
        { question = question with { Spec = new("Changed", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-stdio-read-only") }; }
        if (boundary is "changed") { review = review with { Arguments = "{}" }; }
        if (boundary is "tool" or "process" or "missing")
        {
            review = boundary switch
            {
                "tool" => review with { Capability = review.Capability! with { Kind = McpCapabilityKind.Tool } },
                "process" => review with { ProcessAction = "launch" },
                _ => review with { ToolName = null },
            };
            SpokenApprovalReadback.ForMcpCapability(question, review).Should().BeNull();
        }
        else
        { FluentActions.Invoking(() => SpokenApprovalReadback.ForMcpCapability(question, review)).Should().Throw<InvalidOperationException>(); }
    }

    [Theory]
    [InlineData("missing-capability")]
    [InlineData("mismatched-capability")]
    [InlineData("unsupported-capability")]
    [InlineData("missing-name")]
    [InlineData("missing-content")]
    [InlineData("missing-both")]
    public async Task IncompleteOrMismatchedContentCannotAcquireASpokenContinuation(string boundary)
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview(stage: McpReviewStage.ResultContinuation);
        var question = await PresentMcp(f, review);
        var changed = boundary switch
        {
            "missing-capability" => review with { Capability = null },
            "mismatched-capability" => review with { Capability = review.Capability! with { Name = "Changed" } },
            "unsupported-capability" => review with
            {
                Capability = review.Capability! with { Kind = McpCapabilityKind.Tool },
                ContentContinuation = review.ContentContinuation! with
                    { Capability = review.Capability with { Kind = McpCapabilityKind.Tool } },
            },
            "missing-name" => review with { ToolName = null },
            "missing-content" => review with { ContentContinuation = null },
            _ => review with { Capability = null, ContentContinuation = null },
        };
        SpokenApprovalReadback.ForResultContinuation(question, changed).Should().BeNull();
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Questions.Single().Should().Be(question);
    }

    internal static McpReview ForSelectedProvider(InteractionFixture f, McpReview review,
        ModelProviderIdentity provider = ModelProviderIdentity.Claude) => review with
    {
        Conversation = new(new(new(Guid.NewGuid()), f.Request,
            ModelProviderSelection.OllamaCandidate with { Provider = provider }), null,
            new(McpCapabilityKind.Tool, review.ToolName!, review.Arguments!)),
    };

    [Theory]
    [InlineData(ModelProviderIdentity.Ollama, false)]
    [InlineData(ModelProviderIdentity.Claude, false)]
    [InlineData(ModelProviderIdentity.Ollama, true)]
    [InlineData(ModelProviderIdentity.Claude, true)]
    public async Task SelectedProviderReadbackPinsTheProviderAndRejectsChangedDestination(ModelProviderIdentity provider, bool continuation)
    {
        using var f = new InteractionFixture();
        var review = ForSelectedProvider(f, continuation ? Continuation() : Mcp(false), provider);
        var question = await PresentMcp(f, review);
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        var readback = continuation ? SpokenApprovalReadback.ForResultContinuation(question, review)!
            : SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        readback.Text.Should().Contain("Result-use provider: " + provider).And.Contain("Server: reference")
            .And.Contain("Tool: search").And.NotContain(review.Arguments!);
        if (continuation)
        {
            question.Spec.SourceId.Should().Be("mcp-selected-provider-result-continuation");
            readback.Text.Should().NotContain(review.Continuation!.Result.Text).And.NotContain(review.Continuation.Result.StructuredJson!);
        }
        var changed = review with { Conversation = review.Conversation! with
            { Execution = review.Conversation.Execution with { Selection = ModelProviderSelection.OllamaCandidate with
                { Provider = provider == ModelProviderIdentity.Claude ? ModelProviderIdentity.Ollama : ModelProviderIdentity.Claude } } } };
        Action changedDestination = () =>
        {
            if (continuation) { SpokenApprovalReadback.ForResultContinuation(question, changed); }
            else { SpokenApprovalReadback.ForMcpToolCall(question, changed); }
        };
        changedDestination.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ContinuationReadbackCannotRelabelSelectedProviderAndLegacyLocalCards(bool selectedProvider)
    {
        using var f = new InteractionFixture();
        var review = selectedProvider ? ForSelectedProvider(f, Continuation()) : Continuation();
        var question = await PresentMcp(f, review);
        question = question with { Spec = new(question.Spec.Text, QuestionKind.SingleChoice, question.Spec.Options,
            purpose: "authorization", sourceId: selectedProvider ? "mcp-local-result-continuation" : "mcp-selected-provider-result-continuation") };
        Action readback = () => SpokenApprovalReadback.ForResultContinuation(question, review);
        readback.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(true, false)]
    public async Task ContinuationReadbackBindsWithoutSpeakingResultTextOrStructuredKeysAndValues(bool structured, bool source = true)
    {
        using var f = new InteractionFixture();
        var review = Continuation(structured);
        if (!source) { review = review with { Source = null }; }
        var question = await PresentMcp(f, review);
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        var readback = SpokenApprovalReadback.ForResultContinuation(question, review)!;
        readback.Text.Should().Contain("Server: " + (source ? "reference" : "HTTPS server")).And.Contain("Tool: search")
            .And.Contain("Result size: 23 characters, 1 line")
            .And.Contain(structured ? "Structured data: 1 result, 12 characters, 1 line." : "Structured data: 0 results.")
            .And.Contain("Destination: continue locally.")
            .And.Contain("Once only. The complete result is shown on screen and will not be spoken.")
            .And.NotContain(review.Continuation!.Result.Text).And.NotContain("value").And.NotContain("42")
            .And.NotContain(review.Arguments!).And.NotContain(review.Identity.NativeDestination);
        review.NativeText.Should().Contain(review.Continuation.Result.Text)
            .And.Contain(review.Continuation.Result.StructuredJson ?? "(none)");
        readback.Matches(question).Should().BeTrue();
        var result = await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["perpetual"]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Grants.Should().BeEmpty();
        (await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["once"]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None))).Grant!.Scope.Should().Be(OperationGrantScope.Once);
    }

    [Theory]
    [InlineData("", null, 0, 0)]
    [InlineData("a\r\nb\rc\n", "{}", 7, 4)]
    [InlineData("private-result", "", 14, 1)]
    [InlineData("x", "1", 1, 1)]
    public async Task ContinuationReadbackCountsEmptyAndMultilineResultsWithoutSpeakingThem(
        string text, string? json, int characters, int lines)
    {
        using var f = new InteractionFixture();
        var review = Continuation();
        review = review with { Continuation = review.Continuation! with
            { Result = review.Continuation.Result with { Text = text, StructuredJson = json } },
            Identity = Mcp(true).Identity, Source = null };
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForResultContinuation(question, review)!;
        readback.Text.Should().Contain($"Result size: {characters} {(characters == 1 ? "character" : "characters")}, {lines} {(lines == 1 ? "line" : "lines")}")
            .And.Contain("Server: local stdio server").And.NotContain(@"C:\Installed").And.NotContain(@"C:\Workspace");
        if (json is null) { readback.Text.Should().Contain("Structured data: 0 results."); }
        else
        {
            readback.Text.Should().Contain($"Structured data: 1 result, {json.Length} {(json.Length == 1 ? "character" : "characters")}, "
                + (json.Length == 0 ? "0 lines." : "1 line."));
        }
    }

    [Fact]
    public async Task ContentContinuationReadbackCountsOnlyContentAndPresenceNotIdentityValues()
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview(McpCapabilityKind.Resource, McpReviewStage.ResultContinuation);
        review = review with { ContentContinuation = review.ContentContinuation! with
            { Document = new([new("", null, null, null), new("a\nb", "data://private-id", "private/type", null)]) } };
        var question = await PresentMcp(f, review);
        var speech = SpokenApprovalReadback.ReplyWindowText(question, SpokenApprovalReadback.ForResultContinuation(question, review));
        speech.Should().Contain("Result size: 3 characters, 2 lines")
            .And.Contain("Text blocks: 2. Resource identities: 1. Template roles: 0.")
            .And.NotContain("data://private-id").And.NotContain("private/type").And.NotContain("a\nb");
    }

    [Theory]
    [InlineData("not-continuation")]
    [InlineData("changed-result")]
    [InlineData("source")]
    [InlineData("spoken-source")]
    public async Task ContinuationReadbackRefusesMissingOrChangedEvidence(string boundary)
    {
        using var f = new InteractionFixture();
        var review = Continuation();
        var question = await PresentMcp(f, review);
        if (boundary is "not-continuation")
        {
            SpokenApprovalReadback.ForResultContinuation(question, Mcp(false)).Should().BeNull();
            return;
        }
        if (boundary is "source")
        { question = question with { Spec = new("Relabeled", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-native-review") }; }
        else if (boundary is "spoken-source")
        { question = question with { Spec = new("Relabeled", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-https-read-only") }; }
        else { review = review with { Continuation = review.Continuation! with
            { Result = review.Continuation.Result with { Text = "changed" } } }; }
        Action readback = () => SpokenApprovalReadback.ForResultContinuation(question, review);
        readback.Should().Throw<InvalidOperationException>();
    }
}
