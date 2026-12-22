using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionListAccessibilityTests
{
    [Fact]
    public async Task Session_rows_are_announced_by_their_visible_name_not_the_record_text()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            await model.RefreshAsync();
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var row = view.SessionListFor(model.Sessions.Single()).GetVisualDescendants().OfType<ListBoxItem>().Single();
                var visible = row.GetVisualDescendants().OfType<TextBlock>().Single(block => block.TextTrimming == Avalonia.Media.TextTrimming.CharacterEllipsis).Text;
                // Kora names every session; the row shows and announces that name, not the record text.
                visible.Should().Be("Test conversation");
                ControlAutomationPeer.CreatePeerForElement(row).GetName().Should().Be(visible);
            }
            finally { window.Close(); model.Close(); }
        });
    }
}
