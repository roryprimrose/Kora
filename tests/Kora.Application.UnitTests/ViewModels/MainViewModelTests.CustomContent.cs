using AwesomeAssertions;

using Kora.Application.Definitions;
using Kora.Application.ViewModels;
using Kora.Core.Configuration;
using Kora.Core.Customizations;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Unbound_custom_content_refresh_and_prompt_submission_reset_change_nothing()
    {
        var f = await Fixture.CreateInitializedAsync();

        await f.ViewModel.RefreshCustomContentCommand.ExecuteAsync();
        await f.ViewModel.CustomContentUpdate;
        await f.ViewModel.ResetPromptSubmissionCommand.ExecuteAsync();

        f.ViewModel.CustomContentGroups.Should().OnlyContain(group => group.IsEmpty);
        f.ViewModel.PromptSubmissionDefaults.Should().Be(Kora.Core.Conversation.PromptSubmissionDefaults.Default);
    }

    [Fact]
    public async Task Custom_content_groups_each_kind_by_location_and_switches_items_on_and_off()
    {
        var f = await Fixture.CreateInitializedAsync();
        var control = new CustomContentStub(
            Source("lint", CustomizationKind.Skill, CustomizationScope.BuiltIn),
            Source("notes", CustomizationKind.Skill, CustomizationScope.User),
            Source("broken", CustomizationKind.Skill, CustomizationScope.User, "The file is not valid."),
            Source("style", CustomizationKind.Instruction, CustomizationScope.Kora),
            Source("rewrite", CustomizationKind.Prompt, CustomizationScope.BuiltIn),
            Source("planner", CustomizationKind.Agent, CustomizationScope.Kora));
        control.Disabled.Add("skill.notes");
        f.ViewModel.BindCustomContent(control);
        f.ViewModel.CustomContentGroups.Should().OnlyContain(group => group.IsEmpty);
        control.Lists.Should().Be(0, "nothing is listed until the page is opened");
        await f.ViewModel.RefreshCustomContentCommand.ExecuteAsync();
        await f.ViewModel.CustomContentUpdate;
        FluentActions.Invoking(() => f.ViewModel.BindCustomContent(control)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => f.ViewModel.BindCustomContent(null!)).Should().Throw<ArgumentNullException>();

        var groups = f.ViewModel.CustomContentGroups;
        groups.Select(group => group.Label).Should().Equal("Built-in", "Kora", "User");
        groups.Select(group => group.Count).Should().Equal(1, 0, 2);
        groups[1].IsEmpty.Should().BeTrue("empty locations are still shown");
        groups[0].Items.Single().Should().Match<CustomContentItem>(item => string.Equals(item.Name, "lint", StringComparison.Ordinal) && item.IsEnabled && item.CanChange);
        var notes = groups[2].Items.Single(item => string.Equals(item.Name, "notes", StringComparison.Ordinal));
        notes.IsEnabled.Should().BeFalse();
        notes.Location.Should().Be("C:\\content\\notes");
        var broken = groups[2].Items.Single(item => string.Equals(item.Name, "broken", StringComparison.Ordinal));
        broken.CanChange.Should().BeFalse();
        broken.UnavailableReason.Should().Be("The file is not valid.");

        await notes.EnableCommand.ExecuteAsync();
        f.ViewModel.CustomContentGroups[2].Items.Single(item => string.Equals(item.Name, "notes", StringComparison.Ordinal)).IsEnabled.Should().BeTrue();
        await f.ViewModel.CustomContentGroups[0].Items.Single().DisableCommand.ExecuteAsync();
        f.ViewModel.CustomContentGroups[0].Items.Single().IsEnabled.Should().BeFalse();
        control.Changes.Should().Equal(("skill.notes", false), ("skill.lint", true));

        foreach (var (kind, name) in new[] { (ArtifactSourceKind.Instruction, "style"), (ArtifactSourceKind.Prompt, "rewrite"),
            (ArtifactSourceKind.Agent, "planner") })
        {
            f.ViewModel.SelectedArtifactDirectoryKind = kind;
            f.ViewModel.CustomContentGroups.SelectMany(group => group.Items).Single().Name.Should().Be(name);
        }
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Custom_content_failures_are_shown_and_stale_or_closed_refreshes_change_nothing()
    {
        var f = await Fixture.CreateInitializedAsync();
        var control = new CustomContentStub(Source("notes", CustomizationKind.Skill, CustomizationScope.User));
        f.ViewModel.BindCustomContent(control);
        await f.ViewModel.RefreshCustomContentCommand.ExecuteAsync();
        await f.ViewModel.CustomContentUpdate;
        control.Disabled.Add("skill.notes");
        var lists = control.Lists;
        control.RaiseChanged();
        f.ViewModel.CustomContentGroups[2].Items.Single().IsEnabled.Should().BeFalse("a use change updates the switch");
        control.Lists.Should().Be(lists, "a use change doesn't read the locations again");
        control.Disabled.Clear();
        control.RaiseChanged();

        control.ChangeFailure = new IOException("The preference file is locked.");
        await f.ViewModel.CustomContentGroups[2].Items.Single().DisableCommand.ExecuteAsync();
        f.ViewModel.ResponseTitle.Should().Be("notes wasn’t changed.");
        f.ViewModel.CustomContentGroups[2].Items.Single().IsEnabled.Should().BeTrue("a failed change shows the saved state");

        control.ListFailure = new InvalidDataException("A skill source exceeds 128 packages.");
        await f.ViewModel.RefreshCustomContentCommand.ExecuteAsync();
        await f.ViewModel.CustomContentUpdate;
        f.ViewModel.CustomContentStatus.Should().Be("Custom content couldn’t be read. A skill source exceeds 128 packages.");
        f.ViewModel.CustomContentGroups.Should().OnlyContain(group => group.IsEmpty);

        control.ListFailure = null;
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        control.ListGate = held.Task;
        var refresh = typeof(MainViewModel).GetMethod("RefreshCustomContent",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        refresh.Invoke(f.ViewModel, null);
        var stale = f.ViewModel.CustomContentUpdate;
        control.ListGate = null;
        control.Sources = [];
        refresh.Invoke(f.ViewModel, null);
        await f.ViewModel.CustomContentUpdate;
        control.Sources = [Source("late", CustomizationKind.Skill, CustomizationScope.User)];
        held.SetResult();
        await stale;
        f.ViewModel.CustomContentStatus.Should().BeNull();
        f.ViewModel.CustomContentGroups.Should().OnlyContain(group => group.IsEmpty, "an older listing never replaces a newer one");

        f.ViewModel.Dispose();
        lists = control.Lists;
        refresh.Invoke(f.ViewModel, null);
        await f.ViewModel.CustomContentUpdate;
        control.Lists.Should().Be(lists, "a closed Settings view lists nothing");
    }

    private static CustomizationSource Source(string name, CustomizationKind kind, CustomizationScope scope, string? unavailable = null) =>
        new(kind.ToString().ToLowerInvariant() + "." + name, kind, scope, name, "C:\\content\\" + name,
            CustomizationLayout.PrimaryFile(kind, name), UnavailableReason: unavailable);

    private sealed class CustomContentStub(params CustomizationSource[] sources) : ICustomContentControl
    {
        internal IReadOnlyList<CustomizationSource> Sources { get; set; } = sources;
        internal HashSet<string> Disabled { get; } = new(StringComparer.Ordinal);
        internal List<(string Id, bool Disabled)> Changes { get; } = [];
        internal Exception? ListFailure { get; set; }
        internal Exception? ChangeFailure { get; set; }
        internal Task? ListGate { get; set; }
        internal int Lists { get; private set; }

        public event EventHandler? Changed;

        internal void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

        public async Task<IReadOnlyList<CustomizationSource>> List(Func<bool> eligible, CancellationToken token)
        {
            Lists++;
            eligible().Should().BeTrue();
            var result = Sources;
            if (ListGate is { } gate) { await gate; result = Sources; }
            if (ListFailure is { } failure) { throw failure; }
            return result;
        }

        public bool IsDisabled(CustomizationSource source) => Disabled.Contains(source.Id);

        public Task SetDisabled(CustomizationSource source, bool disabled, Func<bool> eligible, CancellationToken token)
        {
            if (ChangeFailure is { } failure) { throw failure; }
            eligible().Should().BeTrue();
            Changes.Add((source.Id, disabled));
            if (disabled) { Disabled.Add(source.Id); } else { Disabled.Remove(source.Id); }
            return Task.CompletedTask;
        }
    }
}
