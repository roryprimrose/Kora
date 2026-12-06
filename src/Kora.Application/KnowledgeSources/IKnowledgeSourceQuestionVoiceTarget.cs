namespace Kora.Application.KnowledgeSources;

public interface IKnowledgeSourceQuestionVoiceTarget
{
    bool IsCurrent { get; }
    string Status { get; }
    Task<string> ExecuteVoiceAsync(KnowledgeSourceQuestionVoiceCommand command, Func<bool> admitted, CancellationToken token);
    Task<string> PrepareVoiceAnswerAsync(Func<bool> admitted, CancellationToken token);
    void CompleteVoiceReadback();
    Task ConfirmVoiceAnswerAsync(CancellationToken token);
    void CancelVoiceQuestion();
}
