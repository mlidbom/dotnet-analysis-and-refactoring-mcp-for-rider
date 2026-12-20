using Compze.SystemCE;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Plugin;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentTools;

/// <summary>
///   The <c>sandbox start</c> command: starts the sandbox Rider within this checkout's <see cref="SandboxExperiment"/>,
///   which it begins unless one holds the sandbox turn already.
/// </summary>
static class SandboxStartCommand
{
   /// <summary>
   ///   Starts the sandbox, opening the solution that the <paramref name="options"/> name, if they name one; with
   ///   <c>--for</c>, in an experiment of that length, if it begins one. Returns whether it understood the options.
   /// </summary>
   /// <remarks>
   ///   A sandbox with no plugin installed gets the working tree's build first, as <c>sandbox install</c> gives it. The
   ///   sandbox Riders' folders are in the temporary folder of whoever starts them, an aigent's own since 2026-12-08, so
   ///   an aigent's first start finds none. Until then the start opened the solution in a Rider with no Royder, and said
   ///   nothing of it: only <c>sandbox status</c> did.
   /// </remarks>
   public static bool Run(SandboxRider sandbox, RiderInstallation rider, IReadOnlyList<string> options)
   {
      string? solution = null;
      TimeSpan? length = null;
      for(var at = 0; at < options.Count; at++)
      {
         switch(options[at])
         {
            case "--for" when at + 1 < options.Count && Durations.Of(options[++at]) is {} given:
               length = given;
               break;
            case var option when solution is null && !option.StartsWithOrdinal("--"):
               solution = Path.GetFullPath(option);
               break;
            default:
               return false;
         }
      }

      var firstBuild = sandbox.HasThePluginInstalled ? null : PluginBuild.FromTheWorkingTree(rider);
      if(SandboxExperiment.OfThisCheckout() is {} experiment)
         Console.WriteLine($"Within {experiment}" + (length is null ? "." : ": --for gives the length of a new experiment only, and `sandbox stop` ends this one."));
      else
         Console.WriteLine($"Began {SandboxExperiment.Begin(length ?? SandboxExperiment.UsualLength, SandboxTurnKeeper.Start)}. Then it stops the sandbox Riders, "
                         + "unless `sandbox stop` ends it sooner. Meanwhile other checkouts' runs of the specifications, and their commands, wait for it.");

      if(!sandbox.HasThePluginInstalled)
      {
         Console.WriteLine("The sandbox has no plugin installed, as in a temporary folder it hasn't run in: installing the working tree's build.");
         sandbox.Install(firstBuild ?? throw new InvalidOperationException("The sandbox plugin disappeared while waiting for the turn. Run sandbox start again."));
      }

      sandbox.Start(solution);
      return true;
   }
}
