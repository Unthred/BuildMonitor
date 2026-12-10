using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BuildMonitor.Infrastructure.LocalBuild;

public readonly record struct TcpPortListener(int Port, int ProcessId);

public sealed record ListeningProcess(int ProcessId, string ProcessName, string? ExecutablePath);

/// <summary>
/// Local TCP ports in the LISTEN state and the process that owns each, read from the Windows TCP tables
/// (<c>GetExtendedTcpTable</c>, IPv4 and IPv6).
/// </summary>
public static class TcpListenerTable
{
    private const int AddressFamilyIPv4 = 2;
    private const int AddressFamilyIPv6 = 23;
    private const int TableOwnerPidListener = 3;
    private const uint NoError = 0;
    private const uint ErrorInsufficientBuffer = 122;
    private const int MaxReadAttempts = 3;

    // MIB_TCPROW_OWNER_PID: state, local address, local port, remote address, remote port, owning PID (DWORD each).
    private static readonly RowLayout IPv4Row = new(Size: 24, LocalPortOffset: 8, OwningPidOffset: 20);

    // MIB_TCP6ROW_OWNER_PID: local address[16], scope, local port, remote address[16], scope, port, state, PID.
    private static readonly RowLayout IPv6Row = new(Size: 56, LocalPortOffset: 20, OwningPidOffset: 52);

    /// <exception cref="Win32Exception">The TCP table could not be read.</exception>
    public static IReadOnlyList<TcpPortListener> GetListeners()
    {
        var listeners = new List<TcpPortListener>();
        ReadTable(AddressFamilyIPv4, IPv4Row, listeners);
        ReadTable(AddressFamilyIPv6, IPv6Row, listeners);
        return listeners;
    }

    /// <summary>Name and executable path of a process, or null when it has exited. Path is null without access.</summary>
    public static ListeningProcess? DescribeOwner(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            string? path;
            try
            {
                path = process.MainModule?.FileName;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                // Elevated or another user's process: the name is still useful without the path.
                path = null;
            }

            return new ListeningProcess(processId, process.ProcessName, path);
        }
        catch (ArgumentException)
        {
            // The process exited between reading the table and describing it.
            return null;
        }
    }

    private static void ReadTable(int addressFamily, RowLayout row, List<TcpPortListener> into)
    {
        var size = 0;
        for (var attempt = 0; attempt < MaxReadAttempts; attempt++)
        {
            var result = GetExtendedTcpTable(IntPtr.Zero, ref size, false, addressFamily, TableOwnerPidListener, 0);
            if (result != ErrorInsufficientBuffer && result != NoError)
            {
                throw new Win32Exception((int)result);
            }

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                result = GetExtendedTcpTable(buffer, ref size, false, addressFamily, TableOwnerPidListener, 0);
                if (result == ErrorInsufficientBuffer)
                {
                    // The table grew between the size query and the read; ask again.
                    continue;
                }

                if (result != NoError)
                {
                    throw new Win32Exception((int)result);
                }

                var count = Marshal.ReadInt32(buffer);
                for (var i = 0; i < count; i++)
                {
                    var rowStart = buffer + sizeof(int) + (i * row.Size);
                    var networkOrderPort = Marshal.ReadInt32(rowStart, row.LocalPortOffset);
                    var port = ((networkOrderPort & 0xFF) << 8) | ((networkOrderPort >> 8) & 0xFF);
                    into.Add(new TcpPortListener(port, Marshal.ReadInt32(rowStart, row.OwningPidOffset)));
                }

                return;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        throw new Win32Exception((int)ErrorInsufficientBuffer);
    }

    private readonly record struct RowLayout(int Size, int LocalPortOffset, int OwningPidOffset);

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(
        IntPtr tcpTable,
        ref int size,
        bool order,
        int addressFamily,
        int tableClass,
        uint reserved);
}
