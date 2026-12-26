using System.Diagnostics;
using System.Globalization;

using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Maintenance;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Maintenance;

public sealed partial class MaintenanceViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan Freshness = TimeSpan.FromHours(6);
    private readonly IReleaseMetadataClient client;
    private readonly IApplicationInfo info;
    private readonly ReleaseArchitecture architecture;
    private readonly ICanonicalReleasePageOpener opener;
    private readonly TimeProvider time;
    private readonly ISecurityAuditLog audit;
    private readonly ILogger<MaintenanceViewModel> logger;
    private readonly IUiDispatcher dispatcher;
    private readonly Lock cachedGate = new();
    private readonly Func<int> jitterMinutes;
    private readonly ITimer timer;
    private readonly IMaintenancePreferences? preferences;
    private readonly AuditedPreferenceWriter preferenceWriter;
    private Func<bool> admitted = static () => false;
    private CancellationTokenSource? operation;
    private ReleaseCheck? result;
    private ReleaseCheck? lastVerified;
    private ReleaseCheck? reviewed;
    private ReleaseChannel channel;
    private DateTimeOffset? nextCheck;
    private DateTimeOffset? snoozedUntil;
    private ReleaseVersion? snoozedVersion;
    private ActivityContext scheduledCause;
    private int failures;
    private long revision;
    private bool networkEnabled;
    private bool busy;
    private bool disposed;
    private bool cachedMutationPending;
    private bool gateBound;
    private bool configuredChecksInitialized;
    private bool configuredChecksPending;
    private bool preferencesSaving;
    private bool preferencesBlocked;
    private bool automaticChecksSuspended;
    private int checkIntervalHours = MaintenanceSettings.DefaultIntervalHours;
    private MaintenanceSettings? savedSettings;
    private string? preferenceError;
    private string message = "Kora hasn't checked for updates yet.";
    private IMaintenanceCommands? cachedCommands;
    private Func<bool> nativeCachedAdmission = static () => true;

    internal sealed record CachedTarget(MaintenanceViewModel Owner, long Revision,
        ReleaseChannel Channel, ReleaseCheck? Result, ReleaseCheck? Reviewed, bool Stale);

    internal CachedTarget CaptureCachedTarget()
    {
        lock (cachedGate) { return new(this, revision, channel, result, reviewed, IsStale); }
    }

    internal DateTimeOffset VoiceReviewDeadline => time.GetUtcNow().AddSeconds(60);

    internal bool IsVoiceReviewUnexpired(DateTimeOffset deadline) => time.GetUtcNow() < deadline;

    internal bool IsVoiceTargetCurrent(CachedTarget target, DateTimeOffset deadline) =>
        IsVoiceReviewUnexpired(deadline) && IsCachedTargetCurrent(target, MaintenanceCommand.Status);

    internal string ReadVoiceAction(MaintenanceCommandParser.Request request, CachedTarget target)
    {
        lock (cachedGate)
        {
            if (!IsCachedTargetCurrent(target, MaintenanceCommand.Status))
            { throw new InvalidOperationException("Maintenance target changed before readback."); }
            if (request.Command == MaintenanceCommand.Open && CanOpen)
            {
                var version = result!.Release!.Version;
                return "Open release version " + version.ToString() + " at " + CanonicalRelease.Page(version).AbsoluteUri
                    + " in your external browser, outside this app. No installer is downloaded or run. "
                    + "Say maintenance confirm separately to open, or maintenance cancel.";
            }
            var networkDisclosure = "This contacts the network destination " + new Uri(CanonicalRelease.ApiRoot).Host
                + ". Only the bounded public release manifest may redirect to release-assets.githubusercontent.com.";
            var change = request.Command switch
            {
                MaintenanceCommand.CheckNow when networkEnabled && !preferencesBlocked && !preferencesSaving =>
                    "Check canonical public release metadata for " + channel + " now, subject to existing cadence and backoff. "
                    + networkDisclosure,
                MaintenanceCommand.NetworkOn => "Enable public GitHub release metadata checks for this run, at startup and periodically. "
                    + "An initial check may start immediately. " + networkDisclosure,
                MaintenanceCommand.NetworkOff => "Disable public GitHub release metadata checks for this run.",
                MaintenanceCommand.Production => "Select the Production release channel: stable releases only, for this run.",
                MaintenanceCommand.Preview => "Select the Preview release channel: published beta and stable releases, for this run.",
                MaintenanceCommand.Interval when request.IntervalHours is >= MaintenanceSettings.MinimumIntervalHours
                    and <= MaintenanceSettings.MaximumIntervalHours =>
                    "Set the public metadata check interval to " + request.IntervalHours.Value.ToString(CultureInfo.InvariantCulture)
                    + " whole hours for this run. Existing cadence and backoff are not shortened.",
                _ => throw new InvalidOperationException("This exact maintenance action is unavailable. Review fresh metadata or settings first."),
            };
            return "Current maintenance settings: public metadata checks " + (networkEnabled ? "on" : "off")
                + ", channel " + channel + ", interval " + checkIntervalHours.ToString(CultureInfo.InvariantCulture)
                + " hours. " + change + " No saved preference, download or installer approval is changed. "
                + "Say maintenance confirm separately to apply, or maintenance cancel.";
        }
    }

    internal async Task<string> ApplyVoiceActionAsync(MaintenanceCommandParser.Request request, CachedTarget target,
        Func<bool> eligible, Func<Task> revalidate, CancellationToken token)
    {
        string? output = null;
        await dispatcher.InvokeAsync(async () =>
        {
            await revalidate();
            output = await ApplyVoiceActionCoreAsync(request, target, eligible, token);
        });
        return output ?? throw new InvalidOperationException("Maintenance voice dispatch produced no outcome.");
    }

    private async Task<string> ApplyVoiceActionCoreAsync(MaintenanceCommandParser.Request request, CachedTarget target,
        Func<bool> eligible, CancellationToken token)
    {
        bool Current() => eligible() && IsCachedTargetCurrent(target, MaintenanceCommand.Status);
        token.ThrowIfCancellationRequested();
        if (OriginalOrigin != RequestOrigin.ActivatedVoice || !Current())
        { throw new InvalidOperationException("Exact maintenance voice review is no longer current."); }
        if (request.Command == MaintenanceCommand.Open)
        {
            if (!await OpenCoreAsync(eligible, originalCommand: true, token))
            { throw new InvalidOperationException("Release page navigation is unconfirmed. No browser rollback is claimed."); }
        }
        else if (request.Command == MaintenanceCommand.CheckNow)
        {
            var host = HostActivity.RequireCurrent().Request;
            var record = new SecurityAuditEvent(host.RequestId.Value, SecurityAuditCategory.ConfigurationWrite,
                "maintenance.check", SecurityAuditOutcome.Requested, SecurityAuditInitiator.VoiceCommand, "maintenance.canonical-release");
            using var activity = HostActivity.BeginAudit(host, record);
            audit.Write(record);
            try
            {
                selectedVersion = null;
                await RunCheckAsync(automatic: false, originalCommand: true, eligible, token);
                token.ThrowIfCancellationRequested();
                if (!eligible() || !HasVerifiedMcpObservation)
                { throw new InvalidOperationException("Maintenance check was not verified. " + Status); }
                audit.Write(record.WithOutcome(SecurityAuditOutcome.Succeeded));
                activity.Complete(HostOperationOutcome.Completed);
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException or OperationCanceledException or HttpRequestException)
            {
                audit.Write(record.WithOutcome(SecurityAuditOutcome.Unknown, "check-outcome-unconfirmed"));
                activity.Complete(HostOperationOutcome.Unknown);
                throw;
            }
        }
        else
        {
            lock (cachedGate)
            {
                token.ThrowIfCancellationRequested();
                if (!Current()) { throw new InvalidOperationException("Maintenance review changed before settings commit."); }
                switch (request.Command)
                {
                    case MaintenanceCommand.NetworkOn: SetNetworkEnabled(true, reviewedVoice: true); break;
                    case MaintenanceCommand.NetworkOff: SetNetworkEnabled(false, reviewedVoice: true); break;
                    case MaintenanceCommand.Production: SetChannel(ReleaseChannel.Production, reviewedVoice: true); break;
                    case MaintenanceCommand.Preview: SetChannel(ReleaseChannel.Preview, reviewedVoice: true); break;
                    case MaintenanceCommand.Interval: SetInterval(request.IntervalHours!.Value, reviewedVoice: true); break;
                    default: throw new InvalidOperationException("Unknown reviewed maintenance action.");
                }
            }
        }
        return Status;
    }

    internal LocalEvent? ReadLocalEvent(HostId<SessionIdentity> session)
    {
        lock (cachedGate) { return ReadLocalEventCore(session); }
    }

    internal T WithLocalEvent<T>(HostId<SessionIdentity> session, Func<LocalEvent?, T> observation)
    {
        lock (cachedGate) { return observation(ReadLocalEventCore(session)); }
    }

    private LocalEvent? ReadLocalEventCore(HostId<SessionIdentity> session)
    {
        var now = time.GetUtcNow();
        if (!CanReview || result!.Status != ReleaseAvailability.Available) { return null; }
        var verified = result.VerifiedAt!.Value;
        var release = result.Release!;
        if (verified > now || now >= verified.Add(Freshness)
            || release.Version == snoozedVersion && snoozedUntil!.Value > now)
        { return null; }
        var subject = Guid.ParseExact(release.Id.ToString("x32", CultureInfo.InvariantCulture), "N");
        return new(LocalEvent.Identity(LocalEventSource.CachedMaintenance, session.Value, subject),
            1, LocalEventSource.CachedMaintenance, LocalEventType.MaintenanceAvailable,
            session, null, subject, checked(revision + 1), verified.UtcTicks,
            0, RequestOrigin.HostSystem, null, now, verified.Add(Freshness));
    }

    internal bool IsCachedTargetCurrent(CachedTarget target, MaintenanceCommand command)
    {
        lock (cachedGate)
        {
            return !disposed && !busy && admitted() && ReferenceEquals(target.Owner, this)
                && target.Revision == revision && target.Channel == channel && ReferenceEquals(target.Result, result)
                && target.Stale == IsStale
                && ReferenceEquals(command == MaintenanceCommand.Review ? target.Result : target.Reviewed, reviewed);
        }
    }

    public void BindCachedCommands(IMaintenanceCommands commands, Func<bool>? eligible = null)
    {
        cachedCommands = commands;
        if (eligible is not null) { nativeCachedAdmission = eligible; }
    }

    internal string ApplyCached(MaintenanceCommand command, CachedTarget target, HostRequest request,
        Func<bool> eligible, CancellationToken token)
    {
        lock (cachedGate) { return ApplyCachedCore(command, target, request, eligible, token); }
    }

    private string ApplyCachedCore(MaintenanceCommand command, CachedTarget target, HostRequest request,
        Func<bool> eligible, CancellationToken token)
    {
        bool Current() => !disposed && !busy && admitted() && eligible()
            && ReferenceEquals(target.Owner, this) && target.Revision == revision && target.Channel == channel
            && ReferenceEquals(target.Result, result) && ReferenceEquals(target.Reviewed, reviewed)
            && target.Stale == IsStale
            && ReferenceEquals(HostActivity.RequireCurrent().Request, request);
        token.ThrowIfCancellationRequested();
        if (!Current()) { throw new InvalidOperationException("Cached maintenance target or admission changed. Initiate a fresh command."); }
        if (command == MaintenanceCommand.Status)
        {
            return MaintenanceCommandParser.BoundOutput("Cached maintenance: " + channel + "; cached observation " + Availability + "; " + Status + "\n" + VerificationStatus
                + "\nReview ready: " + CanReview + "; snooze ready: " + CanSnooze + ".\n" + Disclosure);
        }
        if (command is not (MaintenanceCommand.Review or MaintenanceCommand.Snooze))
        {
            throw new InvalidOperationException("Only exact cached maintenance operations are admitted.");
        }
        var record = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ConfigurationWrite,
            command == MaintenanceCommand.Review ? "maintenance.review" : "maintenance.snooze",
            SecurityAuditOutcome.Requested, request.Origin == RequestOrigin.ActivatedVoice
                ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser, "maintenance.current-run");
        using var activity = HostActivity.BeginAudit(request, record);
        var requested = false;
        var terminal = false;
        try
        {
            audit.Write(record);
            requested = true;
            if (!CanReview || command == MaintenanceCommand.Snooze && !CanSnooze)
            {
                audit.Write(record.WithOutcome(SecurityAuditOutcome.Denied, "stale-or-not-reviewed-notice"));
                terminal = true;
                throw new InvalidOperationException("Fresh exact available metadata and its native review are required to snooze; no other prompt was changed.");
            }
            var output = MaintenanceCommandParser.BoundOutput(channel + "; " + VerificationStatus
                + "\nCanonical cached record: " + result!.Release!.Id.ToString(CultureInfo.InvariantCulture)
                + "; attempted " + LocalTimeDisplay.Format(result.AttemptedAt) + ".\n" + ReleaseDetails
                + "\n" + ReleasePage + "\n" + Disclosure);
            var proposedMessage = command == MaintenanceCommand.Review
                ? "Native review bound to this exact verified snapshot. Any refresh, expiry or admission change invalidates navigation and snooze."
                : "Reminder snoozed for this exact release for 24 hours in this run. No approval or security prompt changed.";
            var response = MaintenanceCommandParser.BoundOutput(proposedMessage + "\n" + output);
            token.ThrowIfCancellationRequested();
            if (!Current()) { throw new InvalidOperationException("Maintenance target changed before commit."); }
            var priorMessage = message;
            var priorVersion = snoozedVersion;
            var priorUntil = snoozedUntil;
            var committed = false;
            try
            {
                cachedMutationPending = true;
                if (command == MaintenanceCommand.Review) { reviewed = result; }
                else
                {
                    snoozedVersion = result.Release.Version;
                    snoozedUntil = time.GetUtcNow().AddHours(24);
                }
                message = proposedMessage;
                audit.Write(record.WithOutcome(SecurityAuditOutcome.Succeeded));
                terminal = true;
                committed = true;
            }
            finally
            {
                if (!committed)
                {
                    snoozedVersion = priorVersion;
                    snoozedUntil = priorUntil;
                    if (revision == target.Revision)
                    {
                        reviewed = target.Reviewed;
                        message = priorMessage;
                    }
                }
                cachedMutationPending = false;
            }
            activity.Complete(HostOperationOutcome.Completed);
            dispatcher.Post(() => { if (!disposed) { Notify(); } });
            return response;
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            var cancelled = exception is OperationCanceledException;
            activity.Complete(cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            if (requested && !terminal)
            {
                audit.Write(record.WithOutcome(cancelled ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed,
                    cancelled ? "cached-operation-cancelled" : "cached-operation-failed"));
            }
            throw;
        }
    }

    public MaintenanceViewModel(IReleaseMetadataClient client, IApplicationInfo info, ReleaseArchitecture architecture,
        ICanonicalReleasePageOpener opener, TimeProvider time, IUiDispatcher dispatcher, ISecurityAuditLog audit,
        ILogger<MaintenanceViewModel> logger, Func<int>? jitterMinutes = null, IMaintenancePreferences? preferences = null)
    {
        this.client = client;
        this.info = info;
        this.architecture = architecture;
        this.opener = opener;
        this.time = time;
        this.audit = audit;
        this.logger = logger;
        this.dispatcher = dispatcher;
        this.preferences = preferences;
        preferenceWriter = new(audit);
        this.jitterMinutes = jitterMinutes ?? (() => Random.Shared.Next(0, 31));
        timer = time.CreateTimer(_ => dispatcher.Post(OnTimer), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        CheckCommand = new(CheckAsync, ReportFailure);
        ReviewCommand = new(ReviewAsync, ReportFailure);
        OpenCommand = new(OpenAsync, ReportFailure);
        SnoozeCommand = new(SnoozeAsync, ReportFailure);
        SavePreferencesCommand = new(SavePreferencesAsync, ReportFailure);
        InitializeUpgradeCommands();
        LoadPreferences();
    }

    public static IReadOnlyList<ReleaseChannel> Channels { get; } = Enum.GetValues<ReleaseChannel>();
    public AsyncCommand CheckCommand { get; }
    public AsyncCommand ReviewCommand { get; }
    public AsyncCommand OpenCommand { get; }
    public AsyncCommand SnoozeCommand { get; }
    public AsyncCommand SavePreferencesCommand { get; }
    public string CurrentVersion => info.Version;
    public string Disclosure => CanonicalRelease.Limits + " " + CanonicalRelease.Runtime;
    public string Status => cachedMutationPending ? "Unknown: cached maintenance audit commit is pending; no success is confirmed." : message;
    public ReleaseAvailability Availability => result?.Status ?? ReleaseAvailability.Unknown;
    public ReleaseCheck? LastVerified => lastVerified;
    public DateTimeOffset? NextCheck => nextCheck;

    public string NextCheckText
    {
        get
        {
            if (!networkEnabled)
            {
                return "Update checks are off, so none are scheduled. To check for updates, turn on Check for updates on GitHub at startup and regularly.";
            }
            if (busy) { return "Checking for updates now."; }
            if (preferencesSaving) { return "Update checks wait until your update settings finish saving."; }
            if (disposed || !admitted())
            {
                return "Update checks are on hold during a protected call, while private content is hidden or while this copy of Kora isn't the active one. You can check once that ends.";
            }
            var earliest = nextCheck.GetValueOrDefault();
            if (earliest <= time.GetUtcNow()) { return "You can check for updates now."; }
            return automaticChecksSuspended
                ? "Automatic checks are paused because privacy or a call held one back. The earliest you can check is "
                    + LocalTimeDisplay.Format(earliest) + "."
                : "Next automatic check: " + LocalTimeDisplay.Format(earliest) + ". You can't check sooner.";
        }
    }
    public bool IsStale => lastVerified is null || time.GetUtcNow() - lastVerified.VerifiedAt!.Value >= Freshness
        || result?.VerifiedAt is null;
    public string VerificationStatus => lastVerified is { } verified
        ? "Last verified: " + LocalTimeDisplay.Format(verified.VerifiedAt!.Value) + (IsStale ? " (stale; not current verification)." : ".")
        : "No successful metadata verification.";
    public string ReleasePage => result?.Release?.Page.AbsoluteUri ?? string.Empty;
    public string ReleaseDetails => result?.Release is { } release
        ? $"Version {release.Version.ToString()}; source {release.SourceRevision}; {release.ArtifactName}.\n"
            + release.ArchitectureDisclosure + "\nExpected SHA-256: "
            + release.Assets.Single(asset => string.Equals(asset.Name, release.ArtifactName, StringComparison.Ordinal)).Sha256
        : "No currently verified release is available for review.";
    public bool CanReview => !disposed && !busy && !cachedMutationPending && admitted() && result?.Release is not null && !IsStale;
    public bool CanOpen => CanReview && ReferenceEquals(result, reviewed);
    public bool CanSnooze => CanOpen && result!.Status == ReleaseAvailability.Available;
    public string PreferencesStatus => preferenceError
        ?? (preferencesSaving ? "Saving settings; the write and its audit outcome are not yet confirmed."
            : preferences is null ? "Settings storage is unavailable. Changes apply only to this run."
            : savedSettings == CurrentSettings ? "These settings are saved for startup and periodic checks."
            : "Not saved yet. Changing a setting saves it for startup and periodic checks.");

    private MaintenanceSettings CurrentSettings => new(networkEnabled, IncludePrereleases, checkIntervalHours);

    public bool IncludePrereleases
    {
        get => channel == ReleaseChannel.Preview;
        set => Channel = value ? ReleaseChannel.Preview : ReleaseChannel.Production;
    }

    public int CheckIntervalHours
    {
        get => checkIntervalHours;
        set => SetInterval(value);
    }

    private void SetInterval(int value, bool reviewedVoice = false)
    {
        if (value == checkIntervalHours) { return; }
        MaintenanceSettings.ValidateInterval(value);
        Mutate("maintenance.interval", () =>
        {
            Invalidate();
            checkIntervalHours = value;
            configuredChecksPending = false;
            automaticChecksSuspended = false;
            message = "Check interval changed for this run. Existing cadence and backoff are not shortened; save to retain the setting.";
            Schedule();
        }, reviewedVoice);
    }

    public ReleaseChannel Channel
    {
        get => channel;
        set => SetChannel(value);
    }

    private void SetChannel(ReleaseChannel value, bool reviewedVoice = false)
    {
        if (value == channel) { return; }
        if (!Enum.IsDefined(value)) { throw new InvalidDataException("Unknown release channel."); }
        Mutate("maintenance.channel", () =>
        {
            Invalidate();
            channel = value;
            configuredChecksPending = false;
            result = null;
            lastVerified = null;
            automaticChecksSuspended = false;
            message = "Unknown: selected channel changed. Start a new explicit check.";
            Schedule();
        }, reviewedVoice);
    }

    public bool NetworkEnabled
    {
        get => networkEnabled;
        set => SetNetworkEnabled(value);
    }

    private void SetNetworkEnabled(bool value, bool reviewedVoice = false)
    {
        if (value == networkEnabled) { return; }
        Mutate("maintenance.network", () =>
        {
            Invalidate();
            networkEnabled = value;
            configuredChecksPending = false;
            automaticChecksSuspended = false;
            nextCheck ??= time.GetUtcNow();
            scheduledCause = Activity.Current?.Context ?? default;
            message = value ? "Maintenance metadata network access enabled; initial check scheduled when settings and required host access and safety checks permit. Save to retain this choice."
                : "Unknown: maintenance network disabled. Previous verification is historical only.";
            if (!value) { result = null; }
            Schedule();
        }, reviewedVoice);
    }

    public void BindGate(Func<bool> gate)
    {
        ArgumentNullException.ThrowIfNull(gate);
        lock (cachedGate)
        {
            if (disposed) { return; }
            admitted = gate;
            if (!gateBound)
            {
                gateBound = true;
                Schedule();
            }
        }
    }

    public void InitializeConfiguredChecks()
    {
        lock (cachedGate)
        {
            if (disposed || configuredChecksInitialized) { return; }
            configuredChecksInitialized = true;
            if (!configuredChecksPending) { return; }
            configuredChecksPending = false;
            if (!gateBound || !admitted() || automaticChecksSuspended)
            {
                automaticChecksSuspended = true;
                message = RearmConfiguredChecks()
                    ? "Unknown: configured startup check deferred to a future periodic interval by host/privacy/call admission. No unlock replay is scheduled."
                    : "Unknown: configured startup check deferred by host/privacy/call admission. Initiate a fresh check after recovery; no unlock replay is scheduled.";
                Notify();
                return;
            }
            scheduledCause = Activity.Current?.Context ?? default;
            Schedule();
        }
    }

    private void LoadPreferences()
    {
        if (preferences is null) { return; }
        try
        {
            savedSettings = preferences.Load();
            if (savedSettings is not { } settings) { return; }
            networkEnabled = settings.NetworkEnabled;
            configuredChecksPending = networkEnabled;
            channel = settings.IncludePrereleases ? ReleaseChannel.Preview : ReleaseChannel.Production;
            checkIntervalHours = settings.CheckIntervalHours;
            if (networkEnabled) { nextCheck = time.GetUtcNow(); }
            message = networkEnabled
                ? "Kora hasn't checked for updates yet. It checks once it has finished starting, unless privacy or a call holds the check back."
                : "Kora hasn't checked for updates yet.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            BlockPreferences(exception);
        }
    }

    public async Task SavePreferencesAsync()
    {
        if (disposed || preferencesSaving) { return; }
        var origin = OriginalOrigin;
        using var activity = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Policy);
        preferencesSaving = true;
        long savingRevision;
        MaintenanceSettings settings;
        lock (cachedGate)
        {
            Invalidate();
            savingRevision = revision;
            settings = CurrentSettings;
        }
        Notify();
        bool Eligible() => !disposed && admitted() && origin == RequestOrigin.LocalUi && revision == savingRevision;
        try
        {
            if (preferences is null) { throw new InvalidOperationException("Maintenance settings storage is unavailable."); }
            await preferenceWriter.WriteAsync(() =>
            {
                lock (cachedGate)
                {
                    if (!Eligible()) { throw new InvalidOperationException("Maintenance settings admission changed before persistence."); }
                    preferences.BeginWrite();
                    preferences.Save(settings);
                    if (!Eligible()) { throw new InvalidOperationException("Maintenance settings admission changed during persistence."); }
                }
            }, "maintenance.settings", SecurityAuditInitiator.LocalUser, origin, Eligible);
            lock (cachedGate)
            {
                if (!Eligible()) { throw new InvalidOperationException("Maintenance settings write cannot be confirmed after admission changed."); }
                preferences.ConfirmWrite();
                if (!Eligible())
                {
                    preferences.BeginWrite();
                    throw new InvalidOperationException("Maintenance settings admission changed during confirmation.");
                }
                savedSettings = settings;
                configuredChecksPending = false;
                preferencesBlocked = false;
                preferenceError = null;
                automaticChecksSuspended = false;
                message = "Update settings saved. Checks remain subject to current host/privacy/call admission and existing backoff.";
            }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            lock (cachedGate)
            {
                if (!disposed) { BlockPreferences(exception); }
            }
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            preferencesSaving = false;
            Schedule();
            if (!disposed) { Notify(); }
        }
    }

    private void BlockPreferences(Exception exception)
    {
        preferencesBlocked = true;
        configuredChecksPending = false;
        preferenceError = "Update settings could not be loaded or their saved outcome confirmed. "
            + "Automatic and manual checks remain off. Review the settings and save again to recover.";
        Invalidate();
        networkEnabled = false;
        ReportFailure(exception);
    }

    public void PrivacyClosed()
    {
        lock (cachedGate) { PrivacyClosedCore(); }
    }

    private void PrivacyClosedCore()
    {
        if (disposed) { return; }
        Invalidate();
        result = null;
        if (configuredChecksInitialized) { configuredChecksPending = false; }
        automaticChecksSuspended = true;
        message = RearmConfiguredChecks()
            ? "Unknown: host/privacy/call admission closed. A future periodic check remains scheduled; no release page opened or unlock check replayed."
            : "Unknown: host/privacy/call admission closed. No release page opened or check replayed.";
        Notify();
    }

    public Task CheckAsync()
    {
        selectedVersion = null;
        return RunCheckAsync(automatic: false);
    }

    private Task RunCheckAsync(bool automatic, bool originalCommand = false, CancellationToken cancellationToken = default) =>
        RunCheckAsync(automatic, originalCommand, static () => true, cancellationToken);

    private async Task RunCheckAsync(bool automatic, bool originalCommand, Func<bool> eligible, CancellationToken cancellationToken)
    {
        if (disposed || busy) { return; }
        var origin = automatic ? RequestOrigin.HostSystem : OriginalOrigin;
        using var activity = originalCommand
            ? HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Runtime)
            : HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Runtime,
                automatic && scheduledCause != default ? [new ActivityLink(scheduledCause)] : null);
        var originalInput = origin == RequestOrigin.LocalUi || originalCommand && origin == RequestOrigin.ActivatedVoice;
        if (!admitted() || !eligible() || !networkEnabled || preferencesBlocked || preferencesSaving || (!automatic && !originalInput))
        {
            message = "Unknown: enable maintenance network access through native UI with current host/privacy/call admission.";
            activity.Complete(HostOperationOutcome.Failed);
            Notify();
            return;
        }
        var now = time.GetUtcNow();
        var next = nextCheck!.Value;
        if (next > now)
        {
            message = "Check deferred until " + LocalTimeDisplay.Format(next)
                + "; bounded cadence/backoff cannot be bypassed.";
            activity.Complete(HostOperationOutcome.Failed);
            Notify();
            return;
        }
        InvalidateUpgradeApproval();
        nextCheck = now + TimeSpan.FromMinutes(5);
        configuredChecksPending = false;
        automaticChecksSuspended = false;
        busy = true;
        operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = operation.Token;
        var admittedRevision = revision;
        Notify();
        try
        {
            if (admittedRevision != revision || !admitted() || !eligible())
            { throw new InvalidOperationException("Maintenance admission changed before network access."); }
            token.ThrowIfCancellationRequested();
            var checkedRelease = await CheckSelectedReleaseAsync(automatic, token);
            lock (cachedGate)
            {
                if (disposed || admittedRevision != revision || !admitted() || !eligible() || token.IsCancellationRequested)
                {
                    activity.Complete(HostOperationOutcome.Cancelled);
                    return;
                }
                result = checkedRelease.Release is { } metadata
                    ? checkedRelease with { Release = metadata with { Assets = Array.AsReadOnly(metadata.Assets.ToArray()) } }
                    : checkedRelease;
                reviewed = null;
                if (result.VerifiedAt is not null)
                {
                    lastVerified = result;
                    failures = 0;
                    var jitter = jitterMinutes();
                    if (jitter is < 0 or > 30) { throw new InvalidDataException("Maintenance jitter exceeds its 0-30 minute bound."); }
                    nextCheck = time.GetUtcNow() + TimeSpan.FromHours(checkIntervalHours) + TimeSpan.FromMinutes(jitter);
                }
                else
                {
                    failures = Math.Min(failures + 1, 8);
                    nextCheck = time.GetUtcNow() + TimeSpan.FromMinutes(Math.Min(360, 5 * (1 << (failures - 1))));
                    PreserveRetryDeadline(result);
                }
                message = result.Status + ": " + result.Reason;
                if (result.Release?.Version == snoozedVersion && snoozedUntil > time.GetUtcNow())
                {
                    message += " Reminder snoozed for this version in this run.";
                }
                activity.Complete(result.VerifiedAt is not null ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                Schedule();
            }
        }
        catch (OperationCanceledException)
        {
            if (!disposed) { message = "Unknown: check cancelled; no late metadata presented."; }
            activity.Complete(HostOperationOutcome.Cancelled);
        }
        finally
        {
            operation.Dispose();
            operation = null;
            busy = false;
            Schedule();
            if (!disposed) { Notify(); }
        }
    }

    public async Task OpenAsync() => await OpenCoreAsync(static () => true);

    private async Task<bool> OpenCoreAsync(Func<bool> eligible, bool originalCommand = false, CancellationToken cancellationToken = default)
    {
        var origin = OriginalOrigin;
        using var activity = originalCommand
            ? HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Presentation)
            : HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Presentation);
        var record = new SecurityAuditEvent(originalCommand ? activity.Request.RequestId.Value : Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
            "maintenance.open-release", SecurityAuditOutcome.Requested, origin == RequestOrigin.ActivatedVoice
                ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser, "maintenance.canonical-release");
        using var auditActivity = HostActivity.BeginAudit(activity.Request, record);
        audit.Write(record);
        if (!CanOpen || !eligible() || !(origin == RequestOrigin.LocalUi || originalCommand && origin == RequestOrigin.ActivatedVoice))
        {
            audit.Write(record.WithOutcome(SecurityAuditOutcome.Denied, "stale-or-not-admitted"));
            message = "Release navigation denied: start a fresh native check/review with current ownership/privacy/call admission.";
            auditActivity.Complete(HostOperationOutcome.Failed);
            activity.Complete(HostOperationOutcome.Failed);
            Notify();
            return false;
        }
        var version = result!.Release!.Version;
        busy = true;
        operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = operation.Token;
        var admittedRevision = revision;
        Notify();
        var confirmed = false;
        try
        {
            if (admittedRevision != revision || !admitted() || !eligible())
            { throw new InvalidOperationException("Release page admission changed before opening the browser."); }
            token.ThrowIfCancellationRequested();
            await opener.OpenAsync(version, token);
            if (disposed || admittedRevision != revision || !admitted() || !eligible() || token.IsCancellationRequested)
            {
                audit.Write(record.WithOutcome(SecurityAuditOutcome.Unknown, "navigation-outcome-unknown"));
                if (!disposed)
                {
                    result = null;
                    message = "Unknown: browser navigation admission changed; no late outcome or rollback is claimed.";
                }
                auditActivity.Complete(HostOperationOutcome.Unknown);
                activity.Complete(HostOperationOutcome.Unknown);
                return false;
            }
            audit.Write(record.WithOutcome(SecurityAuditOutcome.Succeeded));
            confirmed = true;
            message = "Canonical release page requested in the browser. I did not download or install a replacement artifact.";
            auditActivity.Complete(HostOperationOutcome.Completed);
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            audit.Write(record.WithOutcome(SecurityAuditOutcome.Unknown, "navigation-outcome-unknown"));
            if (!disposed)
            {
                result = null;
                message = "Unknown: browser navigation was interrupted; no rollback or cancellation of browser effects is claimed.";
            }
            auditActivity.Complete(HostOperationOutcome.Unknown);
            activity.Complete(HostOperationOutcome.Unknown);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            audit.Write(record.WithOutcome(SecurityAuditOutcome.Failed, "browser-request-failed"));
            ReportFailure(exception);
            auditActivity.Complete(HostOperationOutcome.Failed);
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            operation.Dispose();
            operation = null;
            busy = false;
            if (!disposed) { Notify(); }
        }
        return confirmed;
    }

    public Task ReviewAsync() => ExecuteCachedNativeAsync(MaintenanceCommand.Review);
    public Task SnoozeAsync() => ExecuteCachedNativeAsync(MaintenanceCommand.Snooze);

    private async Task ExecuteCachedNativeAsync(MaintenanceCommand command)
    {
        try
        {
            if (cachedCommands is null) { throw new InvalidOperationException("Durable cached maintenance admission is unavailable."); }
            await cachedCommands.ExecuteAsync(command, OriginalOrigin,
                () => admitted() && nativeCachedAdmission(), CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            ReportFailure(exception);
        }
    }

    private static RequestOrigin OriginalOrigin => HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;

    private void Mutate(string action, Action change, bool reviewedVoice = false)
    {
        lock (cachedGate) { MutateCore(action, change, reviewedVoice); }
    }

    private void MutateCore(string action, Action change, bool reviewedVoice)
    {
        var origin = OriginalOrigin;
        using var activity = reviewedVoice
            ? HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Policy)
            : HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Policy);
        var record = new SecurityAuditEvent(reviewedVoice ? activity.Request.RequestId.Value : Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
            action, SecurityAuditOutcome.Requested, origin == RequestOrigin.ActivatedVoice
                ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser, "maintenance.current-run");
        using var auditActivity = HostActivity.BeginAudit(activity.Request, record);
        audit.Write(record);
        if (disposed || !admitted() || !(origin == RequestOrigin.LocalUi || reviewedVoice && origin == RequestOrigin.ActivatedVoice))
        {
            audit.Write(record.WithOutcome(SecurityAuditOutcome.Denied, "host-or-origin-denied"));
            message = "Maintenance change denied: only newly initiated native UI with current host/privacy/call admission is permitted.";
            auditActivity.Complete(HostOperationOutcome.Failed);
            activity.Complete(HostOperationOutcome.Failed);
            Notify();
            return;
        }
        try
        {
            change();
            audit.Write(record.WithOutcome(SecurityAuditOutcome.Succeeded));
            auditActivity.Complete(HostOperationOutcome.Completed);
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException)
        {
            audit.Write(record.WithOutcome(SecurityAuditOutcome.Failed, "invalid-maintenance-state"));
            ReportFailure(exception);
            auditActivity.Complete(HostOperationOutcome.Failed);
            activity.Complete(HostOperationOutcome.Failed);
            if (reviewedVoice) { throw; }
        }
        Notify();
    }

    private void PreserveRetryDeadline(ReleaseCheck check)
    {
        if (!disposed && check.RetryAt is { } retry && retry > nextCheck!.Value) { nextCheck = retry; }
    }

    private void Schedule()
    {
        if (disposed || !gateBound || configuredChecksPending || !networkEnabled || preferencesBlocked || preferencesSaving
            || automaticChecksSuspended) { return; }
        if (!admitted())
        {
            RearmConfiguredChecks();
            return;
        }
        var now = time.GetUtcNow();
        var due = nextCheck!.Value;
        if (lastVerified is { } verified)
        {
            var staleAt = verified.VerifiedAt!.Value + Freshness;
            if (staleAt > now && staleAt < due) { due = staleAt; }
        }
        var delay = due - now;
        timer.Change(delay > TimeSpan.Zero ? delay : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    private bool RearmConfiguredChecks()
    {
        if (disposed || !gateBound || !configuredChecksInitialized || !networkEnabled
            || savedSettings is not { NetworkEnabled: true } || preferencesBlocked || preferencesSaving)
        {
            return false;
        }
        var now = time.GetUtcNow();
        var due = now + TimeSpan.FromHours(checkIntervalHours);
        var later = nextCheck!.Value;
        if (later > due) { due = later; }
        nextCheck = due;
        automaticChecksSuspended = false;
        timer.Change(due - now, Timeout.InfiniteTimeSpan);
        return true;
    }

    private void OnTimer()
    {
        if (disposed || !gateBound || configuredChecksPending || !networkEnabled || preferencesBlocked || preferencesSaving || automaticChecksSuspended) { return; }
        if (!admitted())
        {
            Invalidate();
            result = null;
            automaticChecksSuspended = true;
            message = RearmConfiguredChecks()
                ? "Unknown: scheduled metadata check deferred to a future periodic interval by host/privacy/call admission. No unlock replay is scheduled."
                : "Unknown: scheduled metadata check deferred by host/privacy/call admission. Use an explicit check after recovery.";
            Notify();
            return;
        }
        if (busy)
        {
            RearmConfiguredChecks();
            return;
        }
        if (nextCheck!.Value > time.GetUtcNow())
        {
            Notify();
            Schedule();
            return;
        }
        selectedVersion = null;
        var command = new AsyncCommand(() => RunCheckAsync(automatic: true), ReportFailure);
        command.Execute(null);
    }

    private void Invalidate()
    {
        InvalidateUpgradeApproval();
        revision++;
        operation?.Cancel();
        timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        lock (cachedGate) { DisposeCore(); }
    }

    private void DisposeCore()
    {
        if (disposed) { return; }
        Invalidate();
        disposed = true;
        timer.Dispose();
        admitted = static () => false;
        result = null;
        reviewed = null;
    }

    private void ReportFailure(Exception exception)
    {
        if (disposed) { return; }
        result = null;
        message = "The maintenance operation failed and its outcome is unknown. Inspect the current check, browser or setup state before starting a new review; no success is claimed.";
        Failure(logger, exception.GetType().Name);
        Notify();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Channel));
        OnPropertyChanged(nameof(NetworkEnabled));
        OnPropertyChanged(nameof(IncludePrereleases));
        OnPropertyChanged(nameof(CheckIntervalHours));
        OnPropertyChanged(nameof(PreferencesStatus));
        OnPropertyChanged(nameof(Availability));
        OnPropertyChanged(nameof(NextCheck));
        OnPropertyChanged(nameof(NextCheckText));
        OnPropertyChanged(nameof(LastVerified));
        OnPropertyChanged(nameof(IsStale));
        OnPropertyChanged(nameof(VerificationStatus));
        OnPropertyChanged(nameof(ReleasePage));
        OnPropertyChanged(nameof(ReleaseDetails));
        OnPropertyChanged(nameof(CanOpen));
        OnPropertyChanged(nameof(CanSnooze));
        OnPropertyChanged(nameof(CanReview));
        NotifyUpgradeProperties();
    }
}