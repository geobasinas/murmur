using System.Runtime.InteropServices;
using System.Text;

namespace Murmur.Core;

public static class CredentialStore
{
    const string Target = "Murmur/WorkerSecret";

    public static string? Get()
    {
        if (!Native.CredReadW(Target, Native.CRED_TYPE_GENERIC, 0, out var ptr) || ptr == IntPtr.Zero)
            return null;
        try
        {
            var cred = Marshal.PtrToStructure<Native.CREDENTIALW>(ptr);
            if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0)
                return null;
            return Marshal.PtrToStringUni(cred.CredentialBlob, (int)cred.CredentialBlobSize / 2);
        }
        finally { Native.CredFree(ptr); }
    }

    public static void Set(string? secret)
    {
        if (string.IsNullOrEmpty(secret))
        {
            Native.CredDeleteW(Target, Native.CRED_TYPE_GENERIC, 0);
            return;
        }
        var bytes = Encoding.Unicode.GetBytes(secret);
        var blob = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, blob, bytes.Length);
        var cred = new Native.CREDENTIALW
        {
            Type = Native.CRED_TYPE_GENERIC,
            TargetName = Target,
            CredentialBlobSize = (uint)bytes.Length,
            CredentialBlob = blob,
            Persist = Native.CRED_PERSIST_LOCAL_MACHINE,
            UserName = "murmur",
        };
        try
        {
            if (!Native.CredWriteW(ref cred, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { Marshal.FreeHGlobal(blob); }
    }
}
