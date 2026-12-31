using AwesomeAssertions;

using Kora.Controls;

namespace Kora.Windows.IntegrationTests.KnowledgeSources;

public sealed class ComponentCategoryFolderTests
{
    private static readonly string[] KoraRoots = [@"C:\Users\pat\AppData\Local\Kora", @"C:\Users\pat\AppData\Roaming\Kora\"];

    [Theory]
    [InlineData(@"C:\Users\pat\AppData\Local\Kora", "Kora")]
    [InlineData(@"c:\users\PAT\appdata\roaming\kora\Sessions\notes", "Kora")]
    [InlineData(@"C:\Users\pat\AppData\Local\KoraOther", "User")]
    [InlineData(@"C:\Users\pat\Documents\Notes", "User")]
    [InlineData(@"C:\Users\pat", "User")]
    [InlineData(@"C:\Users\patricia\Notes", "Other")]
    [InlineData(@"D:\Shared\Notes", "Other")]
    public void FolderIsClassifiedByTheWholeFolderItIsIn(string path, string expected) =>
        ComponentCategories.ForFolder(path, KoraRoots, @"C:\Users\pat").ToString().Should().Be(expected);
}
