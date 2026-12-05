using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionAttentionTests
{
    [Fact]
    public async Task Other_session_attention_opens_that_session_and_clears_only_its_reply()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var first = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            var second = f.Request.SessionId;
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            try
            {
                await model.RefreshAsync();
                var firstEntry = model.Sessions.Single(row => row.Authority.SessionId == first);
                var secondEntry = model.Sessions.Single(row => row.Authority.SessionId == second);
                await model.OpenAsync(firstEntry);
                model.HasOtherSessionsNeedingAttention.Should().BeFalse();

                model.MarkAttention(second, SessionAttentionReason.Reply);
                model.MarkAttention(second, SessionAttentionReason.Question);
                model.NeedsAttention(second).Should().BeTrue();
                model.AttentionSummary.Should().Be("1 other session needs you");

                await model.OpenNextAttentionAsync();
                model.SelectedSessionRecord.Should().Be(secondEntry);
                model.HasOtherSessionsNeedingAttention.Should().BeFalse("the open session is not another session");

                await model.OpenAsync(firstEntry);
                model.NeedsAttention(second).Should().BeTrue("opening clears the finished reply, not a waiting question");
                model.ClearAttention(second, SessionAttentionReason.Question);
                model.NeedsAttention(second).Should().BeFalse();
                model.AttentionSummary.Should().BeEmpty();
            }
            finally { model.Close(); }
        });
    }
}
