using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestAuditVoicePreservesOriginAndLinksWhileNativeReadsStayLocal(bool voice)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var reader = new VoiceRequestAuditReader((ICommittedAuthorityAuditReader)f.Store);
        var model = RequestAuditModel(f, composed, reader);
        try
        {
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "original request, never spoken";
            await model.SubmitConversationAsync();
            model.ComposerBody = "latest original request, never spoken";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            var source = model.CaptureRequestAuditSource(static () => true)!.Value;
            source.Message.Should().BeSameAs(model.ConversationMessages.MaxBy(message => message.Sequence));
            var roots = new List<Activity>();
            using var listener = new ActivityListener
            {
                ShouldListenTo = activitySource => string.Equals(activitySource.Name, "Kora.Desktop", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStarted = roots.Add,
            };
            ActivitySource.AddActivityListener(listener);
            using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            if (voice)
            {
                (await model.ReadRequestEvidenceAsync(source.Message, static () => true,
                    RequestOrigin.ActivatedVoice, [new(input.Activity!.Context)], sourceAdmission: source.IsCurrent))
                    .Should().NotBeNull(model.ConversationStatus);
            }
            else { await model.ReadRequestEvidenceAsync(source.Message, static () => true); }
            reader.Requests.Should().ContainSingle().Which.Origin
                .Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            var requestRoot = roots.Single(activity => string.Equals(activity.OperationName, "session.request", StringComparison.Ordinal));
            requestRoot.ParentId.Should().BeNull();
            requestRoot.Links.Select(link => link.Context).Should().Equal(voice ? [input.Activity!.Context] : []);
            var page = model.EvidenceDetails.Should().ContainSingle().Subject.Page;
            page.Records.Should().NotBeEmpty().And.OnlyContain(record =>
                record.Reference.Source == EvidenceSource.AuthorityAudit
                && record.Host!.RequestId == source.Message.Request.RequestId);
            model.ComposerBody.Should().BeEmpty();
        }
        finally { model.Close(); await model.JoinStoreWorkAsync(); }
    }

    [Fact]
    public async Task RequestAuditVoiceRequiresAnExplicitReadAndContinuesOnlyTheSamePageSnapshot()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var reader = new VoiceRequestAuditReader((ICommittedAuthorityAuditReader)f.Store);
        var model = RequestAuditModel(f, composed, reader);
        try
        {
            model.CaptureRequestAuditSource(static () => true).Should().BeNull();
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.CaptureRequestAuditSource(static () => true).Should().BeNull();
            await model.ReadConversationAsync();
            model.CaptureRequestAuditSource(static () => true).Should().BeNull("an empty read page has no request");
            model.ComposerBody = "bounded request-audit source";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            var source = model.CaptureRequestAuditSource(static () => true)!.Value;
            var firstInput = true;
            var first = await model.ReadRequestEvidenceAsync(source.Message, () => firstInput,
                RequestOrigin.ActivatedVoice, [], sourceAdmission: source.IsCurrent);
            first.Should().NotBeNull(model.ConversationStatus);
            first!.Page.Cursor.Should().NotBeNull();
            firstInput = false;
            var second = await model.ReadRequestEvidenceAsync(source.Message, static () => true,
                RequestOrigin.ActivatedVoice, [], first, source.IsCurrent);
            second.Should().NotBeNull(model.ConversationStatus);
            reader.Checkpoints.Should().HaveCount(2);
            reader.Checkpoints[0].Should().BeNull();
            reader.Checkpoints[1].Should().NotBeNull();
            second!.Page.Records.Single().Reference.Should().NotBe(first.Page.Records.Single().Reference);
            await model.ReadConversationAsync();
            source.IsCurrent().Should().BeFalse("reading another page retires the captured snapshot");
            var reads = reader.Requests.Count;
            (await model.ReadRequestEvidenceAsync(source.Message, static () => true,
                RequestOrigin.ActivatedVoice, [], second, source.IsCurrent)).Should().BeNull();
            reader.Requests.Should().HaveCount(reads);
        }
        finally { model.Close(); await model.JoinStoreWorkAsync(); }
    }

    [Fact]
    public async Task RequestAuditVoiceRechecksExactMessageAfterTheEvidenceReadBeforePublication()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var reader = new VoiceRequestAuditReader((ICommittedAuthorityAuditReader)f.Store);
        var model = RequestAuditModel(f, composed, reader);
        try
        {
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "exact source before metadata changes";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            var source = model.CaptureRequestAuditSource(static () => true)!.Value;
            reader.AfterRead = async () =>
            {
                var target = model.SelectedSessionRecord!;
                await composed.Workspace.RenameAsync(target.Authority.SessionId, target.Authority.Generation,
                    target.Metadata!.Revision.Value, new("changed source"), RequestOrigin.LocalUi, f.Token);
            };
            (await model.ReadRequestEvidenceAsync(source.Message, static () => true,
                RequestOrigin.ActivatedVoice, [], sourceAdmission: source.IsCurrent)).Should().BeNull();
            reader.Requests.Should().ContainSingle().Which.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            model.EvidenceDetails.Should().BeEmpty();
        }
        finally { model.Close(); await model.JoinStoreWorkAsync(); }
    }

    private static SessionsViewModel RequestAuditModel(InteractionStorageFixture f, Composition composed,
        VoiceRequestAuditReader reader)
    {
        var model = new SessionsViewModel(composed.Workspace,
            new DurableEvidenceQuery(reader, composed.Access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            composed.Access, NullLogger<SessionsViewModel>.Instance, conversation: composed.Conversation);
        model.PresentEvidenceDetails = (_, current, _) => (current(), "Request audit shown.");
        return model;
    }

    private sealed class VoiceRequestAuditReader(ICommittedAuthorityAuditReader authority) : IEvidenceReader
    {
        internal List<HostRequest> Requests { get; } = [];
        internal List<EvidenceReadCheckpoint?> Checkpoints { get; } = [];
        internal Func<Task>? AfterRead { get; set; }

        public async ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Checkpoints.Add(checkpoint);
            query.Source.Should().Be(EvidenceSource.AuthorityAudit);
            var batch = await authority.ReadAsync(query with { Limit = 1 }, checkpoint, request, now, cancellationToken);
            if (AfterRead is { } change) { await change(); }
            return batch with
            { Candidates = batch.Candidates.Take(1).ToArray(), HasMore = batch.HasMore || batch.Candidates.Count > 1 };
        }
    }
}
