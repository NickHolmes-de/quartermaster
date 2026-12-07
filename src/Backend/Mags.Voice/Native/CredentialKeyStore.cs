using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Mags.Voice.Keys;

namespace Mags.Voice.Native;

/// <summary>
/// The API keys in Windows' Credential Manager (DATA-15): each a generic credential named
/// <see cref="ApiKeys.Target"/>, persisted on this PC alone (<c>CRED_PERSIST_LOCAL_MACHINE</c>), so that a roaming
/// profile does not carry it. The key is the credential's blob, as UTF-8. The calls are source-generated with
/// <c>LibraryImport</c>, which is AOT-clean. A key is read from the credential's own memory and written from the stack,
/// zeroed once used, so that no managed buffer ever holds its bytes.
/// </summary>
/// <param name="name">The name the credentials' names start with: the app's, or the old one when its keys are moved.</param>
public sealed partial class CredentialKeyStore(string name = ApiKeys.Name) : IKeyStore
{
    private const uint CredTypeGeneric = 1;
    private const uint CredPersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    // CREDENTIALW on x64: the blob's size at 32 and its pointer at 40.
    private const int BlobSizeOffset = 32;
    private const int BlobOffset = 40;

    /// <summary>The longest key written from the stack, in UTF-8 bytes; every service's key is far shorter.</summary>
    private const int LongestStackKey = 1024;

    public bool Has(string service)
    {
        if (!CredRead(ApiKeys.Target(service, name), CredTypeGeneric, 0, out var credential))
        {
            return NotFound("CredReadW");
        }

        CredFree(credential);
        return true;
    }

    public string? Read(string service)
    {
        if (!CredRead(ApiKeys.Target(service, name), CredTypeGeneric, 0, out var credential))
        {
            // Throws for any failure but the credential not being there.
            _ = NotFound("CredReadW");
            return null;
        }

        try
        {
            // Decoded from the credential's own memory, which CredFree releases, so that no managed copy of the key's
            // bytes is made.
            return Decode(Marshal.ReadIntPtr(credential, BlobOffset), Marshal.ReadInt32(credential, BlobSizeOffset));
        }
        finally
        {
            CredFree(credential);
        }
    }

    private static unsafe string Decode(nint blob, int size) =>
        blob == 0 || size <= 0 ? string.Empty : Encoding.UTF8.GetString(new ReadOnlySpan<byte>((void*)blob, size));

    public unsafe void Write(string service, ReadOnlySpan<char> key)
    {
        // On the stack, fixed for the call, and zeroed after, so that the key's bytes are never on the heap.
        var length = Encoding.UTF8.GetByteCount(key);
        Span<byte> bytes = length <= LongestStackKey ? stackalloc byte[length] : new byte[length];
        var target = Marshal.StringToHGlobalUni(ApiKeys.Target(service, name));
        try
        {
            Encoding.UTF8.GetBytes(key, bytes);
            fixed (byte* blob = bytes)
            {
                var credential = new Credential
                {
                    Type = CredTypeGeneric,
                    TargetName = target,
                    CredentialBlobSize = (uint)bytes.Length,
                    CredentialBlob = (nint)blob,
                    Persist = CredPersistLocalMachine,
                };
                if (!CredWrite(in credential, 0))
                {
                    throw new KeyStoreException("CredWriteW", Marshal.GetLastPInvokeError());
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            Marshal.FreeHGlobal(target);
        }
    }

    public bool Remove(string service) =>
        CredDelete(ApiKeys.Target(service, name), CredTypeGeneric, 0) || NotFound("CredDeleteW");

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
