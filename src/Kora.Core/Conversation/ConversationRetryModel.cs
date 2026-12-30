using Kora.Core.Providers;

namespace Kora.Core.Conversation;

/// <summary>The original choice, not permission. The binding includes the account and model definition, never credentials.</summary>
public sealed record ConversationRetryModel(ProviderChoiceId Model, ProviderChoiceId Reasoning,
    ProviderChoiceId Context, ProviderModelBinding Binding);
