using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DeskWidgets.Tools;

/// <summary>Windows DPAPI: yerel kullanıcı hesabına bağlı koruma, hiçbir ağ veya anahtar dosyası yok.</summary>
internal static class ClipboardProtection
{
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Length; public IntPtr Data; }
    internal static byte[] Protect(byte[] value) => Transform(value, true);
    internal static byte[] Unprotect(byte[] value) => Transform(value, false);
    private static byte[] Transform(byte[] value, bool protect)
    {
        var input = new Blob { Length = value.Length, Data = Marshal.AllocHGlobal(value.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(value, 0, input.Data, value.Length);
            bool ok = protect ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (output.Length is < 0 or > ClipboardPinStore.MaximumFileBytes) throw new InvalidDataException(L.T("Pano dosyası çok büyük."));
            var bytes = new byte[output.Length]; Marshal.Copy(output.Data, bytes, 0, bytes.Length); return bytes;
        }
        finally
        {
            Clear(input.Data, input.Length); Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero) { Clear(output.Data, output.Length); LocalFree(output.Data); }
        }
    }
    private static void Clear(IntPtr pointer, int length)
    {
        var zero = new byte[4096]; for (int offset = 0; offset < length; offset += zero.Length) Marshal.Copy(zero, 0, pointer + offset, Math.Min(zero.Length, length - offset));
    }
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
}
