// Windows-only workaround for a Unity filesystem-clock collision on some
// volumes. Only the named editor's exact Temp/FSTimeGet-* file is touched.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class UnityProbeTime
{
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool DuplicateHandle(IntPtr src, IntPtr h, IntPtr dst, out IntPtr copy, uint access, bool inherit, uint options);
    [DllImport("kernel32.dll")] static extern uint GetFileType(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetFinalPathNameByHandle(IntPtr h, StringBuilder s, uint n, uint flags);
    [DllImport("kernel32.dll")] static extern bool SetFileTime(IntPtr h, IntPtr created, IntPtr accessed, ref long written);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    public static bool Refresh(int pid, string probe, string log)
    {
        const int size = 16777216;
        IntPtr buf = Marshal.AllocHGlobal(size), process = IntPtr.Zero;
        try
        {
            if (NtQuerySystemInformation(64, buf, size, out _) < 0) return false;
            process = OpenProcess(0x40, false, pid);
            if (process == IntPtr.Zero) return false;
            long count = Marshal.ReadInt64(buf);
            for (long i = 0; i < count; i++)
            {
                int offset = (int)(16 + i * 40);
                if (Marshal.ReadInt64(buf, offset + 8) != pid) continue;
                if (!DuplicateHandle(process, new IntPtr(Marshal.ReadInt64(buf, offset + 16)), GetCurrentProcess(), out IntPtr handle, 0, false, 2)) continue;
                try
                {
                    if (GetFileType(handle) != 1) continue;
                    var path = new StringBuilder(4096);
                    if (GetFinalPathNameByHandle(handle, path, 4096, 0) == 0 ||
                        !path.ToString().Equals(@"\\?\" + Path.GetFullPath(probe), StringComparison.OrdinalIgnoreCase)) continue;
                    long initial = File.Exists(log) ? new FileInfo(log).Length : 0;
                    for (int j = 0; j < 50; j++)
                    {
                        long now = DateTime.UtcNow.ToFileTimeUtc();
                        if (!SetFileTime(handle, IntPtr.Zero, IntPtr.Zero, ref now)) return false;
                        if (File.Exists(log) && new FileInfo(log).Length != initial) return true;
                        Thread.Sleep(100);
                    }
                    return false;
                }
                finally { CloseHandle(handle); }
            }
            return false;
        }
        finally { if (process != IntPtr.Zero) CloseHandle(process); Marshal.FreeHGlobal(buf); }
    }
}
