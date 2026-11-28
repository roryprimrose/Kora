using AwesomeAssertions;
using Kora.Core.Screen;

namespace Kora.Core.UnitTests.Screen;

public sealed class WindowMatcherTests
{
    private static readonly CapturableWindow Application = Window(1, "Untitled", "  Visual\tStudio  ", "devenv.exe", zOrder: 9);
    private static readonly CapturableWindow ExactTitle = Window(2, "Visual Studio", "Shell", "shell.exe", zOrder: 8);
    private static readonly CapturableWindow TitleContains = Window(3, "Kora.slnx - Visual Studio Preview", "Shell", "shell.exe", zOrder: 7);
    private static readonly CapturableWindow ApplicationContains = Window(4, "Readme", "Microsoft Visual Studio Code", "code.exe", zOrder: 6);
    private static readonly CapturableWindow Tokens = Window(5, "Studio for visual work", "Paint", "mspaint.exe", zOrder: 5);
    private static readonly CapturableWindow Unrelated = Window(6, "Inbox", "Mail", "mail.exe", zOrder: 0);

    [Fact]
    public void Higher_score_tiers_win_over_topmost_windows()
    {
        List<CapturableWindow> windows = [Unrelated, Tokens, ApplicationContains, TitleContains, ExactTitle, Application];
        foreach (var expected in new[] { Application, ExactTitle, TitleContains, ApplicationContains, Tokens })
        {
            WindowMatcher.Find(windows, "VISUAL  studio", includeKoraWindows: false).Should().BeSameAs(expected);
            windows.Remove(expected);
        }
        WindowMatcher.Find(windows, "visual studio", includeKoraWindows: false).Should().BeNull();
    }

    [Fact]
    public void Process_names_match_exactly_or_partially_without_the_executable_suffix()
    {
        var edge = Window(7, "New tab", "Microsoft Edge", "msedge.exe", zOrder: 4);
        var titled = Window(8, "msedge", "Other", "other.exe", zOrder: 0);
        WindowMatcher.Find([titled, edge], "MSEDGE.exe", includeKoraWindows: false).Should().BeSameAs(edge);
        var foobar = Window(9, "Main", "Tool", "foobar.exe", zOrder: 0);
        WindowMatcher.Find([Unrelated, foobar], "foo", includeKoraWindows: false).Should().BeSameAs(foobar);
    }

    [Fact]
    public void Equal_scores_prefer_the_topmost_window()
    {
        var lower = Window(10, "a.txt", "Notepad", "notepad.exe", zOrder: 3);
        var upper = Window(11, "b.txt", "Notepad", "notepad.exe", zOrder: 1);
        WindowMatcher.Find([lower, upper], "notepad", includeKoraWindows: false).Should().BeSameAs(upper);
    }

    [Fact]
    public void Kora_windows_are_excluded_unless_requested()
    {
        var kora = Window(12, "Kora", "Kora", "Kora.exe", zOrder: 0, isKora: true);
        var notes = Window(13, "Kora notes", "Notepad", "notepad.exe", zOrder: 5);
        WindowMatcher.Find([kora, notes], "kora", includeKoraWindows: false).Should().BeSameAs(notes);
        WindowMatcher.Find([kora, notes], "kora", includeKoraWindows: true).Should().BeSameAs(kora);
        WindowMatcher.Find([kora], "kora", includeKoraWindows: false).Should().BeNull();
    }

    [Fact]
    public void Queries_that_normalize_to_nothing_match_no_window() =>
        WindowMatcher.Find([Unrelated, Application], " .EXE ", includeKoraWindows: true).Should().BeNull();

    [Fact]
    public void Invalid_arguments_are_rejected()
    {
        FluentActions.Invoking(() => WindowMatcher.Find(null!, "notepad", false)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => WindowMatcher.Find([Unrelated], " ", false)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => WindowMatcher.Find([Unrelated], null!, false)).Should().Throw<ArgumentNullException>();
    }

    private static CapturableWindow Window(long handle, string title, string application, string process, int zOrder,
        bool isKora = false) =>
        new(handle, title, application, process, (int)handle + 100, new(0, 0, 800, 600), isKora, zOrder);
}
