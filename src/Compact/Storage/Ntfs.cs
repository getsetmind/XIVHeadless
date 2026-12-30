using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace XIVHeadless.Compact;

internal static class Ntfs
{
    const uint SetSparse = 0x900C4;
    const uint SetCompression = 0x9C040;

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle file, uint code,
        IntPtr input, uint inputSize, IntPtr output, uint outputSize, out uint written, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle file, uint code,
        ref ushort input, uint inputSize, IntPtr output, uint outputSize, out uint written, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern uint GetCompressedFileSizeW(string path, out uint high);

    [StructLayout(LayoutKind.Sequential)]
    struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Modified;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation info);

    public static void EnsureIndependent(FileStream file)
    {
        if (!GetFileInformationByHandle(file.SafeFileHandle, out var info))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        if (info.Links != 1) throw new IOException($"Expected a private file without hard links: {file.Name}");
    }

    // Only the newly created output file gets these attributes. Compression
    // also recovers unused space in partially occupied NTFS compression units.
    public static void Prepare(FileStream file)
    {
        ushort format = 1; // COMPRESSION_FORMAT_DEFAULT
        if (!DeviceIoControl(file.SafeFileHandle, SetSparse, 0, 0, 0, 0, out _, 0))
            throw new IOException("The destination must support sparse files.", new System.ComponentModel.Win32Exception());
        if (!DeviceIoControl(file.SafeFileHandle, SetCompression, ref format, sizeof(ushort), 0, 0, out _, 0))
            throw new IOException("The destination must support NTFS compression.", new System.ComponentModel.Win32Exception());
    }

    public static long Allocation(string path)
    {
        uint low = GetCompressedFileSizeW(path, out var high);
        if (low == uint.MaxValue && Marshal.GetLastPInvokeError() != 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        return ((long)high << 32) | low;
    }
}
