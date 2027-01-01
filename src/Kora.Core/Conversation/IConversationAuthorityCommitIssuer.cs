namespace Kora.Core.Conversation;

/// <summary>
/// Hands back the commit for a receipt this store returned, only after that transaction committed, exactly once.
/// Receipts are matched by object identity, so a copied, reconstructed or previously taken receipt yields nothing.
/// </summary>
public interface IConversationAuthorityCommitIssuer
{
    ConversationAuthorityCommit? TakeAuthorityCommit(ConversationSubmissionReceipt receipt);

    /// <summary>
    /// Hands back the commit for a reply-delivery record, keyed by the exact message object passed to that write,
    /// only after it committed, exactly once.
    /// </summary>
    ConversationAuthorityCommit? TakeDeliveryCommit(ConversationMessage message);
}