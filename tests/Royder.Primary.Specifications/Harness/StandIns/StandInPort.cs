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

   static Socket Bind(int first, int pastLast)
   {
      var firstTried = Random.Shared.Next(first, pastLast);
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
