using System.Runtime.InteropServices;
using System.Text;
using Quartermaster.Voice.Keys;

namespace Quartermaster.Voice.Native;

/// <summary>
/// The API keys in Windows' Credential Manager (DATA-15): each a generic credential named
/// <see cref="ApiKeys.Target"/>, persisted on this PC alone (<c>CRED_PERSIST_LOCAL_MACHINE</c>), so that a roaming
/// profile does not carry it. The key is the credential's blob, as UTF-8. The calls are source-generated with
/// <c>LibraryImport</c>, which is AOT-clean, and every buffer that held a key's bytes is cleared once used.
/// </summary>
public sealed partial class CredentialKeyStore : IKeyStore
{
    private const uint CredTypeGeneric = 1;
    private const uint CredPersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    // CREDENTIALW on x64: the blob's size at 32 and its pointer at 40.
    private const int BlobSizeOffset = 32;
    private const int BlobOffset = 40;

    public bool Has(string service)
    {
        if (!CredRead(ApiKeys.Target(service), CredTypeGeneric, 0, out var credential))
        {
            return NotFound("CredReadW");
        }

        CredFree(credential);
        return true;
    }

    public string? Read(string service)
    {
        if (!CredRead(ApiKeys.Target(service), CredTypeGeneric, 0, out var credential))
        {
            // Throws for any failure but the credential not being there.
            _ = NotFound("CredReadW");
            return null;
        }

        var bytes = new byte[Marshal.ReadInt32(credential, BlobSizeOffset)];
        try
        {
            Marshal.Copy(Marshal.ReadIntPtr(credential, BlobOffset), bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            Array.Clear(bytes);
            CredFree(credential);
        }
    }

    public void Write(string service, ReadOnlySpan<char> key)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(key)];
        var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        var target = Marshal.StringToHGlobalUni(ApiKeys.Target(service));
        try
        {
            Encoding.UTF8.GetBytes(key, bytes);
            var credential = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = target,
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = pinned.AddrOfPinnedObject(),
                Persist = CredPersistLocalMachine,
            };
            if (!CredWrite(in credential, 0))
            {
                throw new KeyStoreException("CredWriteW", Marshal.GetLastPInvokeError());
            }
        }
        finally
        {
            Array.Clear(bytes);
            pinned.Free();
            Marshal.FreeHGlobal(target);
        }
    }

    public bool Remove(string service) =>
        CredDelete(ApiKeys.Target(service), CredTypeGeneric, 0) || NotFound("CredDeleteW");

    /// <summary>False for a credential that is not there; throws for any other failure.</summary>
    private static bool NotFound(string call)
    {
        var error = Marshal.GetLastPInvokeError();
        return error == ErrorNotFound ? false : throw new KeyStoreException(call, error);
    }

    /// <summary><c>CREDENTIALW</c>, 80 bytes on x64; the strings and the blob are pointers.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public nint TargetName;
        public nint Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public nint CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public nint Attributes;
        public nint TargetAlias;
        public nint UserName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredRead(string target, uint type, uint flags, out nint credential);

    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredWrite(in Credential credential, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredDelete(string target, uint type, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredFree")]
    private static partial void CredFree(nint buffer);
}
