using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

/// <summary>Private, advisory duplicate checks for one idle lane. Never a settlement or dispatch receipt.</summary>
public sealed record ConversationContinuation(ConversationDispatchControl Control,
    ImmutableDictionary<HostRequest, string> Unconfirmed)
{
    public bool IsDistinct(string body) => !Unconfirmed.ContainsValue(PromptKey(body));

    // Compare without retaining another copy of the message. Never change the submitted text.
    public static string PromptKey(string body) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(string.Join(' ', body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant())));
}
