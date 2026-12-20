using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("app")]
    [InlineData("session")]
    [InlineData("model-bound")]
    [InlineData("session-no-app")]
    [InlineData("captured")]
    public async Task SignedInToolAdmissionResolvesOnlyTheExactCachedProfileWithoutProviderOrPreferenceEffects(string route)
    {
        using var f = new Fixture();
        var source = await SignedInCatalogue(f);
        var tuple = Profile(ProviderService.Copilot);
        if (route is "model-bound")
        { tuple = ProviderProfileRules.Bind(tuple, source.Value!, f.Time.Now)!; }
        if (route is "captured")
        {
            var captured = SessionProviderBaseline.Capture(new(ProviderService.Copilot, [tuple]));
            f.ProfileRead = () => new(f.Session, 0, SessionProviderOverrides.Inherit, false, Baseline: captured);
            f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        }
        else if (route is "session" or "session-no-app")
        {
            f.SessionOverrides = new(ProviderService.Copilot, tuple.Model, tuple.Reasoning, tuple.Context, tuple);
            f.ProfilePreferences.Value = route is "session-no-app" ? null : new(ProviderService.Local, [Profile()]);
        }
        else { f.ProfilePreferences.Value = new(ProviderService.Copilot, [tuple]); }
        var admission = new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, source, f.Time);

        (await admission.ResolveAsync(f.Session, Token)).Should().Be(Profile(ProviderService.Copilot));

        source.Reads.Should().Be(2);
        f.ProfileCatalogue.Calls.Should().Be(1, "only fixture setup observes; admission reads the separate cached seam");
        f.ProfileCatalogue.Refreshes.Should().BeEmpty();
        f.ProfilePreferences.Writes.Should().Be(0);
        f.Audits.Should().BeEmpty();
    }

    [Theory]
    [InlineData("inactive")]
    [InlineData("held")]
    [InlineData("foreign-session")]
    [InlineData("foreign-generation")]
    [InlineData("unsigned")]
    [InlineData("wrong-service")]
    [InlineData("expired")]
    [InlineData("foreign-account")]
    [InlineData("stale-catalogue")]
    [InlineData("missing-model")]
    [InlineData("unset")]
    [InlineData("ambiguous-overrides")]
    public async Task SignedInToolAdmissionRejectsUnavailableForeignOrAmbiguousProfilesWithoutSubstitution(string fault)
    {
        using var f = new Fixture();
        var source = await SignedInCatalogue(f);
        var tuple = Profile(ProviderService.Copilot);
        switch (fault)
        {
            case "inactive": f.Session = f.Session with { IsActive = false }; break;
            case "held": f.SessionProfileHeld = true; break;
            case "foreign-session":
                f.ProfileRead = () => new(f.Session with { SessionId = new(Guid.NewGuid()) }, 0, f.SessionOverrides, false);
                break;
            case "foreign-generation":
                f.ProfileRead = () => new(f.Session with { Generation = new(2) }, 0, f.SessionOverrides, false);
                break;
            case "unsigned": source.Value = null; break;
            case "wrong-service":
                source.Value = (await f.ProfileCatalogue.ObserveAsync(Token)).For(ProviderService.Claude);
                break;
            case "expired": f.Time.Now = source.Value!.ValidUntil; break;
            case "foreign-account": tuple = tuple with { Account = new("another-account") }; break;
            case "stale-catalogue": tuple = tuple with { CatalogueRevision = new(2) }; break;
            case "missing-model": tuple = tuple with { Model = new("missing-model") }; break;
            case "unset": f.ProfilePreferences.Value = new(ProviderService.Unset, []); break;
            default:
                f.SessionOverrides = new(ProviderService.Copilot, reasoning: tuple.Reasoning,
                    binding: tuple with { Model = new("different-model") });
                break;
        }
        if (fault is "foreign-account" or "stale-catalogue" or "missing-model")
        { f.ProfilePreferences.Value = new(ProviderService.Copilot, [tuple]); }
        var admission = new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, source, f.Time);

        (await admission.ResolveAsync(f.Session, Token)).Should().BeNull();

        f.ProfilePreferences.Writes.Should().Be(0);
        f.ProfileCatalogue.Refreshes.Should().BeEmpty();
        f.Audits.Should().BeEmpty();
    }

    [Theory]
    [InlineData("held")]
    [InlineData("session")]
    [InlineData("generation")]
    [InlineData("revision")]
    [InlineData("overrides")]
    [InlineData("preferences")]
    [InlineData("catalogue")]
    [InlineData("expired")]
    public async Task SignedInToolAdmissionRevalidatesEveryReadBoundaryBeforeReturningTheTuple(string change)
    {
        using var f = new Fixture();
        var source = await SignedInCatalogue(f);
        var reads = 0;
        f.ProfileRead = () =>
        {
            var current = new SessionProviderProfile(f.Session, 0, f.SessionOverrides, false);
            if (++reads == 1) { return current; }
            if (change is "preferences") { f.ProfilePreferences.Value = new(ProviderService.Unset, []); }
            if (change is "catalogue") { source.Value = null; }
            if (change is "expired") { f.Time.Now = source.Value!.ValidUntil; }
            return current with
            {
                Held = change is "held",
                Session = current.Session with
                {
                    SessionId = change is "session" ? new(Guid.NewGuid()) : current.Session.SessionId,
                    Generation = change is "generation" ? new(2) : current.Session.Generation,
                },
                Revision = change is "revision" ? 1 : 0,
                Desired = change is "overrides" ? new(ProviderService.Local) : current.Desired,
            };
        };
        var admission = new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, source, f.Time);

        (await admission.ResolveAsync(f.Session, Token)).Should().BeNull();

        reads.Should().Be(2);
        f.ProfilePreferences.Writes.Should().Be(0);
        f.ProfileCatalogue.Calls.Should().Be(1);
        f.Audits.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task SignedInToolAdmissionPreservesCancellationInsteadOfReturningAuthority(int cancelAtRead)
    {
        using var f = new Fixture();
        var source = await SignedInCatalogue(f);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var reads = 0;
        f.AfterProfileRead = () => { if (++reads == cancelAtRead) { cancellation.Cancel(); } };
        if (cancelAtRead == 0) { await cancellation.CancelAsync(); }
        var admission = new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, source, f.Time);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => admission.ResolveAsync(f.Session, cancellation.Token));

        reads.Should().Be(cancelAtRead);
        f.ProfilePreferences.Writes.Should().Be(0);
        f.Audits.Should().BeEmpty();
    }

    [Theory]
    [InlineData("store")]
    [InlineData("preferences")]
    public async Task SignedInToolAdmissionSurfacesCorruptStateWithoutAnAdmittedFallback(string fault)
    {
        using var f = new Fixture();
        var source = await SignedInCatalogue(f);
        var failure = new InvalidDataException("Synthetic corrupt saved state.");
        if (fault is "store") { f.ProfileRead = () => throw failure; }
        else { f.ProfilePreferences.LoadFailure = failure; }
        var admission = new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, source, f.Time);

        (await Assert.ThrowsAsync<InvalidDataException>(() => admission.ResolveAsync(f.Session, Token))).Should().BeSameAs(failure);

        f.ProfilePreferences.Writes.Should().Be(0);
        f.Audits.Should().BeEmpty();
    }

    private static async Task<SignedInCatalogueSource> SignedInCatalogue(Fixture f)
    {
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Copilot, [Profile(ProviderService.Copilot)]);
        return new() { Value = (await f.ProfileCatalogue.ObserveAsync(Token)).For(ProviderService.Copilot) };
    }

    private sealed class SignedInCatalogueSource : ICopilotSignedInCatalogueSource
    {
        internal ProviderCapabilityCatalogue? Value { get; set; }
        internal int Reads { get; private set; }
        internal Action? AfterRead { get; set; }
        public ProviderCapabilityCatalogue? ReadCurrent() { Reads++; AfterRead?.Invoke(); return Value; }
    }
}
