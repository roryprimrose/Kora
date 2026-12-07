using Kora.Core.Context.EvidenceAnswers;
using Kora.Core.Conversation;

namespace Kora.Application.Diagnostics.EvidenceAnswers;

public interface IEvidenceAnswerConversation
{
    /// <summary>Submit once to the fresh destination, preserving the review's original input origin.</summary>
    Task<ConversationSubmissionReceipt> SubmitAsync(EvidenceAnswerReview review, Func<bool> current,
        Func<CancellationToken, Task> validate, CancellationToken token);
    Task JoinAsync();
}
