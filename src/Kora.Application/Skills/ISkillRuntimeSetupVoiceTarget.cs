using Kora.Core.Hosting;

namespace Kora.Application.Skills;

public interface ISkillRuntimeSetupVoiceTarget
{
    bool IsCurrent { get; }
    Task<string> ExecuteAsync(SkillReviewCommand.RuntimeOperation action, RequestOrigin origin, Func<bool> eligible,
        Func<string, Func<bool>, CancellationToken, Task> speak);
}
