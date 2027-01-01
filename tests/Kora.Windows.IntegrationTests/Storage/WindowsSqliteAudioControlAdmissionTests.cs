using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.Voice;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Windows.IntegrationTests.Storage;

[Collection("Host tracing")]
public sealed class WindowsSqliteAudioControlAdmissionTests
{
    [Fact]
    public async Task Real_audio_admission_persists_active_host_session_exact_generation_and_no_questions_or_grants()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.Tasks.InitializeAsync(fixture.Token);
        await fixture.Store.InitializeAsync(fixture.Token);
        await using var admission = new AudioControlAdmission(fixture.Store, fixture.Store, new(fixture.Tasks));
        var request = await admission.RunAsync(RequestOrigin.LocalUi, static () => true,
            static (request, authority) => { authority.IsActive.Should().BeTrue(); return request; }, fixture.Token);
        fixture.Request = request;
        var metadata = await fixture.RunAsync(() => fixture.Store.ReadMetadataAsync(request.SessionId, fixture.Token));
        metadata.Authority.IsActive.Should().BeTrue();
        fixture.Count("work_sessions").Should().Be(1);
        fixture.Count("host_questions").Should().Be(0);
        fixture.Count("scoped_grants").Should().Be(0);
        fixture.Reopen();
        var reopened = await fixture.RunAsync(() => fixture.Store.ReadMetadataAsync(request.SessionId, fixture.Token));
        reopened.Authority.Should().Be(metadata.Authority);
        fixture.Request = InteractionStorageFixture.NewRequest(request.SessionId);
        var intent = await fixture.RunAsync(() => fixture.Store.RecordControlIntentAsync(fixture.Request, fixture.Token));
        var value = await fixture.RunAsync(() => fixture.Store.WithAudioControlSessionAsync(fixture.Request,
            metadata.Authority.Generation, static () => 42, fixture.Token));
        value.Should().Be(42);
        await fixture.RunAsync(async () => await new HostTaskCoordinator(fixture.Tasks)
            .RecordOutcomeAsync(intent, HostTaskState.Succeeded, fixture.Token));
        fixture.Request = InteractionStorageFixture.NewRequest(request.SessionId);
        await fixture.RunAsync(async () => await fixture.Store.RecordControlIntentAsync(fixture.Request, fixture.Token));
        await fixture.RunAsync(() => fixture.Store.ChangeIdleLifecycleAsync(fixture.Request, metadata.Authority.Generation,
            false, static () => true, fixture.Token));
        var stale = () => fixture.RunAsync(() => fixture.Store.WithAudioControlSessionAsync(fixture.Request,
            metadata.Authority.Generation, static () => 0, fixture.Token));
        await stale.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Consolidated_audio_consumer_uses_one_shared_lease_without_reentrant_acquisition_after_migration()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        // An upgraded store holds no reusable control area, so the audio session is created after the migration.
        fixture.StageLegacy(2);
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        fixture.Count("host_control_sessions").Should().Be(0);
        (await fixture.Store.FindControlSessionAsync("session.create.audio-control", fixture.Token)).Should().BeNull();
        await using var admission = new AudioControlAdmission(fixture.Store, fixture.Store, new(fixture.Tasks));
        var request = await admission.RunAsync(RequestOrigin.LocalUi, static () => true,
            static (request, _) => request, fixture.Token);
        var authority = await fixture.Store.ReadMetadataAsync(request.SessionId, fixture.Token);
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        fixture.Request = InteractionStorageFixture.NewRequest(request.SessionId);
        var intent = await fixture.RunAsync(() => fixture.Store.RecordControlIntentAsync(fixture.Request, fixture.Token));
        var callbacks = 0;
        var result = await fixture.RunAsync(() => fixture.Store.WithAudioControlSessionAsync(fixture.Request,
            authority.Authority.Generation, () => ++callbacks, fixture.Token));
        result.Should().Be(1);
        callbacks.Should().Be(1);
        (await fixture.Store.ReadMetadataAsync(request.SessionId, fixture.Token)).Authority.Should().Be(authority.Authority);
        fixture.Count("host_questions").Should().Be(0);
        fixture.Count("scoped_grants").Should().Be(0);
        await fixture.RunAsync(async () => await new HostTaskCoordinator(fixture.Tasks)
            .RecordOutcomeAsync(intent, HostTaskState.Succeeded, fixture.Token));
    }

    [Fact]
    public async Task Later_runs_reuse_the_audio_session_unless_it_ended_or_ever_held_a_question()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.Tasks.InitializeAsync(fixture.Token);
        await fixture.Store.InitializeAsync(fixture.Token);
        async Task<HostRequest> RunInNewHostAsync()
        {
            fixture.Reopen();
            await fixture.Store.InitializeAsync(fixture.Token);
            await using var admission = new AudioControlAdmission(fixture.Store, fixture.Store, new(fixture.Tasks));
            return await admission.RunAsync(RequestOrigin.LocalUi, static () => true, static (request, _) => request, fixture.Token);
        }

        var first = await RunInNewHostAsync();
        var second = await RunInNewHostAsync();
        second.SessionId.Should().Be(first.SessionId);
        fixture.Count("work_sessions").Should().Be(1);

        fixture.Request = InteractionStorageFixture.NewRequest(first.SessionId);
        await fixture.AdmitAsync(newSession: false);
        await fixture.RunAsync(() => fixture.Questions.CreateAsync(fixture.Request,
            new("Synthetic control question", QuestionKind.Text, [], 1, 1, 50, "control-reuse-proof", "builtin"),
            fixture.Time.Now.AddMinutes(5), fixture.Token));
        var afterQuestion = await RunInNewHostAsync();
        afterQuestion.SessionId.Should().NotBe(first.SessionId, "a session that held a question or grant is never reused");

        fixture.Request = InteractionStorageFixture.NewRequest(afterQuestion.SessionId);
        await fixture.RunAsync(async () => await fixture.Store.RecordControlIntentAsync(fixture.Request, fixture.Token));
        await fixture.RunAsync(() => fixture.Store.ChangeIdleLifecycleAsync(fixture.Request, new(1), false, static () => true, fixture.Token));
        var afterDone = await RunInNewHostAsync();
        afterDone.SessionId.Should().NotBe(afterQuestion.SessionId, "a finished session is never reused");
        fixture.Count("work_sessions").Should().Be(3);

        var named = () => fixture.Store.FindControlSessionAsync("session.create.named", fixture.Token).AsTask();
        await named.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData("session.create")]
    [InlineData("session.create.named")]
    [InlineData("session.create.audio-control-x")]
    [InlineData("session.create.audio")]
    [InlineData("SESSION.CREATE.AUDIO-CONTROL")]
    public async Task Only_the_exact_reserved_creator_identifies_a_control_area_and_ordinary_sessions_are_never_found(string action)
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(fixture, HostTaskState.Succeeded);
        await WindowsSqliteSessionWorkspaceTests.Service(fixture, new())
            .CreateAsync(new("Audio control"), RequestOrigin.LocalUi, fixture.Token);
        (await fixture.Store.FindControlSessionAsync("session.create.audio-control", fixture.Token)).Should().BeNull();
        await using var admission = new AudioControlAdmission(fixture.Store, fixture.Store, new(fixture.Tasks));
        var created = await admission.RunAsync(RequestOrigin.LocalUi, static () => true,
            static (request, _) => request, fixture.Token);
        fixture.Count("host_control_sessions").Should().Be(1);
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        (await fixture.Store.FindControlSessionAsync("session.create.audio-control", fixture.Token))!.SessionId
            .Should().Be(created.SessionId);
        var unknown = () => fixture.Store.FindControlSessionAsync(action, fixture.Token).AsTask();
        await unknown.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData("UPDATE host_control_sessions SET area='bundled-control';")]
    [InlineData("UPDATE host_control_sessions SET area='unknown-control';")]
    [InlineData("UPDATE host_control_sessions SET digest=printf('%064d',0);")]
    [InlineData("UPDATE host_control_sessions SET audit_sequence=audit_sequence-1;")]
    [InlineData("DELETE FROM host_control_sessions;")]
    [InlineData("INSERT INTO host_control_sessions SELECT m.session_id,c.area,c.digest,c.audit_sequence "
        + "FROM session_metadata m,host_control_sessions c WHERE m.session_id<>c.session_id;")]
    public async Task Tampered_lost_or_transplanted_control_areas_refuse_startup(string sql)
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        await using var admission = new AudioControlAdmission(fixture.Store, fixture.Store, new(fixture.Tasks));
        await admission.RunAsync(RequestOrigin.LocalUi, static () => true, static (request, _) => request, fixture.Token);
        fixture.Mutate(sql);
        fixture.Reopen();
        await fixture.Store.Invoking(store => store.InitializeAsync(fixture.Token).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Missing_intent_unknown_host_and_denied_original_owner_do_not_create_audio_session()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.Tasks.InitializeAsync(fixture.Token);
        await fixture.Store.InitializeAsync(fixture.Token);
        var uncorrelated = () => fixture.Store.CreateAudioControlSessionAsync(fixture.Request, static () => true, fixture.Token).AsTask();
        await uncorrelated.Should().ThrowAsync<InvalidOperationException>();
        var noIntent = () => fixture.RunAsync(() => fixture.Store.CreateAudioControlSessionAsync(fixture.Request, static () => true, fixture.Token));
        await noIntent.Should().ThrowAsync<InvalidDataException>();
        await fixture.RunAsync(async () => await fixture.Store.RecordControlIntentAsync(fixture.Request, fixture.Token));
        var denied = () => fixture.RunAsync(() => fixture.Store.CreateAudioControlSessionAsync(fixture.Request, static () => false, fixture.Token));
        await denied.Should().ThrowAsync<InvalidOperationException>();
        fixture.Count("work_sessions").Should().Be(0);
        fixture.Count("host_control_sessions").Should().Be(0);
        (await fixture.Store.FindControlSessionAsync("session.create.audio-control", fixture.Token)).Should().BeNull();
    }
}
