using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.Scripts;
using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteScriptPermissionTests
{
    [WindowsFact]
    public async Task A_never_choice_is_retained_across_sessions_listed_with_its_program_and_can_be_revoked()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var program = new ScriptAccessRequest(ScriptResource.Create(ScriptResourceKind.Program, @"C:\Tools\tool.exe"), ScriptOperation.Run);
        var asked = await AskAsync(f, program);
        asked.Outcome.Should().Be(HostInteractionOutcome.Presented);
        var never = (await f.RunAsync(() => f.Authorization.ApproveAsync(asked.Question!.Key, new(["never"]),
            RequestOrigin.LocalUi, f.Token))).Grant!;
        never.Scope.Should().Be(OperationGrantScope.Never);
        f.Count("perpetual_grants").Should().Be(1);
        f.Count("scoped_grants").Should().Be(0);

        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        var denied = await AskAsync(f, program);
        denied.Outcome.Should().Be(HostInteractionOutcome.Denied);
        denied.Reason.Should().Be("script-permission-never");

        var page = await f.Store.ReadExactGrantPageAsync(new(OperationGrantScope.Never, OperationGrantStatus.Active,
            managementView: true), null, f.Token);
        var listed = page.Records.Should().ContainSingle().Subject;
        listed.Grant.Should().Be(never);
        var row = new ExactOperationPermissionGrant(listed);
        row.Name.Should().Be(@"C:\Tools\tool.exe");
        row.ArtifactType.Should().Be("Program");
        row.Detail.Should().StartWith("Never | Active");

        await using (var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization))
        {
            (await control.RevokeAsync(listed, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
        }
        f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
        await f.AdmitAsync(newSession: false);
        (await AskAsync(f, program)).Outcome.Should().Be(HostInteractionOutcome.Presented);
    }

    private static async Task<HostInteractionDecision> AskAsync(InteractionStorageFixture f, ScriptAccessRequest access)
    {
        var review = ScriptPermissionReview.ForAccess(f.Request, "Tidy files", access);
        f.Proposal = review.Proposal;
        await f.PublishAsync();
        return await f.RunAsync(() => f.Authorization.RequestScriptPermissionAsync(review, f.Token));
    }
}
