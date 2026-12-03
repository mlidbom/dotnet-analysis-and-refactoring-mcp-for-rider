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
   public static bool Run(SandboxRider sandbox, IReadOnlyList<string> options)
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
            case var option when solution is null && !option.StartsWith("--"):
               solution = Path.GetFullPath(option);
               break;
            default:
               return false;
         }
      }

      if(SandboxExperiment.OfThisCheckout() is {} experiment)
         Console.WriteLine($"Within {experiment}" + (length is null ? "." : ": --for gives the length of a new experiment only, and `sandbox stop` ends this one."));
      else
         Console.WriteLine($"Began {SandboxExperiment.Begin(length ?? SandboxExperiment.UsualLength, SandboxTurnKeeper.Start)}. Then it stops the sandbox Riders, "
                         + "unless `sandbox stop` ends it sooner. Meanwhile other checkouts' runs of the specifications, and their commands, wait for it.");

      sandbox.Start(solution);
      return true;
   }
}
