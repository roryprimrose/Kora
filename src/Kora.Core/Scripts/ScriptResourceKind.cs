namespace Kora.Core.Scripts;

public enum ScriptResourceKind
{
    /// <summary>A program the script runs with the user's normal account access.</summary>
    Program,
    /// <summary>A website, identified by its scheme and server only.</summary>
    WebAddress,
}
