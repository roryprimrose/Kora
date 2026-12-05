using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Kora.Windows.Credentials;

/// <summary>
/// Windows Credential Manager custody: generic credentials persisted for the current user on this computer
/// (<c>CRED_PERSIST_LOCAL_MACHINE</c>), protected by per-user DPAPI. Any process running as the same Windows user can
/// read them; that residual exposure is the same custody the Copilot CLI uses.
/// </summary>
public sealed unsafe partial class WindowsCredentialManagerStore : IProviderCredentialStore
{
    private const string ProductionPrefix = "Kora/Provider/";
    private const uint GenericType = 1;
    private const uint PersistLocalMachine = 2;
    private const int NotFound = 1168;
    private readonly string prefix;

    public WindowsCredentialManagerStore() : this(ProductionPrefix) { }

    /// <summary>Tests use a unique prefix so they never touch a real saved sign-in.</summary>
    internal WindowsCredentialManagerStore(string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        this.prefix = prefix;
    }

    internal string TargetName(ProviderCredentialSlot slot) => prefix + slot switch
    {
        ProviderCredentialSlot.Claude => "Claude",
        ProviderCredentialSlot.GitHubCopilot => "GitHubCopilot/github.com",
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    public ProviderCredentialRecord? Read(ProviderCredentialSlot slot)
    {
        var target = TargetName(slot);
        if (!CredRead(target, GenericType, 0, out var credential))
        {
            var error = Marshal.GetLastPInvokeError();
            return error == NotFound ? null : throw Unavailable("read", error);
        }
        byte[]? copy = null;
        try
        {
            if (credential->Type != GenericType || credential->CredentialBlobSize is 0 or > ProviderCredentialRecord.MaximumBlobBytes
                || credential->CredentialBlob is null)
            { throw new InvalidDataException("The saved provider sign-in is malformed."); }
            copy = new ReadOnlySpan<byte>(credential->CredentialBlob, (int)credential->CredentialBlobSize).ToArray();
            return ProviderCredentialRecord.Parse(copy);
        }
        finally
        {
            if (copy is not null) { CryptographicOperations.ZeroMemory(copy); }
            CredFree(credential);
        }
    }

    public void Write(ProviderCredentialSlot slot, ProviderCredentialRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var target = TargetName(slot);
        var blob = record.Serialize();
        try
        {
            fixed (char* name = target)
            fixed (char* user = "Kora")
            fixed (byte* bytes = blob)
            {
                var credential = new NativeCredential
                {
                    Type = GenericType,
                    TargetName = name,
                    CredentialBlobSize = (uint)blob.Length,
                    CredentialBlob = bytes,
                    Persist = PersistLocalMachine,
                    UserName = user,
                };
                if (!CredWrite(&credential, 0)) { throw Unavailable("save", Marshal.GetLastPInvokeError()); }
            }
        }
        finally { CryptographicOperations.ZeroMemory(blob); }
    }

    public bool Delete(ProviderCredentialSlot slot)
    {
        if (CredDelete(TargetName(slot), GenericType, 0)) { return true; }
        var error = Marshal.GetLastPInvokeError();
        return error == NotFound ? false : throw Unavailable("delete", error);
    }

    private static IOException Unavailable(string operation, int error) =>
        new("Windows Credential Manager could not " + operation + " the provider sign-in (Win32 error "
            + error.ToString(System.Globalization.CultureInfo.InvariantCulture) + ").");

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeCredential
    {
        internal uint Flags;
        internal uint Type;
        internal char* TargetName;
        internal char* Comment;
        internal uint LastWrittenLow;
        internal uint LastWrittenHigh;
        internal uint CredentialBlobSize;
        internal byte* CredentialBlob;
        internal uint Persist;
        internal uint AttributeCount;
        internal nint Attributes;
        internal char* TargetAlias;
        internal char* UserName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredRead(string target, uint type, uint flags, out NativeCredential* credential);

    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredWrite(NativeCredential* credential, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredDelete(string target, uint type, uint flags);

    [LibraryImport("advapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial void CredFree(void* buffer);
}
