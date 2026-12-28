using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Kora.Windows.Mcp;

internal sealed partial class WindowsMcpCredentialStore
{
    private const int UiForbidden = 1;
    private const int MaximumProtectedBytes = MaximumFileBytes;

    private static byte[] Protect(byte[] plaintext, string serverId)
    {
        var output = Transform(plaintext, serverId, protect: true);
        return output ?? throw new IOException("Windows couldn't protect the MCP sign-in for this user.");
    }

    private static byte[] Unprotect(byte[] ciphertext, string serverId)
    {
        if (ciphertext.Length is 0 or > MaximumProtectedBytes)
        { throw new InvalidDataException("The saved MCP sign-in is damaged."); }
        var output = Transform(ciphertext, serverId, protect: false);
        return output ?? throw new InvalidDataException(
            "The saved MCP sign-in can't be opened by this Windows user or is damaged.");
    }

    // Entropy binds each protected blob to its server slot, so a copied file can't be read as another server.
    private static byte[] Entropy(string serverId) =>
        [.. "Kora.Windows.Mcp.Credential.v1\0"u8, .. SHA256.HashData(Encoding.UTF8.GetBytes(serverId))];

    private static byte[]? Transform(byte[] bytes, string serverId, bool protect)
    {
        if (!OperatingSystem.IsWindows())
        { throw new IOException("Saved MCP sign-ins require Windows user data protection."); }

        var entropyBytes = Entropy(serverId);
        DataBlob input = default;
        DataBlob entropy = default;
        DataBlob output = default;
        try
        {
            input = Allocate(bytes);
            entropy = Allocate(entropyBytes);
            // CurrentUser scope only: LocalMachine and UI prompts are never requested.
            var succeeded = protect
                ? CryptProtectData(ref input, null, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
            if (!succeeded || output.Data == IntPtr.Zero || output.Length is <= 0 or > MaximumProtectedBytes)
            {
                return null;
            }

            var result = new byte[output.Length];
            Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            Release(input, local: false);
            Release(entropy, local: false);
            Release(output, local: true);
        }
    }

    private static DataBlob Allocate(byte[] bytes)
    {
        var data = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, data, bytes.Length);
        return new DataBlob { Length = bytes.Length, Data = data };
    }

    private static unsafe void Release(DataBlob blob, bool local)
    {
        if (blob.Data == IntPtr.Zero) { return; }
        if (blob.Length > 0)
        {
            CryptographicOperations.ZeroMemory(new Span<byte>((void*)blob.Data, blob.Length));
        }
        if (local) { _ = LocalFree(blob.Data); }
        else { Marshal.FreeHGlobal(blob.Data); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        internal int Length;
        internal IntPtr Data;
    }

    [LibraryImport("crypt32.dll", EntryPoint = "CryptProtectData", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(ref DataBlob input, string? description, ref DataBlob entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [LibraryImport("crypt32.dll", EntryPoint = "CryptUnprotectData", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(ref DataBlob input, IntPtr description, ref DataBlob entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr LocalFree(IntPtr memory);
}
