using System.Net;
using System.Net.Sockets;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   Reserves the loopback socket that a stand-in will listen on. Each kind of Rider takes
///   ports from a separate range, leaving room for its nine peers and the primary's public and remote-development ports.
/// </summary>
static class StandInPort
{
   public static Socket ForDesktopRiders() => Bind(10000, 20000);
   public static Socket ForThePrivateRider() => Bind(30000, 40000);

   /// <summary>
   ///   A port that no stand-in takes and that is free now, which the primary takes as the base port of the private
   ///   Rider's backends: from a range of its own, so that a stand-in can't take it before the primary does, and below
   ///   Windows' dynamic ports, from 49152, which any process's outgoing connection can take before the primary does.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-10 the range reached 49999: on 2026-12-10 a run's port, 49870, was taken in between, the primary
   ///   waited for it until its deadline, and the specification found nothing listening there.
   /// </remarks>
   public static int AFreeOneForTheBaseOfThePrivateRider()
   {
      using var free = Bind(40000, 49152);
      return ((IPEndPoint)free.LocalEndPoint!).Port;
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
