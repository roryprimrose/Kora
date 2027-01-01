using System.Collections.Concurrent;

namespace Kora.Application.KnowledgeSources;

internal sealed class KnowledgeSourceOperations
{
    private int busy;
    private readonly ConcurrentDictionary<KnowledgeSourceAnswerUse, byte> answerUses = new();

    internal event EventHandler? InventoryChanged;
    internal bool TryEnter() => Interlocked.CompareExchange(ref busy, 1, 0) == 0;
    internal void Leave() => Volatile.Write(ref busy, 0);
    internal void Register(KnowledgeSourceAnswerUse use) => answerUses.TryAdd(use, 0);
    internal void Release(KnowledgeSourceAnswerUse use) => answerUses.TryRemove(use, out _);

    internal async Task RevokeAsync(Guid sourceId)
    {
        foreach (var use in answerUses.Keys.Where(use => use.Sources.Any(item => item.Source.Id == sourceId)))
        {
            await use.DisposeAsync().ConfigureAwait(false);
            Release(use);
        }
    }

    internal void NotifyInventoryChanged() => InventoryChanged?.Invoke(this, EventArgs.Empty);
}
