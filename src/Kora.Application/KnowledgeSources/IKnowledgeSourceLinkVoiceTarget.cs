namespace Kora.Application.KnowledgeSources;

public interface IKnowledgeSourceLinkVoiceTarget
{
    bool IsCurrent { get; }
    string Status { get; }
    Task<string> PrepareVoiceReviewAsync(KnowledgeSourceLinkVoiceCommand command, Func<bool> admitted, CancellationToken token);
    void CompleteVoiceReadback();
    Task ConfirmVoiceReviewAsync(KnowledgeSourceLinkVoiceCommand.Operation operation, CancellationToken token);
    void CancelVoiceReview();
}
