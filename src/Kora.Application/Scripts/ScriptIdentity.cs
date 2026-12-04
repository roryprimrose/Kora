using System.Security.Cryptography;
using System.Text;

using Kora.Core.Customizations;
using Kora.Core.Interaction;
using Kora.Core.Skills;

namespace Kora.Application.Scripts;

/// <summary>
/// Which script a permission belongs to. A built-in skill is bound to its complete package digest, so changed
/// content asks again; reviewed text is identified by its own content.
/// </summary>
public sealed record ScriptIdentity
{
    private ScriptIdentity(string id, string name, string contentDigest, CustomizationScope? scope)
    {
        Id = id;
        Name = name;
        ContentDigest = contentDigest;
        Scope = scope;
    }

    public string Id { get; }
    public string Name { get; }
    public string ContentDigest { get; }
    public CustomizationScope? Scope { get; }

    public static ScriptIdentity ForBuiltInSkill(SkillPackageSnapshot package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return new(package.Manifest.Id, package.Manifest.Name, package.DeclaredResourceDigest, CustomizationScope.BuiltIn);
    }

    public static ScriptIdentity ForReviewedText(string name, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(text);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return new("script." + digest[..32], name, digest, null);
    }

    /// <summary>The complete text a built-in skill runs: each shared helper in load order, then its entry.</summary>
    public static string BuiltInScriptText(SkillPackageSnapshot package)
    {
        ArgumentNullException.ThrowIfNull(package);
        var names = package.Manifest.HelperLoadOrder.Append(package.Manifest.EntryPoint);
        return string.Join("\n", names.Select(name =>
        {
            var file = package.Files.Single(item => string.Equals(item.Name, name, StringComparison.Ordinal));
            return "# " + file.Name + "\n" + file.Text.TrimEnd() + "\n";
        }));
    }
}
