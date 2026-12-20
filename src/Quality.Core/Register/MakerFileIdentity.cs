using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Quality.Core.Register;

// Compare the files actually opened, including hard links. The numeric identities
// stay in process and never enter the matrix or a response.
internal readonly record struct MakerFileIdentity(ulong Device, ulong File)
{
    [StructLayout(LayoutKind.Explicit, Size=256)]
    private struct Statx
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(136)] public uint Major;
        [FieldOffset(140)] public uint Minor;
    }
    [DllImport("libc", EntryPoint="statx")]
    private static extern int Stat(SafeFileHandle fd, string path, int flags, uint mask, out Statx result);

    [StructLayout(LayoutKind.Explicit, Size=52)]
    private struct FileInfoWindows
    {
        [FieldOffset(28)] public uint Volume;
        [FieldOffset(44)] public uint High;
        [FieldOffset(48)] public uint Low;
    }
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoWindows info);

    public static MakerFileIdentity? Read(SafeFileHandle file)
    {
        if (OperatingSystem.IsLinux())
        {
            const int EmptyPath = 0x1000;
            const uint Inode = 0x100;
            try
            {
                if (Stat(file,"",EmptyPath,Inode,out var s)==0 && (s.Mask & Inode)!=0)
                    return new(((ulong)s.Major << 32) | s.Minor,s.Inode);
            }
            catch (EntryPointNotFoundException) { }
        }
        if (OperatingSystem.IsWindows() && GetFileInformationByHandle(file,out var w))
            return new(w.Volume, ((ulong)w.High << 32) | w.Low);
        return null;
    }
}
