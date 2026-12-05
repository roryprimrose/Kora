using Kora.Core.Context;

namespace Kora.Application.Presentation;

public sealed class LiteralFindVoiceTarget(
    Func<bool> current, Func<LiteralFindVoiceCommand, Func<bool>, Task<bool>> apply) : ILiteralFindVoiceTarget
{
    public bool IsCurrent => current();
    public Task<bool> ApplyAsync(LiteralFindVoiceCommand command, Func<bool> admitted) => apply(command, admitted);
}
