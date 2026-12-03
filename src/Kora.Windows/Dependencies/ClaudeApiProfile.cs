using System.Collections.Immutable;

namespace Kora.Windows.Dependencies;

/// <summary>The fixed Claude Messages API profile and any exact text-stream evidence; not account or use authority.</summary>
public sealed class ClaudeApiProfile
{
    public static ClaudeApiProfile Default { get; } = new();

    public ClaudeApiProfile(IEnumerable<ClaudeTextStreamProfile>? textStreams = null)
    {
        TextStreams = (textStreams ?? []).ToImmutableArray();
        if (TextStreams.Any(profile => profile.InputTokens is < 1 or > 8192
            || profile.OutputTokens is < 1 or > 4096) || TextStreams.Distinct().Count() != TextStreams.Length)
        { throw new InvalidDataException("Claude text-stream evidence requires unique exact bounded profiles."); }
    }

    public ImmutableArray<ClaudeTextStreamProfile> TextStreams { get; }
    public string Adapter => "anthropic-messages-meai-sdk-v5";
    public string ApiVersion => "2023-06-01";
}
