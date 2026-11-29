using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    /// <summary>Opens the most recently active Active chat when none is selected, as the compact window's chat.</summary>
    public async Task OpenMostRecentChatAsync()
    {
        if (closed || selected is not null || conversation is null || !CanRead) { return; }
        if (!HasSessionListPage) { await RefreshAsync(); }
        SessionWorkspaceEntry? recent = null;
        await RunAsync(async () =>
        {
            var latest = DateTimeOffset.MinValue;
            foreach (var entry in Sessions.Where(entry => entry.Authority.IsActive).ToArray())
            {
                // Passive retention observation: reading it never renews the session's activity.
                var activity = (await service.ReadRetentionAsync(entry.Authority.SessionId, lifetime.Token)).State.LastMeaningfulActivity;
                if (recent is null || activity > latest) { (recent, latest) = (entry, activity); }
            }
        });
        if (recent is not null && selected is null && Sessions.Contains(recent)) { await OpenAsync(recent); }
    }
}
