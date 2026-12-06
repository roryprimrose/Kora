namespace Kora.Core.Scripts;

public sealed record ScriptAccessRequest
{
    public ScriptAccessRequest(ScriptResource resource, ScriptOperation operation)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (!Enum.IsDefined(operation)) { throw new InvalidDataException("A script operation must be known."); }
        Resource = resource;
        Operation = operation;
    }

    public ScriptResource Resource { get; }
    public ScriptOperation Operation { get; }
}
