using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Abbrevo.Win;

/// <summary>Windows DPAPI, scoped to the current user. No keys to manage; data is unreadable by other accounts.</summary>
internal static class Dpapi
{
    private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

    public static byte[] Protect(byte[] data) => Run(data, protect: true);
    public static byte[] Unprotect(byte[] data) => Run(data, protect: false);

    private static byte[] Run(byte[] data, bool protect)
    {
        var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var input = new Native.DATA_BLOB { cbData = data.Length, pbData = handle.AddrOfPinnedObject() };
            bool ok = protect
                ? Native.CryptProtectData(ref input, AppInfo.Name, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out var output)
                : Native.CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out output);
            if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally { Native.LocalFree(output.pbData); }
        }
        finally { handle.Free(); }
    }
}
