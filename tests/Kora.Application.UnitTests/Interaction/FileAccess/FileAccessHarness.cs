using System.Collections.Immutable;
using System.Diagnostics;

using Kora.Application.Interaction.FileAccess;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Interaction.FileAccess;

internal sealed class FileAccessHarness : IDisposable
{
    internal static readonly Guid Volume = Guid.Parse("11111111-1111-1111-1111-111111111111");
    internal static readonly string HashA = new('a', 64);
    internal static readonly string HashB = new('b', 64);

    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    internal FileAccessHarness(bool qualified = true, Microsoft.Extensions.Logging.ILogger<ScriptFileAccessService>? logger = null)
    {
        ActivitySource.AddActivityListener(listener);
        Prompt = new(Clock);
        Run = NewRun(new(Guid.NewGuid()));
        Store.Sessions[Run.SessionId] = new(Run.SessionId, new(1), true);
        Service = new(Store, Broker, Picker, Prompt, Clock, () => qualified, logger ?? NullLogger<ScriptFileAccessService>.Instance);
    }

    internal FakeClock Clock { get; } = new();
    internal FakeRuleStore Store { get; } = new();
    internal FakeBroker Broker { get; } = new();
    internal FakePicker Picker { get; } = new();
    internal FakePrompt Prompt { get; }
    internal ScriptFileAccessService Service { get; }
    internal HostRequest Run { get; }
    internal FileAccessScriptIdentity Script { get; } = new("user.scripts", "photo-tidy", HashA);

    internal static HostRequest NewRun(HostId<SessionIdentity> session) =>
        new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid()));

    internal static FileAccessLocation At(string path) => new(Volume, FileAccessPath.Parse(path));

    internal static FileAccessLocations Locations() => new(
        [At(@"C:\Users\me\AppData\Local\Kora")], [At(@"C:\Users\me")], [At(@"C:\Windows")]);

    internal ScriptFileAccessRun Register(HostRequest? run = null, FileAccessScriptIdentity? script = null,
        ScriptExecutionContainment containment = ScriptExecutionContainment.Contained) =>
        Service.RegisterRun(run ?? Run, script ?? Script, containment);

    internal static async Task<T> In<T>(HostRequest request, Func<Task<T>> operation)
    {
        using var scope = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        return await operation();
    }

    internal static async Task In(HostRequest request, Func<Task> operation)
    {
        using var scope = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await operation();
    }

    internal Task<FileAccessOutcome> RequestAsync(ScriptFileAccessRun run, string path = @"C:\Data\photos\a.jpg",
        FileAccessTargetKind kind = FileAccessTargetKind.File, FileAccessKind access = FileAccessKind.Read) =>
        RequestCancellableAsync(run, TestContext.Current.CancellationToken, path, kind, access);

    internal Task<FileAccessOutcome> RequestCancellableAsync(ScriptFileAccessRun run, CancellationToken token,
        string path = @"C:\Data\photos\a.jpg", FileAccessTargetKind kind = FileAccessTargetKind.File,
        FileAccessKind access = FileAccessKind.Read) =>
        In(run.Request, () => Service.RequestAsync(run, path, kind, access, token));

    internal FileAccessRule Seed(FileAccessScope scope, FileAccessRuleEffect effect = FileAccessRuleEffect.Allow,
        OperationGrantScope lifetime = OperationGrantScope.Perpetual, FileAccessScriptIdentity? script = null,
        FileAccessKind access = FileAccessKind.Read, HostRequest? run = null)
    {
        var owner = run ?? Run;
        var rule = new FileAccessRule(new(Guid.NewGuid()), new(1), effect, lifetime, script ?? Script, access, scope,
            owner.SessionId, new(1), effect == FileAccessRuleEffect.Allow && lifetime == OperationGrantScope.Once ? owner.InvocationId : null,
            RequestOrigin.LocalUi, Clock.GetUtcNow());
        Store.Rules[rule.Id] = rule;
        return rule;
    }

    internal static FileAccessScope Folder(string path) => new(At(path), FileAccessCoverage.Subtree);
    internal static FileAccessScope Exact(string path) => new(At(path), FileAccessCoverage.Exact);

    public void Dispose()
    {
        Service.Dispose();
        listener.Dispose();
    }

    internal sealed class FakeClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 5, 1, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        internal void Advance(TimeSpan by) => Now += by;
    }

    internal sealed class FakeRuleStore : IFileAccessRuleStore
    {
        internal Dictionary<HostId<ApprovalIdentity>, FileAccessRule> Rules { get; } = [];
        internal Dictionary<HostId<SessionIdentity>, WorkSessionAuthorization> Sessions { get; } = [];
        internal SessionPermissionLevel Level { get; set; } = SessionPermissionLevel.ReviewAll;
        internal List<(HostRequest Request, FileAccessRuleCommit Commit)> Audits { get; } = [];
        internal Action<int>? BeforeTransition { get; set; }
        internal Action<int>? AfterTransition { get; set; }
        internal int Transactions { get; private set; }

        private readonly Lock gate = new();

        // Serialized like the real store's transaction lease.
        public ValueTask<FileAccessRuleCommit?> TransactAsync(HostRequest request, FileAccessRuleSelector selector,
            Func<FileAccessRuleSnapshot, FileAccessRuleCommit?> transition, Func<bool> admitted, CancellationToken cancellationToken)
        {
            lock (gate) { return Transact(request, selector, transition, admitted, cancellationToken); }
        }

        private ValueTask<FileAccessRuleCommit?> Transact(HostRequest request, FileAccessRuleSelector selector,
            Func<FileAccessRuleSnapshot, FileAccessRuleCommit?> transition, Func<bool> admitted, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Transactions++;
            BeforeTransition?.Invoke(Transactions);
            var session = Sessions.TryGetValue(request.SessionId, out var known) ? known : new(request.SessionId, new(1), false);
            var snapshot = new FileAccessRuleSnapshot(session, Level, [.. Rules.Values
                .Where(rule => rule.IsActive && selector.Selects(rule)).OrderBy(rule => rule.Id.Value)]);
            var commit = transition(snapshot);
            if (commit is null)
            {
                AfterTransition?.Invoke(Transactions);
                return ValueTask.FromResult<FileAccessRuleCommit?>(null);
            }
            commit.Validate(snapshot, request, selector);
            if (!admitted()) { throw new InvalidOperationException("Synthetic admission changed at commit."); }
            foreach (var rule in commit.Rules) { Rules[rule.Id] = rule; }
            Audits.Add((request, commit));
            AfterTransition?.Invoke(Transactions);
            return ValueTask.FromResult<FileAccessRuleCommit?>(commit);
        }

        public ValueTask<FileAccessRulePage> ReadActivePageAsync(HostId<ApprovalIdentity>? after, CancellationToken cancellationToken)
        {
            var active = Rules.Values.Where(rule => rule.IsActive && (after is null || rule.Id.Value.CompareTo(after.Value.Value) > 0))
                .OrderBy(rule => rule.Id.Value).ToArray();
            var page = active.Take(FileAccessRulePage.MaximumRules).ToImmutableArray();
            return ValueTask.FromResult(new FileAccessRulePage(page,
                active.Length > FileAccessRulePage.MaximumRules ? page[^1].Id : null));
        }
    }

    internal sealed class FakeHandle(FileAccessLocation final, FakeBroker? broker = null,
        FileAccessTargetKind kind = FileAccessTargetKind.File, bool created = false) : IFileAccessHandle
    {
        internal bool Disposed { get; private set; }
        public FileAccessLocation FinalLocation => final;
        public FileAccessTargetKind TargetKind => kind;
        public bool WasCreated => created;
        public async ValueTask<byte[]> ReadAsync(int maximumBytes, CancellationToken cancellationToken)
        {
            if (broker?.BeforeRead is { } wait) { await wait(); }
            cancellationToken.ThrowIfCancellationRequested();
            var content = broker?.Content.GetValueOrDefault(final.Path.Value) ?? [];
            if (content.Length > maximumBytes) { throw new IOException("Oversized fake file."); }
            return content;
        }
        public ValueTask WriteAsync(ReadOnlyMemory<byte> content, bool append, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            broker!.Content[final.Path.Value] = append
                ? [.. broker.Content.GetValueOrDefault(final.Path.Value) ?? [], .. content.Span] : content.ToArray();
            broker.Effects++;
            return ValueTask.CompletedTask;
        }
        public ValueTask<IReadOnlyList<(string Name, bool IsDirectory)>> ListAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<(string Name, bool IsDirectory)>>(broker?.Entries.GetValueOrDefault(final.Path.Value) ?? []);
        public ValueTask DeleteAsync(CancellationToken cancellationToken)
        {
            broker!.Content.Remove(final.Path.Value);
            broker.Effects++;
            return ValueTask.CompletedTask;
        }
        public ValueTask MoveAsync(IFileAccessHandle destination, bool replace, CancellationToken cancellationToken)
        {
            broker!.Content[destination.FinalLocation.Path.Value] = broker.Content[final.Path.Value];
            broker.Content.Remove(final.Path.Value);
            broker.Effects++;
            return ValueTask.CompletedTask;
        }
        public void Dispose() => Disposed = true;
    }

    internal sealed class FakeBroker : IFileAccessBroker
    {
        internal Dictionary<string, FileAccessResolution> Resolutions { get; } = new(StringComparer.Ordinal);
        internal FileAccessLocations Locations { get; set; } = FileAccessHarness.Locations();
        internal Func<FileAccessLocation, FileAccessLocation>? Final { get; set; }
        internal Func<string, FileAccessTargetKind, FileAccessKind, FileAccessResolution>? ResolveOverride { get; set; }
        internal Func<FileAccessLocation, FileAccessTargetKind, bool>? CreateTarget { get; set; }
        internal HashSet<string> CreatedTargets { get; } = new(StringComparer.Ordinal);
        internal Exception? OpenFailure { get; set; }
        internal FileAccessLocation? Nearest { get; set; }
        internal bool NearestMissing { get; set; }
        internal List<FakeHandle> Opened { get; } = [];
        internal int Resolves { get; private set; }
        internal Dictionary<string, byte[]> Content { get; } = new(StringComparer.Ordinal);
        internal Dictionary<string, IReadOnlyList<(string Name, bool IsDirectory)>> Entries { get; } = new(StringComparer.Ordinal);
        internal Func<Task>? BeforeRead { get; set; }
        internal int Effects { get; set; }

        public ValueTask<FileAccessResolution> ResolveAsync(string path, FileAccessTargetKind kind, FileAccessKind access,
            CancellationToken cancellationToken)
        {
            Resolves++;
            if (ResolveOverride is { } resolve) { return ValueTask.FromResult(resolve(path, kind, access)); }
            return ValueTask.FromResult(Resolutions.TryGetValue(path, out var known) ? known
                : FileAccessPath.TryParse(path, out var parsed)
                    ? new FileAccessResolution(FileAccessResolutionStatus.Resolved, new(Volume, parsed), true)
                    : FileAccessResolution.Failed(FileAccessResolutionStatus.InvalidPath));
        }

        public ValueTask<FileAccessLocation?> NearestExistingFolderAsync(FileAccessLocation location, CancellationToken cancellationToken) =>
            ValueTask.FromResult(NearestMissing ? null : Nearest ?? location);

        public ValueTask<IFileAccessHandle> OpenAsync(FileAccessLocation target, FileAccessTargetKind kind, FileAccessKind access,
            CancellationToken cancellationToken)
        {
            if (OpenFailure is { } failure) { throw failure; }
            var created = CreateTarget?.Invoke(target, kind) ?? false;
            if (created) { CreatedTargets.Add(target.Path.Value); Effects++; }
            var handle = new FakeHandle(Final?.Invoke(target) ?? target, this, kind, created);
            lock (Opened) { Opened.Add(handle); }
            return ValueTask.FromResult<IFileAccessHandle>(handle);
        }

        public FileAccessLocations ReadLocations() => Locations;
    }

    internal sealed class FakePicker : IFileAccessFolderPicker
    {
        internal string? Result { get; set; }
        internal FileAccessLocation? Start { get; private set; }
        internal Func<Task>? During { get; set; }

        public async Task<string?> PickFolderAsync(FileAccessLocation start, CancellationToken cancellationToken)
        {
            Start = start;
            if (During is { } during) { await during(); }
            return Result;
        }
    }

    internal sealed class FakePrompt(FakeClock clock) : IFileAccessPrompt
    {
        internal Func<FileAccessCardViewModel, CancellationToken, Task>? Behavior { get; set; }
        internal List<FileAccessCardViewModel> Cards { get; } = [];

        internal Func<FileAccessCardViewModel, CancellationToken, Task> Answers(FileAccessDecision decision,
            FileAccessScopeChoice choice = FileAccessScopeChoice.Target, RequestOrigin channel = RequestOrigin.LocalUi,
            Func<bool>? admitted = null) => (card, _) =>
        {
            card.MarkPresented();
            clock.Advance(FileAccessCardViewModel.ArmingDelay);
            if (choice != FileAccessScopeChoice.OtherFolder) { card.Choice = choice; }
            if (!card.Answer(decision, channel, admitted ?? (() => true)))
            { throw new InvalidOperationException("The synthetic card answer was refused: " + card.Explanation); }
            return Task.CompletedTask;
        };

        public Task PresentAsync(FileAccessCardViewModel card, CancellationToken cancellationToken)
        {
            lock (Cards) { Cards.Add(card); }
            return Behavior?.Invoke(card, cancellationToken) ?? Task.CompletedTask;
        }
    }
}
