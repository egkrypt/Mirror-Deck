using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MirrorDeck.Platform.Windows;

// One non-inheritable handle retained until process exit. Never adopt pre-existing
// adb servers or programs opened through the user's shell.
public static class ChildJob
{
    private static readonly Lazy<SafeFileHandle> Job = new(Create);

    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint MinWorkingSet, MaxWorkingSet;
        public uint MaxProcesses;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(nint attributes, nint name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref Limits limits, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    private static SafeFileHandle Create()
    {
        var handle = CreateJobObjectW(0, 0);
        var limits = new Limits { Flags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (handle.IsInvalid || !SetInformationJobObject(handle, 9, ref limits, Marshal.SizeOf<Limits>()))
        {
            int code = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(code);
        }
        return handle;
    }

    public static bool Start(Process child)
    {
        var job = Job.Value;
        if (!child.Start()) return false;
        if (!AssignProcessToJobObject(job, child.SafeHandle))
        {
            int code = Marshal.GetLastWin32Error();
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                throw new Win32Exception(code);
            }
        }
        return true;
    }

    public static Process Start(ProcessStartInfo options)
    {
        var process = new Process { StartInfo = options };
        try { return Start(process) ? process : throw new IOException(); }
        catch { process.Dispose(); throw; }
    }
}
