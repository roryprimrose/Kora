using System.Security.AccessControl;

namespace Kora.Windows.Coordination;

/// <summary>
/// One non-sensitive dirty bit survives disappearance of the last named-mutex handle.
/// It contains no identity, ticket, conversation, approval or work/session state.
/// </summary>
internal sealed class OwnerContinuity : IDisposable
{
    private readonly string path;
    private readonly string sid;
    private FileStream? marker;
    internal PreviousOwnerRecovery PreviousOwner { get; private set; }
#if DEBUG
    internal DebugOwnerRecovery DebugRecovery { get; }
#endif

    internal OwnerContinuity(string sid, string? markerPath = null)
    {
        this.sid = sid;
        path = markerPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Kora", "Coordination", "unclean-owner");
#if DEBUG
        DebugRecovery = new(path, sid, DebugOwnerRecovery.CurrentOwner());
#endif
    }

    internal bool HasUncleanOwner => File.Exists(path) || File.Exists(path + ".debug-recovery");

    internal void Begin()
    {
        if (marker is not null)
        {
            throw new InvalidOperationException("The previous assistant has no verified clean exit; continuity is already active.");
        }
#if DEBUG
        var previous = DebugRecovery.Inspect();
#else
        if (File.Exists(path + ".debug-recovery"))
        {
            throw new InvalidDataException("A recovery or installer reservation requires its owning build to verify it. No assistant work was admitted.");
        }
        var previous = File.Exists(path) ? PreviousOwnerRecovery.ExternalWorkUnverified : PreviousOwnerRecovery.None;
#endif
        if (File.Exists(path)) { DeletePreviousMarker(); }
#if DEBUG
        DebugRecovery.DeletePreviousRecord();
#endif
        if (File.Exists(path))
        {
            throw new InvalidOperationException("Ownership evidence changed during startup. No assistant work was admitted.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        marker = CoordinationNative.CreateUserContinuityFile(path, sid);
        marker.WriteByte(1);
        marker.Flush(flushToDisk: true);
        PreviousOwner = previous;
#if DEBUG
        DebugRecovery.Begin();
#endif
    }

    // The caller holds the owner mutex, so the previous owner has departed. Only a validated owner bit is
    // replaced; the startup audit, not this file, records that its external work is unconfirmed.
    private void DeletePreviousMarker()
    {
        using var previous = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Delete);
        CoordinationNative.VerifyMutexDescriptor(
            previous.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access),
            $"D:P(A;;FA;;;{sid})");
        if (previous.Length != 1 || previous.ReadByte() != 1)
        {
            throw new InvalidDataException("The previous ownership marker is malformed or belongs to maintenance. Recovery did not change it.");
        }
        File.Delete(path);
    }

    internal void End(bool safelyDisposed)
    {
        if (marker is null)
        {
            return;
        }

        marker.Dispose();
        marker = null;
#if DEBUG
        DebugRecovery.End(safelyDisposed);
#endif
        if (safelyDisposed)
        {
            File.Delete(path);
        }
    }

    public void Dispose() => End(safelyDisposed: false);
}
