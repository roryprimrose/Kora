using System.Security.Cryptography;

namespace Kora.Windows.Storage;

internal sealed partial class RestrictedSqliteDatabase
{
    internal string ReadIdentity()
    {
        VerifyFiles();
        using var handle = File.OpenHandle(databasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return WindowsFileIdentity.Read(handle);
    }

    // Binds the verified file identity to the exact database and journal bytes. Equal receipts mean
    // an unchanged file whose deterministic open/validation outcome is already known.
    // Name-based metadata only: no handle, lease or content read. Null when either file is missing.
    internal FileMetadataObservation? ObserveFileMetadata()
    {
        var database = new FileInfo(databasePath);
        var journal = new FileInfo(journalPath);
        if (!database.Exists || !journal.Exists) { return null; }
        try
        {
            var entries = Directory.EnumerateFileSystemEntries(directory.Root).Order(StringComparer.Ordinal);
            return new(database.Length, database.LastWriteTimeUtc.Ticks, journal.Length, journal.LastWriteTimeUtc.Ticks,
                string.Join('|', entries));
        }
        // An unobservable partition takes the full check, which reports the typed outcome.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return null; }
    }

    internal readonly record struct FileMetadataObservation(long DatabaseLength, long DatabaseWriteTicks,
        long JournalLength, long JournalWriteTicks, string Entries);

    internal string ReadContentReceipt()
    {
        VerifyFiles();
        using var database = new FileStream(databasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var journal = new FileStream(journalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return string.Join('|', WindowsFileIdentity.Read(database.SafeFileHandle),
            Convert.ToHexString(SHA256.HashData(database)), Convert.ToHexString(SHA256.HashData(journal)));
    }

    internal byte[] ComputeDatabaseDigest(CancellationToken token = default)
    {
        VerifyFiles();
        using var stream = new FileStream(
            databasePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            bufferSize: 1024 * 1024,
            FileOptions.SequentialScan);
        var digest = HashStream(stream, token);
        VerifyFiles();
        return digest;
    }

    internal static byte[] HashStream(FileStream stream, CancellationToken token)
    {
        if (!token.CanBeCanceled) { return SHA256.HashData(stream); }
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buffer = stackalloc byte[8192];
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var count = stream.Read(buffer);
            if (count == 0) { return hash.GetHashAndReset(); }
            hash.AppendData(buffer[..count]);
        }
    }
}
