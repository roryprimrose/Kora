using Kora.Core.Artifacts;
using Kora.Core.Hosting;

namespace Kora.Application.KnowledgeSources;

public sealed record KnowledgeSourceManageCommand(string Operation, string Name = "", bool Invalid = false)
{
    public sealed record Authority(RequestOrigin Origin, Func<bool> IsCurrent,
        Func<string, Func<bool>, CancellationToken, Task<bool?>> Readback);

    public static IReadOnlyList<string> DiscoveryPhrases { get; } =
        ["source turn off", "source remove", "source manage confirm", "source manage cancel"];

    public static KnowledgeSourceManageCommand? Parse(string input, string assistantName)
    {
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input.TrimStart(), assistantName);
        if (!DiscoveryPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))
            && !text.StartsWith("source manage", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (text.Equals("source manage confirm", StringComparison.OrdinalIgnoreCase)) { return new("confirm"); }
        if (text.Equals("source manage cancel", StringComparison.OrdinalIgnoreCase)) { return new("cancel"); }
        foreach (var (prefix, operation) in new[] { ("source turn off ", "disable"), ("source remove ", "remove") })
        {
            if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { continue; }
            var tail = text[prefix.Length..];
            if (tail.Length < 3 || tail[0] != '"' || tail[^1] != '"') { break; }
            var name = tail[1..^1];
            if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Contains('"') || name.Any(char.IsControl)) { break; }
            return new(operation, name);
        }
        return new("", Invalid: true);
    }
}
