using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using NetDuck.Models;

namespace NetDuck.Services;

internal static class ConnectionReader
{
    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const int TcpTableOwnerPidAll = 5;
    private const int UdpTableOwnerPid = 1;
    private const int ErrorInsufficientBuffer = 122;

    public static IReadOnlyList<ConnectionInfo> Read()
    {
        var connections = new List<ConnectionInfo>(256);
        connections.AddRange(ReadTable<Tcp4Row>(AfInet, TcpTableOwnerPidAll, true, ToConnection));
        connections.AddRange(ReadTable<Tcp6Row>(AfInet6, TcpTableOwnerPidAll, true, ToConnection));
        connections.AddRange(ReadTable<Udp4Row>(AfInet, UdpTableOwnerPid, false, ToConnection));
        connections.AddRange(ReadTable<Udp6Row>(AfInet6, UdpTableOwnerPid, false, ToConnection));
        return connections;
    }

    private static IReadOnlyList<ConnectionInfo> ReadTable<T>(
        int family,
        int tableClass,
        bool tcp,
        Func<T, ConnectionInfo> convert) where T : struct
    {
        var size = 0;
        var status = GetTable(tcp, IntPtr.Zero, ref size, family, tableClass);
        if (status != ErrorInsufficientBuffer)
        {
            throw new Win32Exception((int)status);
        }

        var table = Marshal.AllocHGlobal(size);
        try
        {
            status = GetTable(tcp, table, ref size, family, tableClass);
            if (status != 0)
            {
                throw new Win32Exception((int)status);
            }

            var count = Marshal.ReadInt32(table);
            var rowSize = Marshal.SizeOf<T>();
            var result = new List<ConnectionInfo>(count);
            for (var i = 0; i < count; i++)
            {
                var offset = sizeof(uint) + i * rowSize;
                var row = Marshal.PtrToStructure<T>(IntPtr.Add(table, offset));
                result.Add(convert(row));
            }

            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(table);
        }
    }

    private static uint GetTable(bool tcp, IntPtr table, ref int size, int family, int tableClass)
    {
        return tcp
            ? GetExtendedTcpTable(table, ref size, false, family, tableClass, 0)
            : GetExtendedUdpTable(table, ref size, false, family, tableClass, 0);
    }

    private static ConnectionInfo ToConnection(Tcp4Row row)
    {
        return new ConnectionInfo(
            "TCP",
            FormatEndPoint(BitConverter.GetBytes(row.LocalAddress), 0, row.LocalPort),
            FormatEndPoint(BitConverter.GetBytes(row.RemoteAddress), 0, row.RemotePort),
            TcpState(row.State),
            (int)row.ProcessId,
            string.Empty);
    }

    private static ConnectionInfo ToConnection(Tcp6Row row)
    {
        return new ConnectionInfo(
            "TCP",
            FormatEndPoint(row.LocalAddress, row.LocalScopeId, row.LocalPort),
            FormatEndPoint(row.RemoteAddress, row.RemoteScopeId, row.RemotePort),
            TcpState(row.State),
            (int)row.ProcessId,
            string.Empty);
    }

    private static ConnectionInfo ToConnection(Udp4Row row)
    {
        return new ConnectionInfo(
            "UDP",
            FormatEndPoint(BitConverter.GetBytes(row.LocalAddress), 0, row.LocalPort),
            "*:*",
            "LISTEN",
            (int)row.ProcessId,
            string.Empty);
    }

    private static ConnectionInfo ToConnection(Udp6Row row)
    {
        return new ConnectionInfo(
            "UDP",
            FormatEndPoint(row.LocalAddress, row.LocalScopeId, row.LocalPort),
            "*:*",
            "LISTEN",
            (int)row.ProcessId,
            string.Empty);
    }

    private static string FormatEndPoint(byte[] addressBytes, uint scopeId, uint rawPort)
    {
        var address = addressBytes.Length == 16 && scopeId != 0
            ? new IPAddress(addressBytes, scopeId)
            : new IPAddress(addressBytes);
        var port = ((int)(rawPort & 0xFF) << 8) | (int)((rawPort >> 8) & 0xFF);
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? $"[{address}]:{port}"
            : $"{address}:{port}";
    }

    private static string TcpState(uint state) => state switch
    {
        1 => "CLOSED",
        2 => "LISTEN",
        3 => "SYN-SENT",
        4 => "SYN-RCVD",
        5 => "ESTABLISHED",
        6 => "FIN-WAIT-1",
        7 => "FIN-WAIT-2",
        8 => "CLOSE-WAIT",
        9 => "CLOSING",
        10 => "LAST-ACK",
        11 => "TIME-WAIT",
        12 => "DELETE-TCB",
        _ => state.ToString()
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Tcp4Row
    {
        public uint State;
        public uint LocalAddress;
        public uint LocalPort;
        public uint RemoteAddress;
        public uint RemotePort;
        public uint ProcessId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Tcp6Row
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] LocalAddress;
        public uint LocalScopeId;
        public uint LocalPort;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] RemoteAddress;
        public uint RemoteScopeId;
        public uint RemotePort;
        public uint State;
        public uint ProcessId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Udp4Row
    {
        public uint LocalAddress;
        public uint LocalPort;
        public uint ProcessId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Udp6Row
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] LocalAddress;
        public uint LocalScopeId;
        public uint LocalPort;
        public uint ProcessId;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr table,
        ref int size,
        [MarshalAs(UnmanagedType.Bool)] bool order,
        int family,
        int tableClass,
        int reserved);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedUdpTable(
        IntPtr table,
        ref int size,
        [MarshalAs(UnmanagedType.Bool)] bool order,
        int family,
        int tableClass,
        int reserved);
}
