using System.Windows.Input;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Application.KnowledgeSources;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Kora.KnowledgeSources;
using Kora.NativeUxFixture;
using Kora.Windows.Context;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.KnowledgeSources;

namespace Kora.Windows.IntegrationTests.KnowledgeSources;

/// <summary>List reloads that land while a voice-opened folder check is in progress.</summary>
[Collection(nameof(HeadlessUiTestGroup))]
public sealed class KnowledgeSourcesWindowReloadTests
{
    [Theory]
    [InlineData("first-load")]
    [InlineData("before-check")]
    [InlineData("before-read")]
    [InlineData("before-save")]
    [InlineData("selected-unchanged")]
    [InlineData("selected-changed")]
    public Task ReloadDuringVoicePickerFlowKeepsTheCheckOrClosesItWithPlainFeedback(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var scratch = Directory.CreateDirectory(Path.Combine(OwnedStorageFixture.ScratchParent(),
                ".reload-knowledge-" + Guid.NewGuid().ToString("N")));
            try
            {
                var picked = Directory.CreateDirectory(Path.Combine(scratch.FullName, "picked")).FullName;
                var other = Directory.CreateDirectory(Path.Combine(scratch.FullName, "other")).FullName;
                await File.WriteAllTextAsync(Path.Combine(picked, "notes.md"), "inert source", fixture.Token);
                await File.WriteAllTextAsync(Path.Combine(other, "other.md"), "other source", fixture.Token);
                var store = new WindowsKnowledgeSourceStore(fixture);
                var inspector = new WindowsLocalFileInspector(fixture);
                var operations = new KnowledgeSourceOperations();
                var manager = new KnowledgeSourceManager(inspector, store, new Audit(), TimeProvider.System) { Ownership = operations };
                var outside = new KnowledgeSourceManager(inspector, store, new Audit(), TimeProvider.System) { Ownership = operations };
                var selecting = boundary is "selected-unchanged" or "selected-changed";
                var existing = selecting ? await PublishAsync(outside, "Existing", other, fixture.Token) : null;
                var picker = new Picker();
                using var window = new KnowledgeSourcesWindow(fixture.Main, manager, picker);
                window.Show();
                try
                {
                    if (boundary is not "first-load")
                    { await WaitFor(() => window.View.IsQuiescent && Shows(window, selecting ? "Existing - ready" : null), fixture.Token); }
                    if (selecting)
                    {
                        var list = KnowledgeSourceLists.Shown(window);
                        list.SelectedItem = list.Items.OfType<KnowledgeSource>().Single();
                    }
                    using (var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                        HostActivityLayer.Desktop, HostOperation.Request))
                    {
                        var opening = window.View.OpenRegistrationPickerAsync(() => true, () => { }, () => Task.FromResult(true),
                            fixture.Token);
                        picker.Selection.SetResult(picked);
                        await opening;
                    }
                    if (boundary is "before-check") { await ReloadAsync("Before check"); }
                    Field(window, "Source name").Text = "Selected folder";
                    await Press(window, "Check folder");
                    manager.Review.Should().NotBeNull(Status(window));
                    if (boundary is "before-read") { await ReloadAsync("Before read"); }
                    await Press(window, "Read these files");
                    Status(window).Should().NotContain("didn't finish");
                    var save = Command(window, "Save copy");
                    if (boundary is "before-save") { await ReloadAsync("Before save"); }
                    if (boundary is "selected-unchanged")
                    {
                        await ReloadAsync("Unrelated");
                        KnowledgeSourceLists.Shown(window).SelectedItem.Should().BeOfType<KnowledgeSource>()
                            .Which.Id.Should().Be(existing!.Id);
                    }
                    if (boundary is "selected-changed")
                    {
                        await store.DisableAsync(existing!, fixture.Token);
                        operations.NotifyInventoryChanged();
                        await WaitFor(() => window.View.IsQuiescent && Status(window).Contains("Nothing was saved", StringComparison.Ordinal),
                            fixture.Token);
                        Status(window).Should().Be("The selected knowledge source changed, so the check you had open was closed. "
                            + "Nothing was saved. Start again if you still want to make this change.");
                        Buttons(window).Should().NotContain(button => string.Equals(button.Content as string, "Save copy", StringComparison.Ordinal));
                        await ((AsyncCommand)save).ExecuteAsync();
                        (await store.ListAsync(fixture.Token)).Should().NotContain(source => source.Name == "Selected folder");
                        return;
                    }
                    await ((AsyncCommand)save).ExecuteAsync();
                    (await store.ListAsync(fixture.Token)).Should().ContainSingle(source => source.Name == "Selected folder", Status(window));
                    Status(window).Should().Be("Source saved.");
                }
                finally { await window.StopAsync(); }

                async Task ReloadAsync(string name)
                {
                    await PublishAsync(outside, name, other, fixture.Token);
                    await WaitFor(() => window.View.IsQuiescent && Shows(window, name + " - ready"), fixture.Token);
                    Status(window).Should().NotContain("didn't finish");
                }
            }
            finally { scratch.Delete(recursive: true); }
        });

    private static async Task<KnowledgeSource> PublishAsync(KnowledgeSourceManager manager, string name, string folder,
        CancellationToken token)
    {
        using var local = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        var review = await manager.ReviewAsync(name, folder, null, () => true, token);
        var candidate = await manager.CaptureAsync(review.ReviewId, () => true, token);
        return await manager.PublishAsync(candidate, () => true, token);
    }

    private static bool Shows(KnowledgeSourcesWindow window, string? rowStart)
    {
        if (rowStart is null) { return true; }
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<TextBlock>().Any(block =>
            block.Text?.StartsWith(rowStart, StringComparison.Ordinal) == true);
    }

    private static string Status(KnowledgeSourcesWindow window)
    {
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<TextBlock>()
            .SingleOrDefault(item => string.Equals(AutomationProperties.GetName(item), "Knowledge sources status", StringComparison.Ordinal))
            ?.Text ?? string.Empty;
    }

    private static TextBox Field(KnowledgeSourcesWindow window, string name) =>
        window.GetVisualDescendants().OfType<TextBox>().Single(item =>
            string.Equals(AutomationProperties.GetName(item), name, StringComparison.Ordinal));

    private static IEnumerable<Button> Buttons(KnowledgeSourcesWindow window)
    {
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<Button>();
    }

    private static ICommand Command(KnowledgeSourcesWindow window, string caption) =>
        Buttons(window).Single(button => string.Equals(button.Content?.ToString(), caption, StringComparison.Ordinal)).Command!;

    private static Task Press(KnowledgeSourcesWindow window, string caption) => ((AsyncCommand)Command(window, caption)).ExecuteAsync();

    private static async Task WaitFor(Func<bool> observable, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!observable()) { await Task.Delay(20, timeout.Token); }
    }

    private sealed class Picker : IUserFolderPicker
    {
        internal TaskCompletionSource<string?> Selection { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<string?> SelectFolderAsync(CancellationToken cancellationToken) => Selection.Task;
    }

    private sealed class Audit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) { }
    }
}
