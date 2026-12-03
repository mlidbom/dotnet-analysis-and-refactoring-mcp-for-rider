using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Royder.Primary.Hosting.Launcher;

/// <summary>
///   Windows' table of IPv4 TCP connections and listeners, each with the process that owns it, read with
///   <c>GetExtendedTcpTable</c>. The launcher checks with it that a port or a connection is the private Rider's.
/// </summary>
/// <remarks>
///   <para>
///     Instead of <c>Get-NetTCPConnection</c>, whose CIM provider answered with no connection at all on 2026-12-03, with
///     2,000 connections open and 1,500 in TIME_WAIT, while netstat listed them: every private Rider open, status and
///     start failed. It also leaves out a listener whose process has ended, as after the primary's hand-over.
///   </para>
///   <para>
///     The table changes between the call that sizes the buffer and the one that fills it: the call is repeated with
///     the size it asks for until the table fits.
///   </para>
/// </remarks>
public static class TcpTable
{
   /// <summary>One row of the table: a connection, or a listener, whose remote end is then 0.0.0.0:0.</summary>
   public sealed record Row(IPEndPoint Local, IPEndPoint Remote, TcpState State, int OwningProcess);

   const int IPv4 = 2;
   const int AllWithTheirOwningProcesses = 5; // TCP_TABLE_OWNER_PID_ALL
   const uint NoError = 0;
   const uint InsufficientBuffer = 122;

   [DllImport("iphlpapi.dll", SetLastError = false)]
   static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sorted, int addressFamily, int tableClass, uint reserved);

   [StructLayout(LayoutKind.Sequential)]
   struct MibTcpRowOwnerPid
   {
      public uint State;
      public uint LocalAddress;
      public uint LocalPort;
      public uint RemoteAddress;
      public uint RemotePort;
      public uint OwningPid;
   }

   /// <summary>Every row of the table now.</summary>
   public static IReadOnlyList<Row> Rows()
   {
      var size = 0;
      var result = GetExtendedTcpTable(IntPtr.Zero, ref size, false, IPv4, AllWithTheirOwningProcesses, 0);
      while(true)
      {
         if(result != InsufficientBuffer && result != NoError) throw new Win32Exception((int)result, "GetExtendedTcpTable failed.");
         var buffer = Marshal.AllocHGlobal(size);
         try
         {
            result = GetExtendedTcpTable(buffer, ref size, false, IPv4, AllWithTheirOwningProcesses, 0);
            if(result == NoError) return RowsIn(buffer);
         }
         finally { Marshal.FreeHGlobal(buffer); }
      }
   }

   /// <summary>The processes that listen on <paramref name="port"/>.</summary>
   public static IReadOnlyList<int> ListenersOn(int port)
   {
      var listeners = new List<int>();
      foreach(var row in Rows())
         if(row.State == TcpState.Listen && row.Local.Port == port)
            listeners.Add(row.OwningProcess);
      return listeners;
   }

   /// <summary>
   ///   The process that owns the established loopback connection from <paramref name="remotePort"/> to
   ///   <paramref name="localPort"/>, as seen from its <paramref name="localPort"/> end: null when there is none.
   /// </summary>
   public static int? OwnerOfTheConnection(int localPort, int remotePort)
   {
      foreach(var row in Rows())
         if(row.State == TcpState.Established && row.Local.Port == localPort && row.Remote.Port == remotePort
            && IPAddress.IsLoopback(row.Local.Address) && IPAddress.IsLoopback(row.Remote.Address))
            return row.OwningProcess;
      return null;
   }

   static IReadOnlyList<Row> RowsIn(IntPtr buffer)
   {
      var count = Marshal.ReadInt32(buffer);
      var rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();
      var rows = new List<Row>(count);
      for(var index = 0; index < count; index++)
      {
         var row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(buffer + 4 + index * rowSize);
         rows.Add(new Row(EndPoint(row.LocalAddress, row.LocalPort), EndPoint(row.RemoteAddress, row.RemotePort), (TcpState)row.State, (int)row.OwningPid));
      }
      return rows;
   }

   /// <summary>The table holds a port in network byte order in the low 16 bits.</summary>
   static IPEndPoint EndPoint(uint address, uint port) => new(new IPAddress(address), (int)(((port & 0xFF) << 8) | ((port >> 8) & 0xFF)));
}
