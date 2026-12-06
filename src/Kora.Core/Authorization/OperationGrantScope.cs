namespace Kora.Core.Authorization;

public enum OperationGrantScope
{
    Once,
    Session,
    Perpetual,
    /// <summary>A retained refusal: matching use is denied without asking until the record is revoked.</summary>
    Never,
}
