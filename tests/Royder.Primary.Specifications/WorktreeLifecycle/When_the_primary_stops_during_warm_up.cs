using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;
using Royder.Primary.Specifications.Harness.StandIns;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

public class When_the_primary_stops_during_warm_up : APrimaryWithStandInRiders
{
   StandInPrivateRider.Closing[]? _closedAtTheFirstStop;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      PrivateRider.OnStopping = () => _closedAtTheFirstStop ??= PrivateRider.Closed;
      PrivateRider.WhileOpening = async cancellation =>
      {
         try { await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); }
         finally { await Task.Delay(200, CancellationToken.None); } // The Rider command takes time to exit after cancellation.
      };
      var opening = CallNamingAFileIn(Repositories.Named);
      try
      {
         await Until(() => PrivateRider.Opened.Length > 0, "the private Rider to start its open command");
      }
      finally
      {
         await StopThePrimary();
         await opening;
      }
   }

   [XF] public void the_cancelled_warm_up_closes_its_project_before_shutdown_stops_the_private_Rider() =>
      _closedAtTheFirstStop!.Must().SequenceEqual([new(GitRepositories.SolutionOf(Repositories.Named), Discarded: false)]);
}
