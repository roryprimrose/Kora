using Kora.Core.Artifacts;
using Kora.Core.Customizations;

namespace Kora.Core.Dependencies;

public static class SensitiveDataInstruction
{
    public const string Id = "kora.instruction.sensitive-data";
    private const string ResourceId = "Kora.Instructions.SensitiveData";
    private const string ReviewedDigest = "105040bde7507c4dbea5ce75f239e7799c75cc3f18a2eee8cdd827524355194e";

    private static readonly Lazy<CustomizationFile> Resource = new(() =>
        Load(typeof(SensitiveDataInstruction).Assembly.GetManifestResourceStream));

    public static CustomizationFile File => Resource.Value;

    /// <summary>Included unless the user turned it off in Customizations.</summary>
    public static bool IsIncluded(IArtifactUsePolicy? usePolicy) => usePolicy?.IsTurnedOffByUser(Id) != true;

    // Compose only the native system message. Some providers also send the serialized context as user data.
    public static string ApplyTo(string systemPolicy, bool included) =>
        included ? systemPolicy + "\n\n" + File.Text : systemPolicy;

    internal static CustomizationFile Load(Func<string, Stream?> openResource)
    {
        using var stream = openResource(ResourceId)
            ?? throw new InvalidDataException("The required sensitive data instruction is missing.");
        if (stream.Length is 0 or > ModelContextEnvelope.MaximumInputUtf8Bytes)
        { throw new InvalidDataException("The required sensitive data instruction is empty or too large."); }
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        var file = new CustomizationFile("sensitive-data.instructions.md", bytes);
        if (!string.Equals(file.Digest, ReviewedDigest, StringComparison.Ordinal))
        { throw new InvalidDataException("The required sensitive data instruction differs from the reviewed resource."); }
        return file;
    }
}
