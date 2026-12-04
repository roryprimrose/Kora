namespace Kora.Core.Dependencies;

/// <summary>
/// The longest reply a model may write in one ordinary conversation turn: its answer, any script it offers and the
/// script's returned result together. Chosen per service and captured when the turn starts.
/// </summary>
public enum ModelReplySize
{
    Small,
    Medium,
    Large,
    ExtraLarge,
}
