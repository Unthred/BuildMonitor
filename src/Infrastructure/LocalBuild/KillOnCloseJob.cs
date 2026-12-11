using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace BuildMonitor.Infrastructure.LocalBuild;

/// <summary>
/// A Windows job object that ends every process in it when its last handle closes. BuildMonitor holds one for
/// its lifetime (<see cref="Hosts"/>), so when the tray exits or crashes Windows ends the run hosts with it,
/// and none is left holding a port. Child processes started after a process joins (dotnet run → the app) join too.
/// </summary>
public sealed class KillOnCloseJob : IDisposable
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint LimitKillOnJobClose = 0x2000;

    private static readonly Lazy<KillOnCloseJob?> SharedForHosts = new(CreateForHosts);

    private readonly SafeJobHandle handle;

    private KillOnCloseJob(SafeJobHandle handle) => this.handle = handle;

    /// <summary>The job run hosts join; null when Windows would not create it (hosts then run as before).</summary>
    public static KillOnCloseJob? Hosts => SharedForHosts.Value;

    /// <exception cref="Win32Exception">The job could not be created or configured.</exception>
    public static KillOnCloseJob Create()
    {
        var handle = CreateJobObject(IntPtr.Zero, null);
        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var limits = new ExtendedLimitInformation
        {
            BasicLimitInformation = new BasicLimitInformation { LimitFlags = LimitKillOnJobClose }
        };
        if (!SetInformationJobObject(
                handle,
                JobObjectExtendedLimitInformation,
                ref limits,
                (uint)Marshal.SizeOf<ExtendedLimitInformation>()))
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error);
        }

        return new KillOnCloseJob(handle);
    }

    /// <summary>Adds a started process; false (with the reason logged) when Windows refuses.</summary>
    public bool TryAdd(Process process)
    {
        try
        {
            if (AssignProcessToJobObject(handle, process.Handle))
            {
                return true;
            }

            Debug.WriteLine(
                $"Could not tie PID {process.Id} to BuildMonitor's lifetime: " +
                new Win32Exception(Marshal.GetLastWin32Error()).Message);
            return false;
        }
        catch (InvalidOperationException ex)
        {
            // The process already exited and released its handle; nothing is left to tie.
            Debug.WriteLine($"Could not tie host process to BuildMonitor's lifetime: {ex.Message}");
            return false;
        }
    }

    public void Dispose() => handle.Dispose();

    private static KillOnCloseJob? CreateForHosts()
    {
        try
        {
            return Create();
        }
        catch (Win32Exception ex)
        {
            Debug.WriteLine($"Host job object unavailable; hosts will not end with BuildMonitor: {ex.Message}");
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimitInformation
    {
        public BasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    private sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeJobHandle()
            : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeJobHandle CreateJobObject(IntPtr jobAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(
        SafeJobHandle job,
        int infoClass,
        ref ExtendedLimitInformation info,
        uint infoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeJobHandle job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
