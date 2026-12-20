using Microsoft.Extensions.Logging.Abstractions;
using Royder.Primary.Hosting;
using Royder.Primary.Transport;
using Royder.Primary.Worktrees;
using Compze.Threading.Tasks;

namespace Royder.Primary;

/// <summary>Produces the cold tool catalog from the staged host and tools before enabling the public listener.</summary>
static class PrepareCatalog
{
   public static async Task Run(PrimarySettings settings, HttpClient http, string solution, CancellationToken cancel)
   {
      solution = Path.GetFullPath(solution);
      var tree = RegisteredWorktree.Find(solution, settings.Trusted) ?? throw new ArgumentException("Use a configured main checkout or one of its linked worktrees.");
      await tree.SolutionFor([], solution, cancel).caf();
      using var owner = WorktreeJournal.OwnProfile(settings.Rider.ProfileDirectory);
      var desktop = (await new OrdinaryRiders(http, settings).Solutions(cancel).caf())
         .FirstOrDefault(it => RegisteredWorktree.SamePath(it.WorkTree, tree.Root));
      if(desktop?.DesktopRiders is { } desktopRiders)
      {
         await ToolCatalog.Capture(desktopRiders, settings.Rider.ToolsBuild, settings.CatalogFile, cancel).caf();
         return;
      }
      var journal = new WorktreeJournal(settings.Rider.ProfileDirectory);
      var host = new SharedRiderHost(settings.Rider, http);
      // Held as the primary that serves holds it, so that the solution's backend is a peer, serving it at a port of its own.
      using var basePort = new PrivateRiderBasePort(settings.Rider, NullLogger<PrivateRiderBasePort>.Instance);
      await journal.Recover(host, settings, cancel).caf();
      try
      {
         await basePort.Held(TellWhatItWaitsFor, cancel).caf();
         if(basePort.GetBackendPortError() is { } error) throw new InvalidOperationException(error);
         journal.Opening(tree, solution);
         await ToolCatalog.Capture(await host.OpenAsync(tree, solution, TellWhatItWaitsFor, cancel).caf(), settings.Rider.ToolsBuild, settings.CatalogFile, cancel).caf();
      }
      finally
      {
         await journal.Recover(host, settings, CancellationToken.None).caf();
      }

      static void TellWhatItWaitsFor(string waitingFor) => Console.Error.WriteLine($"Waiting for {waitingFor}.");
   }
}
