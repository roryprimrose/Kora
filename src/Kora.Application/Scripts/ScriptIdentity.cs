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
    /// <summary>Begins the identity of every model-written script, so its review is recognised wherever it's decided.</summary>
    internal const string ModelPrefix = "model-script.";

    private ScriptIdentity(string id, string name, string contentDigest, CustomizationScope? scope, string? modelPurpose = null)
    {
        Id = id;
        Name = name;
        ContentDigest = contentDigest;
        Scope = scope;
        ModelPurpose = modelPurpose;
    }

    public string Id { get; }
    public string Name { get; }
    public string ContentDigest { get; }
    public CustomizationScope? Scope { get; }

    /// <summary>
    /// The purpose a model gave for a script it wrote, shown as the model's own words. A model-written script's review is
    /// always shown, whatever the session's permission level; only the user's own grant for this exact text skips it.
    /// </summary>
    public string? ModelPurpose { get; }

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

    /// <summary>
    /// A script a model wrote in a conversation. Its permissions are bound to the exact text, and kept apart from any
    /// other reviewed text, so a changed script asks again. The writer names the model for the user.
    /// </summary>
    public static ScriptIdentity ForModelText(string writer, string text, string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(writer);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return new(ModelPrefix + digest[..32], "Script written by " + writer, digest, null, purpose);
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
