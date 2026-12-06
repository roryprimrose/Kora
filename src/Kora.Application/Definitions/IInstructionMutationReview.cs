using Kora.Core.Artifacts;

namespace Kora.Application.Definitions;

/// <summary>Native exact-byte review of a change to an owned definition.</summary>
public interface IInstructionMutationReview
{
    /// <summary>Confirms the exact original and proposed bytes.</summary>
    Task<bool> Confirm(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? proposed, CancellationToken token);
}