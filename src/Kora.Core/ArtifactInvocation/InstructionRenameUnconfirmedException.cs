namespace Kora.Core.Artifacts;

/// <summary>Intent may be durable; no rollback or completed rename is asserted.</summary>
public sealed class InstructionRenameUnconfirmedException(Exception cause)
    : IOException("The rename didn't finish. Choose Finish rename to complete it; nothing was undone.", cause);
