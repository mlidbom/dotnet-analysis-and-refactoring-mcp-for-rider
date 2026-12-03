using System.Net;
using System.Net.Sockets;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   The loopback ports the stand-ins listen on: free now, and as the primary's settings require, each with the nine
///   above it, which a Rider's cluster of backends takes in turn, below 65536, and apart from the other's ten and from
///   the settings' public and remote-development ports.
/// </summary>
static class StandInPorts
{
   public const int ThePublicPort = 23751;
   public const int TheRemoteDevelopmentPort = 24931;

   public static (int DesktopRiders, int PrivateRidersBackend) Choose()
   {
      while(true)
      {
         int desktop = Free(), backend = Free();
         var taken = TenFrom(desktop).Concat(TenFrom(backend)).Append(ThePublicPort).Append(TheRemoteDevelopmentPort).ToArray();
         if(taken.All(it => it <= 65535) && taken.Distinct().Count() == taken.Length) return (desktop, backend);
      }
   }

   static IEnumerable<int> TenFrom(int port) => Enumerable.Range(port, 10);

   static int Free()
   {
      var probe = new TcpListener(IPAddress.Loopback, 0);
      probe.Start();
      try { return ((IPEndPoint)probe.LocalEndpoint).Port; }
      finally { probe.Stop(); }
   }
}
