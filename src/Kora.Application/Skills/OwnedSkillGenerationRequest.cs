namespace Kora.Application.Skills;

public sealed record OwnedSkillGenerationRequest(
    string Purpose, string Input, string Output, OwnedSkillAuthoringAuthority Authority)
{
    /// <summary>Requires the bounded purpose, expected input and expected output before any disclosure or generation.</summary>
    public void RequireComplete()
    {
        if (string.IsNullOrWhiteSpace(Purpose) || string.IsNullOrWhiteSpace(Input) || string.IsNullOrWhiteSpace(Output))
        { throw new InvalidDataException("Supply the bounded purpose, expected input (or explicitly none) and expected output. Nothing sent or saved."); }
    }
}
