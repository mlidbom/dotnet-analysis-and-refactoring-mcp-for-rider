using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Warnings;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentTools;

/// <summary>
///   The <c>warnings</c> command, and the check of <c>everyday deploy</c>: the warnings in every sproj of the solution, as
///   <see cref="WarningsOfEverySproj"/> counts them, none of which may reach the everyday Riders. For working down the
///   rules turned off until they are fixed (<c>.editorconfig</c>): delete the rule's line, run it, and fix what it tells.
/// </summary>
static class WarningsCommand
{
   /// <summary>
   ///   Builds the solution and prints how many warnings of each rule it has, then each warning: with <c>--rule</c> only
   ///   those of the rules it names, separated by commas; with <c>--counts</c> only the counts. Returns the exit code, 1
   ///   while there is any warning, or null when it didn't understand the options.
   /// </summary>
   public static int? Run(IReadOnlyList<string> options)
   {
      var rules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      var countsOnly = false;
      for(var at = 0; at < options.Count; at++)
      {
         switch(options[at])
         {
            case "--rule" when at + 1 < options.Count:
               rules.UnionWith(options[++at].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
               break;
            case "--counts":
               countsOnly = true;
               break;
            default:
               return null;
         }
      }

      var every = WarningsOfEverySproj.OfABuildOfTheSolution();
      var told = rules.Count == 0 ? every.Warnings : every.Warnings.Where(it => rules.Contains(it.Rule)).ToList();
      foreach(var line in WarningsOfEverySproj.Described(told, countsOnly)) Console.WriteLine(line);
      Console.WriteLine(every.Summary + (rules.Count == 0 ? "" : $" Of {string.Join(", ", rules)}: {told.Count}."));
      return every.Warnings.Count == 0 ? 0 : 1;
   }

   /// <summary>
   ///   Whether the solution's build has any warning, which <c>everyday deploy</c> refuses: then it prints them, and that
   ///   it deployed nothing.
   /// </summary>
   public static bool RefuseTheDeploy()
   {
      var every = WarningsOfEverySproj.OfABuildOfTheSolution();
      if(every.Warnings.Count == 0) return false;

      foreach(var line in WarningsOfEverySproj.Described(every.Warnings, countsOnly: false)) Console.Error.WriteLine(line);
      Console.Error.WriteLine(every.Summary);
      Console.Error.WriteLine("Deployed nothing: no warning reaches the everyday Riders. Fix them, or for a rule that should be off, put it to Magnus (.editorconfig).");
      return true;
   }
}
