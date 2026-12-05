using System.Collections.Immutable;

namespace Kora.Application.Documentation;

public interface IUserDocumentationProvider
{
    IReadOnlyList<UserDocumentationPage> GetPages();

    UserDocumentationPage GetStartPage();

    // Keyed by the exact relative Markdown reference, for example "images/name.png".
    IReadOnlyDictionary<string, UserDocumentationImage> GetImages() =>
        ImmutableDictionary<string, UserDocumentationImage>.Empty;
}
