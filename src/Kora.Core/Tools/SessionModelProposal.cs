using Kora.Core.Providers;

namespace Kora.Core.Tools;

/// <summary>An inert chat model suggestion; only the original user's review and separate confirmation can apply it.</summary>
public sealed record SessionModelProposal(Guid Id, SessionProviderOverrides Policy, ProviderProfileTuple? Effective,
    SessionModelLabels? Labels, ProviderSelectionAvailability Availability, DateTimeOffset ExpiresAt)
{
    public const string ReviewPhrase = "review model suggestion";
    public bool RequiresOriginalUserConfirmation => true;
    public bool Applied => false;
    public string Review => "The user must say or type '" + ReviewPhrase + "' and then confirm the readback.";
}
