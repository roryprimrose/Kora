using System.Text.Json;

using Kora.Application.Configuration;
using Kora.Core.Artifacts;
using Kora.Core.Dependencies;

namespace Kora.Application.Definitions;

/// <summary>Tracks the observed revision of each Kora-owned instruction or prompt. An observed revision can be used
/// unless the state is unavailable or a save temporarily holds it; the item's Customizations switch decides the rest.</summary>
public sealed class InstructionRevisionCatalogue
{
    private readonly string fileName;
    private readonly ArtifactKind kind;
    private const int MaximumPreferenceBytes = 128 * 1024;
    private static readonly string[] PreferenceProperties = ["Revisions", "Version"];
    private readonly IPreferenceStore store;
    private readonly Lock gate = new();
    private bool unavailable;
    private bool stateObserved;
    private readonly Dictionary<string, (string Revision, Guid Epoch)> observedRevisions = new(StringComparer.Ordinal);
    // A hold lasts until a different revision is observed, so a completed save releases it on reload.
    private readonly Dictionary<string, string?> holds = new(StringComparer.Ordinal);

    public void PublishReconciled(IReadOnlyList<ArtifactDefinition> discovered,
        Action<IReadOnlyList<ArtifactDefinition>> publish)
    {
        // Revision state and its consumer publication share this short gate. A reload cannot
        // publish a usable snapshot calculated before a hold.
        lock (gate) { publish(Reconcile(discovered)); }
    }

    public Guid CaptureReviewEpoch(OwnedInstructionSnapshot reviewed)
    {
        RequireKind(reviewed);
        lock (gate)
        {
            if (!observedRevisions.TryGetValue(reviewed.Name, out var observed)
                || !string.Equals(observed.Revision, reviewed.Revision, StringComparison.Ordinal))
            { throw new InvalidOperationException("The exact owned revision is stale. Reload and review again."); }
            return observed.Epoch;
        }
    }

    public InstructionRevisionCatalogue(IApplicationDataPaths paths, ArtifactKind kind = ArtifactKind.Instruction)
        : this(new LocalPreferenceStore(paths), kind) { }
    internal InstructionRevisionCatalogue(IPreferenceStore store, ArtifactKind kind = ArtifactKind.Instruction)
    {
        _ = OwnedDefinitionKind.DirectoryName(kind);
        this.kind = kind;
        this.store = store;
        // Keep the instruction v1 state byte/schema contract; the other closed kind has independent state.
        fileName = kind == ArtifactKind.Instruction ? "instruction-revisions.json" : "prompt-revisions.json";
    }

    public IReadOnlyList<ArtifactDefinition> Reconcile(IReadOnlyList<ArtifactDefinition> discovered)
    {
        lock (gate)
        {
            if (unavailable) { RetireEpochs(); }
            var state = Load() ?? new Dictionary<string, string?>(StringComparer.Ordinal);
            var names = discovered.Where(item => item.Kind == kind && item.OwnedInstructionName is not null)
                .Select(item => item.OwnedInstructionName!).ToHashSet(StringComparer.Ordinal);
            foreach (var name in state.Keys.Where(name => !names.Contains(name)).ToArray())
            { state.Remove(name); observedRevisions.Remove(name); holds.Remove(name); }
            var result = discovered.Select(artifact =>
            {
                if (artifact.Kind != kind || artifact.OwnedInstructionName is not { } name) { return artifact; }
                var revision = artifact.OwnedInstructionRevision ?? artifact.Digest;
                if (!observedRevisions.TryGetValue(name, out var observed)
                    || !string.Equals(observed.Revision, revision, StringComparison.Ordinal))
                { observedRevisions[name] = (revision, Guid.NewGuid()); }
                if (holds.TryGetValue(name, out var held) && !string.Equals(held, revision, StringComparison.Ordinal))
                { holds.Remove(name); }
                // Saved state keeps only the observed names; earlier approval digests are no longer used.
                state[name] = null;
                return artifact with { IsUseEnabled = !holds.ContainsKey(name) };
            }).ToArray();
            Save(state);
            unavailable = false;
            return result;
        }
    }

    public void Hold(string name, bool existingOnly = false, Action? publish = null)
    {
        OwnedInstructionNames.ReadName(name);
        lock (gate)
        {
            RetireEpoch(name);
            try
            {
                var state = Load() ?? new Dictionary<string, string?>(StringComparer.Ordinal);
                // Failed absent copies must not consume inventory slots or hold an original.
                if (existingOnly && !state.ContainsKey(name)) { return; }
                holds[name] = observedRevisions.TryGetValue(name, out var observed) ? observed.Revision : null;
                state[name] = null;
                Save(state);
            }
            catch { unavailable = true; throw; }
            finally { publish?.Invoke(); }
        }
    }

    public void HoldCandidate(ArtifactDefinition expected, ArtifactCatalogue catalogue)
    {
        lock (gate)
        {
            if (expected.Kind != kind || expected.OwnedInstructionName is not { } name
                || !catalogue.Candidates.Any(candidate => MatchesRevision(candidate, expected)))
            { return; }
            Hold(name, publish: () => catalogue.Update(items => items.Select(candidate => MatchesRevision(candidate, expected)
                ? candidate with { IsUseEnabled = false } : candidate).ToArray()));
        }
    }

    private bool MatchesRevision(ArtifactDefinition candidate, ArtifactDefinition expected) =>
        candidate.Kind == kind && candidate.Source is "kora-profile"
        && string.Equals(candidate.Id, expected.Id, StringComparison.Ordinal)
        && string.Equals(candidate.OwnedInstructionName, expected.OwnedInstructionName, StringComparison.Ordinal)
        && string.Equals(candidate.Digest, expected.Digest, StringComparison.Ordinal)
        && string.Equals(candidate.OwnedInstructionRevision, expected.OwnedInstructionRevision, StringComparison.Ordinal);

    private void RetireEpoch(string name)
    {
        if (observedRevisions.TryGetValue(name, out var observed))
        { observedRevisions[name] = (observed.Revision, Guid.NewGuid()); }
    }

    private void RetireEpochs()
    {
        foreach (var name in observedRevisions.Keys.ToArray()) { RetireEpoch(name); }
    }

    /// <summary>Retires every captured use, for example when the private presentation closes. Items stay usable for new requests.</summary>
    public void RetireCapturedUse()
    {
        lock (gate) { RetireEpochs(); }
    }

    public bool IsEnabled(OwnedInstructionSnapshot snapshot)
    {
        RequireKind(snapshot);
        lock (gate)
        {
            if (unavailable) { return false; }
            _ = Load();
            return observedRevisions.TryGetValue(snapshot.Name, out var observed)
                && string.Equals(observed.Revision, snapshot.Revision, StringComparison.Ordinal)
                && !holds.ContainsKey(snapshot.Name);
        }
    }

    /// <summary>Checks current catalogue authority for an already admitted exact owned revision and capture epoch.
    /// The owning turn must establish capture separately; this does not admit queued use.</summary>
    public bool IsCapturedUseAllowed(OwnedInstructionSnapshot snapshot, Guid epoch)
    {
        RequireKind(snapshot);
        if (snapshot.Document.Definition.Source is not "kora-profile")
        { throw new InvalidDataException("Captured use requires an admitted Kora-owned source snapshot."); }
        lock (gate)
        {
            return IsEnabled(snapshot) && observedRevisions[snapshot.Name].Epoch == epoch;
        }
    }

    public void MarkUnavailable()
    {
        lock (gate)
        {
            unavailable = true;
            RetireEpochs();
            var state = Load();
            if (state is null) { return; }
            foreach (var name in state.Keys.ToArray()) { state[name] = null; }
            Save(state);
        }
    }

    private Dictionary<string, string?>? Load()
    {
        try { return LoadCore(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            unavailable = true;
            RetireEpochs();
            throw;
        }
    }
    private Dictionary<string, string?>? LoadCore()
    {
        var text = store.ReadText(fileName, MaximumPreferenceBytes);
        if (text is null)
        {
            if (stateObserved) { throw new InvalidDataException("Previously observed instruction revision state is missing; restore verified preferences."); }
            return null;
        }
        stateObserved = true;
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 3 });
            var root = document.RootElement;
            if (root.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(PreferenceProperties, StringComparer.Ordinal) is false
                || root.GetProperty("Version").GetInt32() != 1)
            { throw new InvalidDataException("Invalid instruction revision preferences."); }
            var result = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var item in root.GetProperty("Revisions").EnumerateObject())
            {
                OwnedInstructionNames.ReadName(item.Name);
                var digest = item.Value.ValueKind == JsonValueKind.Null ? null : item.Value.GetString();
                if (digest is not null && (digest.Length is < 64 or > 256 || digest.Any(c => c is not (>= 'a' and <= 'f' or >= '0' and <= '9' or '.')))
                    || !result.TryAdd(item.Name, digest) || result.Count > 128)
                { throw new InvalidDataException("Invalid instruction revision identity or digest."); }
            }
            return result;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        { throw new InvalidDataException("Malformed instruction revision state; restore verified local preferences.", exception); }
    }

    private void Save(Dictionary<string, string?> state)
    {
        var text = JsonSerializer.Serialize(new { Version = 1, Revisions = state });
        try
        {
            if (state.Count > 128 || System.Text.Encoding.UTF8.GetByteCount(text) > MaximumPreferenceBytes)
            { throw new InvalidDataException("The owned instruction revision inventory exceeds its persisted bounds."); }
            store.WriteText(fileName, text);
            if (!string.Equals(store.ReadText(fileName, MaximumPreferenceBytes), text, StringComparison.Ordinal))
            { throw new IOException("Instruction revision publication is unconfirmed."); }
            stateObserved = true;
        }
        catch { unavailable = true; throw; }
    }

    private void RequireKind(OwnedInstructionSnapshot snapshot)
    {
        if (snapshot.Document.Definition.Kind != kind)
        { throw new InvalidDataException("The exact reviewed revision belongs to a different owned kind."); }
    }
}
