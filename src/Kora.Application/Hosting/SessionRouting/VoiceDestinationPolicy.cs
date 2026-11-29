using System.Collections.Immutable;

using Kora.Core.Conversation.SessionRouting;

using static Kora.Application.Hosting.SessionRouting.SessionRoutingReview;

namespace Kora.Application.Hosting.SessionRouting;

/// <summary>
/// Chooses the non-foreground voice proposal from advice, the last selected chat's idle time and voice routing
/// preferences. The result is a reviewed proposal; acknowledgment and submission authority are unchanged.
/// </summary>
internal static class VoiceDestinationPolicy
{
    internal static VoiceDestinationDecision Decide(VoiceRoutingPreferences? settings, SessionRouteSnapshot snapshot,
        SessionRouteProposal proposal, ImmutableArray<SessionRouteDescriptor> advised,
        SessionRouteDescriptor? lastSelected, TimeSpan? idle)
    {
        if (proposal.Match == SessionRouteMatch.Clear)
        { return Keep(advised[0], PreselectionBasis.Inferred, RecencyBasis.NotApplied, null); }
        if (settings is null)
        {
            return lastSelected is null ? new(null, advised, false, VoiceDestinationDecision.DefaultNewName, RecencyBasis.NotApplied, null, false)
                : Keep(lastSelected, PreselectionBasis.LastSelected, RecencyBasis.SettingsUnavailable, null);
        }
        if (lastSelected is null) { return StartNew(settings, snapshot, proposal, advised, null, RecencyBasis.NotApplied, null); }
        var recency = idle is not { } elapsed ? RecencyBasis.ActivityUnavailable
            : elapsed < settings.Continuation ? RecencyBasis.Recent
            : elapsed >= settings.FreshStart ? RecencyBasis.FreshStart
            : proposal.Match == SessionRouteMatch.NoMatch ? RecencyBasis.IdleUnrelated : RecencyBasis.IdleKept;
        return recency is RecencyBasis.IdleUnrelated or RecencyBasis.FreshStart
            ? StartNew(settings, snapshot, proposal, advised, lastSelected, recency, idle)
            : Keep(lastSelected, PreselectionBasis.LastSelected, recency, idle);
    }

    private static VoiceDestinationDecision StartNew(VoiceRoutingPreferences settings, SessionRouteSnapshot snapshot,
        SessionRouteProposal proposal, ImmutableArray<SessionRouteDescriptor> advised, SessionRouteDescriptor? last,
        RecencyBasis recency, TimeSpan? idle)
    {
        if (proposal.OneOff && settings.OneOff == OneOffDestination.LastChat && last is not null)
        { return Keep(last, PreselectionBasis.LastSelected, recency, idle) with { OneOffApplied = true }; }
        if (proposal.OneOff && settings.OneOff == OneOffDestination.QuickQuestions)
        {
            ImmutableArray<SessionRouteDescriptor> quick = [.. snapshot.Descriptors
                .Where(item => item.Entry.Metadata?.Name == VoiceRoutingPreferences.QuickQuestionsName)];
            return quick.Length switch
            {
                1 => Keep(quick[0], PreselectionBasis.QuickQuestions, recency, idle) with { OneOffApplied = true },
                0 => new(null, Corrections(advised, last), true, VoiceRoutingPreferences.QuickQuestionsName, recency, idle, true),
                _ => new(null, quick, false, VoiceDestinationDecision.DefaultNewName, recency, idle, true),
            };
        }
        return last is null ? new(null, advised, false, VoiceDestinationDecision.DefaultNewName, recency, idle, false)
            : new(null, Corrections(advised, last), true, VoiceDestinationDecision.DefaultNewName, recency, idle, false);
    }

    private static VoiceDestinationDecision Keep(SessionRouteDescriptor destination, PreselectionBasis basis,
        RecencyBasis recency, TimeSpan? idle) =>
        new(new(destination, basis), [destination], false, VoiceDestinationDecision.DefaultNewName, recency, idle, false);

    private static ImmutableArray<SessionRouteDescriptor> Corrections(
        ImmutableArray<SessionRouteDescriptor> advised, SessionRouteDescriptor? last) =>
        last is null ? advised : [last, .. advised.Where(item => item != last)];
}
