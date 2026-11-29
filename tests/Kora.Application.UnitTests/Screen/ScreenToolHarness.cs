using AwesomeAssertions;
using System.Collections.Immutable;
using System.Diagnostics;

using Kora.Application.Interaction;
using Kora.Application.Screen;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Screen;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.Screen;

/// <summary>
/// Real screen permission policy, host authorization service, workflow and Kora.Tools actions over deterministic
/// interaction, native, retention, audit and clock seams.
/// </summary>
internal sealed class ScreenToolHarness : ISecurityAuditLog, ILogger<ScreenToolWorkflow>, IDisposable
{
    internal static readonly ImmutableArray<byte> Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01];

    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    internal ScreenToolHarness(RequestOrigin origin = RequestOrigin.LocalUi, bool bindPresenter = true, HostRequest? request = null)
    {
        ActivitySource.AddActivityListener(listener);
        Request = request ?? HostRequest.Create(origin);
        Store.Authority = new(Request.SessionId, new(3), true);
        Policy = new(Store, Store, Time);
        Lifetime = new(Request, Time);
        if (bindPresenter) { Policy.BindPresenter(PresentAsync); }
        Workflow = new(Policy, new(Capture), new(Capture), new(Inventory), new(Inventory), new(Inventory),
            Screenshots, this, Time, this);
    }

    internal HostRequest Request { get; }
    internal InteractionStore Store { get; } = new();
    internal ManualClock Time { get; } = new();
    internal CaptureSource Capture { get; } = new();
    internal InventorySource Inventory { get; } = new();
    internal ScreenshotStore Screenshots { get; } = new();
    internal ScreenToolPermissionPolicy Policy { get; }
    internal ModelTurnLifetime Lifetime { get; }
    internal ScreenToolWorkflow Workflow { get; }
    internal List<SecurityAuditEvent> Audits { get; } = [];
    internal List<string> Messages { get; } = [];
    internal List<(HostOperationProposal Proposal, HostRevision Generation)> Proposals { get; } = [];
    internal SessionPermissionLevel? Level { get; set; }
    internal string? GrantChoice { get; set; } = "once";
    internal RequestOrigin ApprovalChannel { get; set; } = RequestOrigin.LocalUi;
    internal int Questions { get; private set; }
    internal Action? BeforeResult { get; set; }
    internal Func<HostInteractionDecision, HostInteractionDecision>? ChangeResult { get; set; }

    internal HostActivity Root() => HostActivity.BeginRoot(Request, HostActivityLayer.Application, HostOperation.Request);

    internal ModelTurnProvenance Provenance(ModelProviderSelection? selection = null, HostRequest? request = null) =>
        new(new(Guid.NewGuid()), request ?? Request, selection ?? ModelProviderSelection.OllamaCandidate);

    internal void RevokeGrants() => Store.Interaction = Store.Interaction! with
    {
        Grants = [.. Store.Interaction.Grants.Select(grant => grant with { Status = OperationGrantStatus.Revoked })],
    };

    internal void UseMonitors() => Capture.Monitors =
    [
        new(2, @"\\.\DISPLAY2", new(1920, 0, 1920, 1080), false, 100, 0),
        new(1, @"\\.\DISPLAY1", new(0, 0, 1920, 1080), true, 150, 0),
    ];

    internal void UseInventory()
    {
        Inventory.Applications = [new("Editor", "editor", 10, "Notes", 1, true)];
        Inventory.Processes = [new("editor", 10, "Editor", "Notes", 120, null)];
        Inventory.Services = [new("Spooler", "Print Spooler", "Running", "Automatic"), new("W32Time", "Windows Time", "Stopped", "Manual")];
    }

    private async Task<HostInteractionDecision> PresentAsync(HostOperationProposal proposal, HostRevision generation,
        Func<bool> current, CancellationToken token)
    {
        Proposals.Add((proposal, generation));
        var session = Store.Authority!;
        Store.Interaction = new HostInteractionSnapshot(new(Request, new(1), HostTaskState.IntentRecorded), session,
            new(true, true, false, false), proposal, [], Store.Interaction?.Grants ?? [])
        {
            Permission = Level is { } level ? SessionPermissionPolicy.Default(session) with { Level = level } : null,
        };
        var authorization = new HostAuthorizationService(Store, Time);
        ScreenToolPermissionPolicy.TryDescribe(proposal.Binding, out var toolId, out _).Should().BeTrue();
        var spec = new QuestionSpec("Allow this screen tool?", QuestionKind.SingleChoice,
            [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
            purpose: "authorization", sourceId: ScreenToolPermissionPolicy.QuestionSourceId(toolId));
        var decision = await authorization.RequestGrantAsync(proposal.Request, spec, token);
        if (decision is { Outcome: HostInteractionOutcome.Presented, Question: { } question })
        {
            Questions++;
            if (GrantChoice is null) { return new(HostInteractionOutcome.Denied, "user-denied"); }
            var approved = await authorization.ApproveAsync(question.Key, new([GrantChoice]), ApprovalChannel, token);
            decision = await authorization.ConsumeAsync(proposal.Request, approved.Grant!.Id, approved.Grant.Revision, token);
        }
        BeforeResult?.Invoke();
        return ChangeResult is { } change ? change(decision) : decision;
    }

    public void Write(SecurityAuditEvent auditEvent) => Audits.Add(auditEvent);

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));

    public void Dispose() => listener.Dispose();

    internal sealed class InteractionStore : AudioControlTestStore, IHostInteractionStore
    {
        internal HostInteractionSnapshot? Interaction { get; set; }
        internal Action? AfterTransaction { get; set; }
        internal Action? BeforeMetadata { get; set; }
        internal int MetadataReads { get; private set; }

        public ValueTask<HostInteractionDecision> TransactAsync(HostRequest request,
            Func<HostInteractionSnapshot, HostInteractionCommit> transition, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var commit = transition(Interaction!);
            Interaction = commit.Snapshot;
            AfterTransaction?.Invoke();
            return ValueTask.FromResult(commit.Decision);
        }

        public override ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session,
            CancellationToken cancellationToken)
        {
            MetadataReads++;
            BeforeMetadata?.Invoke();
            return ValueTask.FromResult(new SessionWorkspaceEntry(Authority!, null));
        }
    }

    internal sealed class ManualClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 11, 28, 1, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override long GetTimestamp() => Now.UtcTicks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    }

    internal sealed class CaptureSource : IScreenCaptureSource
    {
        internal IReadOnlyList<DisplayMonitor> Monitors { get; set; } = [];
        internal IReadOnlyList<CapturableWindow> Windows { get; set; } = [];
        internal Exception? Failure { get; set; }
        internal Action? OnRead { get; set; }
        internal Action? AfterRead { get; set; }
        internal int Calls { get; private set; }

        public Task<IReadOnlyList<DisplayMonitor>> GetMonitorsAsync(CancellationToken cancellationToken) =>
            Read(Monitors, cancellationToken);

        public Task<IReadOnlyList<CapturableWindow>> GetWindowsAsync(CancellationToken cancellationToken) =>
            Read(Windows, cancellationToken);

        public async Task<CapturedScreenImage> CaptureMonitorAsync(DisplayMonitor monitor, string label,
            bool includeKoraWindows, CancellationToken cancellationToken)
        {
            await Read<object>([], cancellationToken);
            return new(label, 1568, 882, Png.Add((byte)monitor.Number));
        }

        public async Task<CapturedScreenImage> CaptureWindowAsync(CapturableWindow window, string label,
            CancellationToken cancellationToken)
        {
            await Read<object>([], cancellationToken);
            return new(label, 800, 600, Png);
        }

        private Task<IReadOnlyList<T>> Read<T>(IReadOnlyList<T> records, CancellationToken cancellationToken)
        {
            Calls++;
            OnRead?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is { } failure) { return Task.FromException<IReadOnlyList<T>>(failure); }
            AfterRead?.Invoke();
            return Task.FromResult(records);
        }
    }

    internal sealed class InventorySource : ISystemInventorySource
    {
        internal IReadOnlyList<ApplicationWindowRecord> Applications { get; set; } = [];
        internal IReadOnlyList<ProcessRecord> Processes { get; set; } = [];
        internal IReadOnlyList<ServiceRecord> Services { get; set; } = [];
        internal Exception? Failure { get; set; }
        internal Action? OnRead { get; set; }
        internal int Reads { get; private set; }

        public Task<IReadOnlyList<ApplicationWindowRecord>> GetApplicationsAsync(CancellationToken cancellationToken) =>
            Read(Applications, cancellationToken);

        public Task<IReadOnlyList<ProcessRecord>> GetProcessesAsync(CancellationToken cancellationToken) =>
            Read(Processes, cancellationToken);

        public Task<IReadOnlyList<ServiceRecord>> GetServicesAsync(CancellationToken cancellationToken) =>
            Read(Services, cancellationToken);

        private Task<IReadOnlyList<T>> Read<T>(IReadOnlyList<T> records, CancellationToken cancellationToken)
        {
            Reads++;
            OnRead?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            return Failure is { } failure ? Task.FromException<IReadOnlyList<T>>(failure) : Task.FromResult(records);
        }
    }

    internal sealed class ScreenshotStore : ISessionScreenshotStore
    {
        internal List<(HostRequest Request, IReadOnlyList<CapturedScreenImage> Images, DateTimeOffset CapturedAt)> Retained { get; } = [];
        internal Exception? Failure { get; set; }
        internal Action? OnRetain { get; set; }

        public Task<IReadOnlyList<RetainedScreenshotSummary>> RetainAsync(HostRequest request,
            IReadOnlyList<CapturedScreenImage> images, DateTimeOffset capturedAt, CancellationToken cancellationToken)
        {
            OnRetain?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is { } failure) { return Task.FromException<IReadOnlyList<RetainedScreenshotSummary>>(failure); }
            Retained.Add((request, images, capturedAt));
            return Task.FromResult<IReadOnlyList<RetainedScreenshotSummary>>([.. images.Select((image, index) =>
                new RetainedScreenshotSummary(Guid.NewGuid(), request.SessionId, request.RequestId, capturedAt, index,
                    image.Label, image.Width, image.Height, image.Digest))]);
        }

        public Task<IReadOnlyList<RetainedScreenshotSummary>> ListAsync(HostId<SessionIdentity> session,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RetainedScreenshot?> ReadAsync(HostId<SessionIdentity> session, Guid id,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
