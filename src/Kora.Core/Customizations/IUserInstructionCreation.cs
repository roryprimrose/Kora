namespace Kora.Core.Customizations;

public interface IUserInstructionCreation
{
    Task<IReadOnlyList<InstructionDestination>> ListInstructionDestinations(CancellationToken token);
    Task<CustomizationSource> CreateInstruction(InstructionDestination destination, string name, CancellationToken token);
    Task RequireInstructionDestination(CustomizationSource source, CancellationToken token);
}
