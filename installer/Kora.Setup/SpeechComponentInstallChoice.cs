using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;

namespace Kora.Setup;

public sealed class SpeechComponentInstallChoice
{
    private readonly SpeechComponentSetupService setup;
    private readonly SpeechComponentSetupPlan plan;
    private readonly Func<HostActivity> continuation;
    private readonly Func<bool> admitted;
    private bool selected;
    private bool approved;
    private int started;

    private SpeechComponentInstallChoice(SpeechComponentSetupService setup, SpeechComponentSetupPlan plan,
        Func<HostActivity> continuation, Func<bool> admitted)
    {
        this.setup = setup;
        this.plan = plan;
        this.continuation = continuation;
        this.admitted = admitted;
    }

    public bool Selected
    {
        get => selected;
        set
        {
            if (approved && value != selected)
            {
                throw new InvalidOperationException("The approved installer speech selection cannot change.");
            }
            selected = value;
        }
    }

    public SpeechComponentIdentity Identity => plan.Component.Identity;
    public string Name => plan.Component.Name;
    public string Disclosure => plan.Disclosure;
    public SpeechComponentReadiness Readiness => plan.Readiness;
    public SpeechComponentDefinition Component => plan.Component;
    public bool CanPrepare => Readiness is
        { CanOffer: true, Runtime: { NativeIdentity: not null, ConsumersKnown: true } }
        && Readiness.Storage is { Ownership: SpeechComponentOwnership.Missing, Installed: false }
            or { Ownership: SpeechComponentOwnership.Managed, Installed: true, Verified: true };

    public void Approve()
    {
        if (approved || !Selected || !CanPrepare || !admitted())
        {
            throw new InvalidOperationException("Speech preparation requires the current selected installer offer.");
        }
        approved = true;
    }

    public static async Task<IReadOnlyList<SpeechComponentInstallChoice>> InspectAsync(
        SpeechComponentSetupService setup, Func<bool> admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var choices = new List<SpeechComponentInstallChoice>();
        foreach (var component in setup.Offers)
        {
            var reviewed = await setup.ReviewAsync(component.Identity, SpeechComponentOperation.Prepare, admitted,
                cancellationToken);
            choices.Add(new(setup, reviewed,
                HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Storage), admitted));
        }
        return choices.AsReadOnly();
    }

    public async Task PrepareAsync(IProgress<string> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (!approved || Interlocked.Exchange(ref started, 1) != 0)
        {
            throw new InvalidOperationException("Speech preparation requires one unused Install or Repair approval.");
        }
        using var activity = continuation();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Install approves the displayed snapshot for this setup run, not a plan that ages during native apply.
            var current = await setup.ReviewAsync(Identity, SpeechComponentOperation.Prepare, admitted, cancellationToken);
            if (!ReferenceEquals(current.Component, plan.Component)
                || current.ExpectedStorage != plan.ExpectedStorage
                || current.Readiness.Runtime != plan.Readiness.Runtime)
            {
                throw new InvalidOperationException(
                    "The reviewed speech data or runtime changed during installation. Kora remains installed. "
                    + "Check the current speech data in Kora Settings before preparing it.");
            }
            var result = await setup.ApplyAsync(current, consent: true, progress, cancellationToken);
            if (result.Storage?.Verified != true || result.Runtime.Functional != SpeechComponentFunctionalEvidence.Verified)
            {
                throw new InvalidDataException("Optional speech data did not pass exact verification. Kora remains installed.");
            }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or HttpRequestException or TimeoutException)
        {
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }
}
