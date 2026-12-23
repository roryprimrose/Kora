using System.Security.Cryptography;
using System.Text;


namespace Kora.Application.Scripts;

/// <summary>
/// Which script a permission belongs to. A script is identified by its own content, so changed text asks again.
/// </summary>
public sealed record ScriptIdentity
{
    /// <summary>Begins the identity of every model-written script, so its review is recognised wherever it's decided.</summary>
    internal const string ModelPrefix = Core.Scripts.SavedScriptInspection.ModelPrefix;

    private ScriptIdentity(string id, string name, string contentDigest, string? modelPurpose = null)
    {
        Id = id;
        Name = name;
        ContentDigest = contentDigest;
        ModelPurpose = modelPurpose;
    }

    public string Id { get; }
    public string Name { get; }
    public string ContentDigest { get; }

    /// <summary>
    /// The purpose a model gave for a script it wrote, shown as the model's own words. A model-written script's review is
    /// always shown, whatever the session's permission level; only the user's own grant for this exact text skips it.
    /// </summary>
    public string? ModelPurpose { get; }
    internal Core.Scripts.SavedScriptInspection? Inspection { get; private init; }

    public static ScriptIdentity ForReviewedText(string name, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(text);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return new("script." + digest[..32], name, digest);
    }

    /// <summary>
    /// A script a model wrote in a conversation. Its permissions are bound to the exact text, and kept apart from any
    /// other reviewed text, so a changed script asks again. The writer names the model for the user.
    /// </summary>
    public static ScriptIdentity ForModelText(string writer, string text, string purpose, string? model = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(writer);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return new(ModelPrefix + digest[..32], "Script written by " + writer, digest, purpose)
        {
            Inspection = new(text, model ?? writer, purpose, writer),
        };
    }
}
