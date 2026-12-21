using System.Net;
using System.Net.Sockets;
using Compze.Must;
using Compze.SystemBX;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.BasePort;

/// <summary>Another service holds eight HTTP prefixes and has bound the last socket without listening.</summary>
public class When_every_backend_port_is_taken : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      using var otherService = new HttpListener();
      foreach(var port in Enumerable.Range(PrivateRider.BasePort + 1, 8))
         otherService.Prefixes.Add($"http://127.0.0.1:{port}/");
      otherService.Start();
      using var last = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
      last.ExclusiveAddressUse = true;
      last.Bind(new IPEndPoint(IPAddress.Loopback, PrivateRider.BasePort + 9));
      _answer = await CallNamingAFileIn(Repositories.Named).WaitAsync(TimeSpan.FromSeconds(5));
   }

   [XF] public void the_rejection_identifies_the_backend_ports() =>
      _answer.Must().Satisfy(it => it.IsError && it.Text.ContainsOrdinal($"{PrivateRider.BasePort + 1}-{PrivateRider.BasePort + 9}"));

   [XF] public void the_private_Rider_never_starts() => PrivateRider.Opened.Must().BeEmpty();

   public class once_the_ports_are_free : When_every_backend_port_is_taken
   {
      ToolAnswer _retry = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         _retry = await CallNamingAFileIn(Repositories.Named);
      }

      [XF] public void a_retry_succeeds() => _retry.IsError.Must().BeFalse();
   }
}
