using System.Security.Cryptography;
using System.Text.Json;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSegmentedEvidenceSink
{
    private const string CompactionIntentName = "compaction.json";
    private const string CompactionPendingName = "compaction.pending";
    private const string CompactionStageName = "compaction.inventory";

    private string CompactionPath(string name) => Path.Combine(directory.Root, name);

    private bool Compact()
    {
        var cutoff = (time ?? TimeProvider.System).GetUtcNow();
        for (var index = 0; index < segments.Count - 2; index++)
        {
            if (TryCompact(index, cutoff)) { return true; }
        }
        return false;
    }

    private bool TryCompact(int index, DateTimeOffset cutoff)
    {
        var current = inventory!;
        var first = segments[index];
        var second = segments[index + 1];
        first.VerifySeal();
        second.VerifySeal();
        var intent = new CompactionIntent(current.StoreIdentity, checked(current.Generation + 1),
            Convert.ToHexString(inventoryDigest!), first.Entry, second.Entry);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(intent, Format);
        WriteCompactionIntent(bytes);
        var candidate = NewSegment(new(GenerationSegmentId(intent.Generation), false,
            first.Entry.AuditBase, 0, null, null, null, null));
        var adopted = false;
        try
        {
            candidate.Sink.Initialize();
            if (!candidate.Sink.TryCopyRetainedRows(first.Sink, second.Sink, cutoff))
            {
                DeleteCompactionSegment(candidate.Entry.Id);
                DeleteCompactionFile(CompactionIntentName);
                return false;
            }
            candidate.AdmitAndSeal(visitEvidenceIds: _ => { });
            var entries = current.Segments.ToList();
            entries.RemoveRange(index, 2);
            entries.Insert(index, candidate.Entry);
            for (var next = index + 1; next < entries.Count; next++)
            {
                var previous = entries[next - 1];
                entries[next] = entries[next] with { AuditBase = checked(previous.AuditBase + previous.AuditCount) };
            }
            inventory = current with
            {
                Version = 3,
                Generation = intent.Generation,
                Segments = [.. entries],
                CompactionDigest = Convert.ToHexString(SHA256.HashData(bytes)),
            };
            PublishInventory(first: false);
            compactionCheckpoint?.Invoke(CompactionPhase.AfterPublication);
            segments.RemoveRange(index, 2);
            segments.Insert(index, candidate);
            adopted = true;
            for (var next = index + 1; next < entries.Count; next++)
            {
                segments[next].MoveAuditBase(entries[next].AuditBase);
            }
            preparationPosition = retentionPosition = 0;
            first.Dispose();
            second.Dispose();
            CompleteCompaction(intent);
            VerifyInventory();
            return true;
        }
        finally
        {
            if (!adopted) { candidate.Dispose(); }
        }
    }

    private void WriteCompactionIntent(byte[] bytes)
    {
        var pending = CompactionPath(CompactionPendingName);
        using (var file = directory.CreateNewFile(pending, FileOptions.WriteThrough))
        {
            file.Write(bytes);
            file.Flush(flushToDisk: true);
        }
        directory.VerifyFile(pending);
        File.Move(pending, CompactionPath(CompactionIntentName));
    }

    private void RecoverCompaction()
    {
        var intentPath = CompactionPath(CompactionIntentName);
        if (!RestrictedStorageDirectory.EntryExists(intentPath))
        {
            if (RestrictedStorageDirectory.EntryExists(CompactionPath(CompactionPendingName)))
            {
                // No candidate creation is admitted before the intent is published.
                VerifyInventory(allowedRootEntry: CompactionPendingName);
                DeleteCompactionFile(CompactionPendingName);
            }
            return;
        }

        var current = inventory!;
        directory.VerifyFile(intentPath);
        byte[] bytes;
        using (var file = new FileStream(intentPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bytes = ReadInventoryBytes(file);
        }
        CompactionIntent intent;
        try
        {
            using var document = JsonDocument.Parse(bytes);
            WindowsSqliteEvidenceSink.RequireUnique(document.RootElement);
            intent = JsonSerializer.Deserialize<CompactionIntent>(bytes, Format)
                ?? throw new InvalidDataException("The evidence compaction intent is missing.");
            if (intent.First is null || intent.Second is null
                || !string.Equals(intent.StoreIdentity, current.StoreIdentity, StringComparison.Ordinal)
                || !IsDigest(intent.PreviousDigest) || intent.Generation < 2
                || intent.Generation > long.MaxValue - MaximumSegments
                || !IsCompactionSource(intent.First, allowLegacy: true) || !IsCompactionSource(intent.Second, allowLegacy: false)
                || string.Equals(intent.First.Id, intent.Second.Id, StringComparison.Ordinal)
                || checked(intent.First.AuditBase + intent.First.AuditCount) != intent.Second.AuditBase)
            {
                throw new InvalidDataException("The evidence compaction intent is invalid.");
            }
        }
        catch (Exception exception) when (exception is JsonException or OverflowException)
        {
            throw new InvalidDataException("The evidence compaction intent is malformed.", exception);
        }

        var id = GenerationSegmentId(intent.Generation);
        if (current.Generation == intent.Generation - 1
            && string.Equals(intent.PreviousDigest, Convert.ToHexString(inventoryDigest!), StringComparison.Ordinal)
            && !current.Segments.Any(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
            && Array.IndexOf(current.Segments, intent.First) is var index && index >= 0
            && index + 1 < current.Segments.Length && current.Segments[index + 1] == intent.Second)
        {
            VerifyInventory(CompactionIntentName, CompactionStageName, [id]);
            using var first = NewSegment(intent.First);
            using var second = NewSegment(intent.Second);
            first.PinSealed();
            second.PinSealed();
            first.VerifySeal();
            second.VerifySeal();
            DeleteCompactionSegment(id);
            DeleteCompactionFile(CompactionStageName);
            DeleteCompactionFile(CompactionIntentName);
            return;
        }
        if (current.Generation == intent.Generation
            && string.Equals(current.CompactionDigest, Convert.ToHexString(SHA256.HashData(bytes)), StringComparison.Ordinal)
            && current.Segments.SingleOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
                is { Sealed: true } entry
            && entry.AuditBase == intent.First.AuditBase
            && !current.Segments.Any(segment => string.Equals(segment.Id, intent.First.Id, StringComparison.Ordinal)
                || string.Equals(segment.Id, intent.Second.Id, StringComparison.Ordinal)))
        {
            VerifyInventory(CompactionIntentName, optionalSegments: [intent.First.Id, intent.Second.Id]);
            using var replacement = NewSegment(entry);
            replacement.AdmitAndSeal();
            CompleteCompaction(intent);
            return;
        }
        throw new InvalidDataException("The evidence compaction intent does not match the committed inventory.");
    }

    private static bool IsCompactionSource(SegmentEntry? entry, bool allowLegacy) =>
        entry is { Sealed: true, AuditCount: >= 0, AuditBase: >= 0 }
        && (IsSegmentId(entry.Id) || (allowLegacy && string.Equals(entry.Id, LegacyId, StringComparison.Ordinal)))
        && IsDigest(entry.DatabaseDigest) && IsDigest(entry.JournalDigest)
        && !string.IsNullOrEmpty(entry.DatabaseIdentity) && !string.IsNullOrEmpty(entry.JournalIdentity);

    private void CompleteCompaction(CompactionIntent intent)
    {
        DeleteCompactionSegment(intent.First.Id, intent.First);
        DeleteCompactionSegment(intent.Second.Id, intent.Second);
        DeleteCompactionFile(CompactionIntentName);
    }

    private void DeleteCompactionFile(string name)
    {
        var path = CompactionPath(name);
        if (!RestrictedStorageDirectory.EntryExists(path)) { return; }
        directory.VerifyFile(path);
        if (new FileInfo(path).Length > MaximumInventoryBytes)
        {
            throw new InvalidDataException("Evidence compaction metadata exceeds its bound.");
        }
        File.Delete(path);
    }

    private void DeleteCompactionSegment(string id, SegmentEntry? retired = null)
    {
        var legacy = string.Equals(id, LegacyId, StringComparison.Ordinal);
        var localPaths = legacy ? paths : new SegmentPaths(directory.Artifacts, paths.RoamingRoot);
        var partition = legacy ? WindowsSqliteEvidenceSink.PartitionName : id;
        var storage = new RestrictedStorageDirectory(localPaths, includeKeys: false, partitionName: partition);
        if (!storage.HasExistingPartition()) { return; }
        storage.VerifyPartitionRoot();
        var entries = Directory.EnumerateFileSystemEntries(storage.Root).Take(5)
            .Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
        if (!entries.IsSubsetOf(["Artifacts", "operation.lock", "evidence.db", "evidence.db-journal"]))
        {
            throw new InvalidDataException("Evidence compaction will not retire an uninventoried file.");
        }
        if (entries.Contains("Artifacts"))
        {
            storage.VerifyArtifacts();
            if (Directory.EnumerateFileSystemEntries(storage.Artifacts).Any())
            {
                throw new InvalidDataException("Evidence compaction will not retire an uninventoried artifact.");
            }
        }
        VerifyFile("operation.lock", null);
        VerifyFile("evidence.db", retired?.DatabaseIdentity);
        VerifyFile("evidence.db-journal", retired?.JournalIdentity);
        if (entries.Remove("Artifacts")) { Directory.Delete(storage.Artifacts); }
        foreach (var name in entries)
        {
            File.Delete(Path.Combine(storage.Root, name!));
        }
        Directory.Delete(storage.Root);

        void VerifyFile(string name, string? identity)
        {
            if (!entries.Contains(name)) { return; }
            var file = Path.Combine(storage.Root, name);
            storage.VerifyFile(file);
            if (identity is null) { return; }
            using var pin = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!string.Equals(WindowsFileIdentity.Read(pin.SafeFileHandle), identity, StringComparison.Ordinal))
            {
                throw new InvalidDataException("An evidence compaction source no longer has its recorded identity.");
            }
        }
    }

    private sealed record CompactionIntent(string StoreIdentity, long Generation, string PreviousDigest,
        SegmentEntry First, SegmentEntry Second);
}
