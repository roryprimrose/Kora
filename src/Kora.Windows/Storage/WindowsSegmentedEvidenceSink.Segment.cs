namespace Kora.Windows.Storage;

public sealed partial class WindowsSegmentedEvidenceSink
{
    private sealed class Segment(SegmentEntry entry, WindowsSqliteEvidenceSink sink,
        RestrictedStorageDirectory directory) : IDisposable
    {
        private FileStream? databasePin;
        private FileStream? journalPin;
        public SegmentEntry Entry { get; private set; } = entry;
        public WindowsSqliteEvidenceSink Sink => sink;
        private string DatabasePath => Path.Combine(directory.Root, "evidence.db");
        private string JournalPath => DatabasePath + "-journal";
        public long DatabaseLength => new FileInfo(DatabasePath).Length;
        public void MoveAuditBase(long auditBase) => Entry = Entry with { AuditBase = auditBase };

        public void AdmitAndSeal(bool initialAdmission = false, Action<Guid>? visitEvidenceIds = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (databasePin is not null) { throw new InvalidOperationException("The segment is already pinned."); }
            directory.Verify();
            directory.VerifyFile(DatabasePath);
            directory.VerifyFile(JournalPath);
            databasePin = new(DatabasePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                journalPin = new(JournalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                var state = sink.ReadSegmentState(initialAdmission, visitEvidenceIds, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var digest = Convert.ToHexString(sink.SegmentDigest(cancellationToken));
                var journalDigest = Hash(journalPin, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var databaseIdentity = WindowsFileIdentity.Read(databasePin.SafeFileHandle);
                var journalIdentity = WindowsFileIdentity.Read(journalPin.SafeFileHandle);
                if (Entry.DatabaseDigest is not null && (!string.Equals(Entry.DatabaseDigest, digest, StringComparison.Ordinal)
                    || !string.Equals(Entry.JournalDigest, journalDigest, StringComparison.Ordinal)
                    || !string.Equals(Entry.DatabaseIdentity, databaseIdentity, StringComparison.Ordinal)
                    || !string.Equals(Entry.JournalIdentity, journalIdentity, StringComparison.Ordinal)
                    || Entry.AuditCount != state.AuditCount))
                {
                    throw new InvalidDataException("A retained evidence segment changed after it was sealed.");
                }
                Entry = Entry with
                {
                    Sealed = true, AuditCount = state.AuditCount, DatabaseDigest = digest,
                    JournalDigest = journalDigest, DatabaseIdentity = databaseIdentity, JournalIdentity = journalIdentity,
                };
                sink.ReleaseParsedHistory();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Readmission pins the inventory's sealed files without rereading their contents. Every reader and
        // maintenance path calls VerifySeal, so digest and row validation stay at the point of use.
        public void PinSealed()
        {
            if (databasePin is not null) { throw new InvalidOperationException("The segment is already pinned."); }
            directory.Verify();
            directory.VerifyFile(DatabasePath);
            directory.VerifyFile(JournalPath);
            databasePin = new(DatabasePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                journalPin = new(JournalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                VerifyProtection();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void PrepareRead(CancellationToken token)
        {
            VerifySeal(token);
            using var lease = sink.AcquireReadLease(token);
            using var connection = sink.OpenReadOnly(initialAdmission: false, token,
                verifiedSeal: Entry.DatabaseDigest, parallelizeRows: false);
            VerifySeal(token);
        }

        public void VerifySeal(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            VerifyProtection();
            sink.RequireSegmentDigest(Entry.DatabaseDigest!, token);
            if (!string.Equals(Hash(journalPin, token), Entry.JournalDigest, StringComparison.Ordinal))
            {
                throw new InvalidDataException("A sealed evidence journal changed after admission.");
            }
        }

        [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(databasePin), nameof(journalPin))]
        private void VerifyProtection()
        {
            directory.Verify();
            directory.VerifyFile(DatabasePath);
            directory.VerifyFile(JournalPath);
            if (databasePin is null || journalPin is null
                || !string.Equals(WindowsFileIdentity.Read(databasePin.SafeFileHandle), Entry.DatabaseIdentity, StringComparison.Ordinal)
                || !string.Equals(WindowsFileIdentity.Read(journalPin.SafeFileHandle), Entry.JournalIdentity, StringComparison.Ordinal))
            {
                throw new InvalidDataException("A sealed evidence segment lost its admitted file protection.");
            }
        }

        private static string Hash(FileStream stream, CancellationToken token)
        {
            stream.Position = 0;
            return Convert.ToHexString(RestrictedSqliteDatabase.HashStream(stream, token));
        }

        // The caller verifies the seal before this mutation boundary.
        public void UnsealForMaintenance()
        {
            Dispose();
            Entry = Entry with
            {
                DatabaseDigest = null, JournalDigest = null, DatabaseIdentity = null, JournalIdentity = null,
            };
        }

        public void Dispose()
        {
            sink.ForgetReadProof();
            databasePin?.Dispose();
            databasePin = null;
            journalPin?.Dispose();
            journalPin = null;
        }
    }
}
