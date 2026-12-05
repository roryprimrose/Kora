using Kora.Core.Context;

namespace Kora.Application.Presentation;

/// <summary>A host-bound, focused native Find surface; never a model or history target.</summary>
public interface ILiteralFindVoiceTarget
{
    /// <summary>Gets whether the exact admitted surface remains visible, focused and current.</summary>
    bool IsCurrent { get; }

    /// <summary>Applies one Find operation through the surface's existing native reveal route.</summary>
    Task<bool> ApplyAsync(LiteralFindVoiceCommand command, Func<bool> admitted);
}
