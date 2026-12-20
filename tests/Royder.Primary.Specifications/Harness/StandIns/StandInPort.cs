using System.Net;
using System.Net.Sockets;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   Reserves the loopback socket that a stand-in will listen on. Each kind of Rider takes
///   ports from a separate range, leaving room for its nine peers and the primary's public and remote-development ports.
/// </summary>
static class StandInPort
{
   static int _nextCluster = Environment.ProcessId;

   public static Socket ForDesktopRiders() => Bind(10000, 20000);
   public static Socket ForThePrivateRider() => Bind(30000, 40000);

   /// <summary>
   ///   A port that no stand-in takes and that is free now, which the primary takes as the base port of the private
   ///   Rider's backends: from a range of its own, so that a stand-in can't take it before the primary does, and below
   ///   Windows' dynamic ports, from 49152, which any process's outgoing connection can take before the primary does.
   ///   Give concurrent specifications separate ten-port ranges so one can occupy every backend port.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-10 the range reached 49999: on 2026-12-10 a run's port, 49870, was taken in between, the primary
   ///   waited for it until its deadline, and the specification found nothing listening there.
   ///   On 2026-12-20 an IPv6 listener on port 42050 allowed an IPv4 loopback socket but blocked the HTTP prefix.
   /// </remarks>
   public static int AFreeOneForTheBaseOfThePrivateRider()
   {
      const int first = 40000, ports = 10, clusters = (49152 - first) / ports;
      for(var attempt = 0; attempt < clusters; attempt++)
      {
         var basePort = first + Interlocked.Increment(ref _nextCluster) % clusters * ports;
         using var probe = new HttpListener();
         foreach(var port in Enumerable.Range(basePort, ports)) probe.Prefixes.Add($"http://127.0.0.1:{port}/");
         try
         {
            probe.Start();
            return basePort;
         }
         catch(HttpListenerException taken) when(taken.ErrorCode is 183 or 32 or 5) { } // A registration, socket or URL reservation.
      }
      throw new IOException("No ten-port range was available for the private Rider.");
   }

   static Socket Bind(int first, int pastLast)
   {
#pragma warning disable CA5394 //review: it picks where to start looking for a free port, so that runs side by side don't all try the same one first. Nothing secret depends on it.
      var firstTried = Random.Shared.Next(first, pastLast);
#pragma warning restore CA5394
      for(var offset = 0; offset < pastLast - first; offset++)
      {
         var port = first + (firstTried - first + offset) % (pastLast - first);
         var candidate = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
         try
         {
            candidate.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return candidate;
         }
         catch(SocketException ex) when(ex.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
         {
            candidate.Dispose(); // Another listener owns this port, or Windows excluded it from use.
         }
         catch
         {
            candidate.Dispose();
            throw;
         }
      }
      throw new IOException($"No stand-in port was available from {first} through {pastLast - 1}.");
   }
}
