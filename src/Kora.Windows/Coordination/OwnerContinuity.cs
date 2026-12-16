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
    internal bool RequiresRecovery { get; private set; }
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

#if DEBUG
    internal bool HasUncleanOwner => !DebugRecovery.CanStart;
#else
    internal bool HasUncleanOwner => File.Exists(path);
#endif

    internal void Begin()
    {
        if (marker is not null)
        {
            throw new InvalidOperationException("The previous assistant has no verified clean exit; continuity is already active.");
        }
#if DEBUG
        if (!DebugRecovery.CanStart)
        {
            DebugRecovery.RequireDepartedOwner();
            BeginRestrictedRecovery();
            return;
        }
        DebugRecovery.Prepare();
#else
        if (File.Exists(path))
        {
            if (File.Exists(path + ".debug-recovery"))
            {
                throw new InvalidDataException("A recovery or installer reservation requires its owning build to verify it. No assistant work was admitted.");
            }
            BeginRestrictedRecovery();
            return;
        }
#endif
        if (File.Exists(path))
        {
            throw new InvalidOperationException("Ownership evidence changed during startup. No assistant work was admitted.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        marker = CoordinationNative.CreateUserContinuityFile(path, sid);
        marker.WriteByte(1);
        marker.Flush(flushToDisk: true);
#if DEBUG
        DebugRecovery.Begin();
#endif
    }

    private void BeginRestrictedRecovery()
    {
        FileStream? recovered = null;
        try
        {
            if (File.Exists(path))
            {
                recovered = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                CoordinationNative.VerifyMutexDescriptor(
                    recovered.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access),
                    $"D:P(A;;FA;;;{sid})");
                if (recovered.Length != 1 || recovered.ReadByte() != 1)
                {
                    throw new InvalidDataException("The previous ownership marker is malformed or belongs to maintenance. Recovery did not change it.");
                }
            }
            else
            {
                recovered = CoordinationNative.CreateUserContinuityFile(path, sid);
                recovered.WriteByte(1);
                recovered.Flush(flushToDisk: true);
            }
            // Retain the original evidence and its exclusive handle, not a fictional clean exit.
            marker = recovered;
            RequiresRecovery = true;
        }
        catch
        {
            recovered?.Dispose();
            throw;
        }
    }

    internal void End(bool safelyDisposed)
    {
        if (marker is null)
        {
            return;
        }

        marker.Dispose();
        marker = null;
        if (RequiresRecovery)
        {
            return;
        }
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
