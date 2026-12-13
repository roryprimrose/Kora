namespace Kora.Application.Hosting;

internal interface IConversationAttemptBinding : IAsyncDisposable
{
    ValueTask JoinAsync();
}
