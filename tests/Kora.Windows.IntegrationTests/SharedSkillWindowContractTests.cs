using System.Xml.Linq;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SharedSkillWindowContractTests
{
    [Fact]
    public Task OpeningSharedSkillsBeforePresentationKeepsRefreshGuidanceLocalToTheInspector() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            using var controller = new SharedSkillSourcesWindowController(fixture.Main, fixture.SharedSkills, static () => true,
                NullLogger<SharedSkillSourcesWindowController>.Instance);
            var owner = new Window();
            owner.Show();
            try
            {
                controller.BindWorkbench(() => owner, static _ => { });
                fixture.Main.ReportHostInteractionFailure("Check the original conversation before sending again.");
                controller.Open();
                var view = controller.View!;
                view.IsNativePresented.Should().BeFalse();
                owner.Content = view;
                owner.UpdateLayout();
                view.FindControl<TextBlock>("SharedStatus")!.Text.Should().Contain("Choose Refresh");
                view.Close();
                fixture.Main.ResponseBody.Should().Be("Check the original conversation before sending again.");
            }
            finally { owner.Close(); }
        });

    [Theory]
    [InlineData("cancel")]
    [InlineData("stale")]
    [InlineData("audit-failed")]
    [InlineData("selected")]
    public Task SharedFolderPickerDoesNotRefreshOrCreateNativeAuthorityBeforeSelection(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var selected = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            RequestOrigin? pickerOrigin = null;
            var current = true;
            using var controller = new SharedSkillSourcesWindowController(fixture.Main, fixture.SharedSkills, () => current,
                NullLogger<SharedSkillSourcesWindowController>.Instance,
                (_, _) => { pickerOrigin = HostActivity.RequireCurrent().Request.Origin; return selected.Task; });
            var native = new List<Activity>();
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStarted = activity => { if (activity.GetTagItem("kora.origin") is "LocalUi") { native.Add(activity); } },
            };
            ActivitySource.AddActivityListener(listener);
            using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Desktop, HostOperation.Request);
            var target = controller.CaptureRegisterPicker()!;
            target.Should().NotBeNull();
            var presented = false;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var opening = target.OpenAsync(() => current, () => presented = true, () => completion.Task, fixture.Token);
            presented.Should().BeTrue();
            pickerOrigin.Should().Be(RequestOrigin.ActivatedVoice);
            native.Should().BeEmpty();
            if (boundary is "stale") { current = false; }
            selected.SetResult(boundary is "cancel" ? null : @"C:\Synthetic\shared-root");
            completion.SetResult(boundary is not "audit-failed");
            await opening;
            if (boundary is "selected")
            {
                native.Should().NotBeEmpty();
                string.Join("\n", controller.View!.GetVisualDescendants().OfType<TextBlock>().Select(item => item.Text)).Should()
                    .Contain("The shared source could not be read or changed. Nothing was enabled or sent to a model.",
                    "the fixture denies real profile roots rather than admitting speculative registration");
            }
            else { native.Should().BeEmpty(); }
            controller.View!.Close();
        });

    [Fact]
    public void Shared_native_review_has_explicit_read_consent_accessible_exact_source_and_no_active_content_routes()
    {
        var document = XDocument.Parse(Read("SharedSkillSourcesView.axaml"));
        foreach (var name in new[] { "SourceSelector", "SharedStatus", "SharedPackageSelector", "SharedIdentity", "SharedSource", "UninspectedEntries",
            "SharedQuery", "SharedFilter", "SearchSharedPackages", "ClearSharedSearch", "SharedSearchStatus", "IdentityFind" })
        {
            var control = document.Descendants().Single(element => element.Attributes().Any(attribute =>
                string.Equals(attribute.Name.LocalName, "Name", StringComparison.Ordinal)
                && string.Equals(attribute.Value, name, StringComparison.Ordinal)));
            control.Attribute("AutomationProperties.Name")!.Value.Should().NotBeNullOrWhiteSpace();
        }
        foreach (var source in document.Descendants().Where(element => element.Name.LocalName is "TextBox"
            && element.Attributes().Any(attribute => string.Equals(attribute.Name.LocalName, "Name", StringComparison.Ordinal)
                && attribute.Value is not "SharedQuery")))
        {
            source.Attribute("IsReadOnly")!.Value.Should().Be("True");
            source.Attribute("IsUndoEnabled")!.Value.Should().Be("False");
        }
        var code = Read("SharedSkillSourcesView.axaml.cs");
        code.Should().Contain("package.Text").And.Contain("package.RevisionDigest")
            .And.Contain("package.SourceQualifiedIdentity").And.Contain("package.UnavailableReasons")
            .And.Contain("ContextMenu = null").And.Contain("ContextFlyout = null")
            .And.NotContain("Markdown.Parse").And.NotContain("HttpClient").And.NotContain("Process.Start")
            .And.NotContain("Clipboard").And.NotContain("File.Write").And.NotContain("ArtifactDefinition");
        var controller = Read("SharedSkillSourcesWindowController.cs");
        controller.Should().Contain("PrivacyClosureRequested").And.Contain("lifetime?.Cancel()")
            .And.Contain("exception.GetType().Name").And.NotContain("exception.Message")
            .And.NotContain("exception.ToString()");
        controller.Should().Contain("ClearPrivateContent()");
        controller.Should().Contain("RunAsync(UnregisterAsync, supersede: true)")
            .And.Contain("previous.CancelAsync()").And.Contain("opened.ClearCatalogue()")
            .And.Contain("CurrentWindow(opened, token)").And.Contain("opened.SelectedSource != source")
            .And.Contain("opened.RegisteredSources").And.Contain("ConfirmWithdrawalAsync(source, token)")
            .And.Contain("discovery.UnregisterAsync(source, confirmedSources");
        Read("SharedSkillSourcesView.Withdrawal.cs").Should().Contain("source.DirectoryIdentity")
            .And.Contain("source.Id:N").And.Contain("JsonSerializer.Serialize(source.ProfileRelativeRoot)")
            .And.Contain("dialog.ShowDialog<bool>").And.NotContain("StorageProvider");
    }

    private static string Read(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        { directory = directory.Parent; }
        if (directory is null) { throw new InvalidOperationException("The source contract fixture is unavailable."); }
        return File.ReadAllText(Path.Combine(directory.FullName, "src", "Kora", name));
    }
}
