using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   <c>DateTimeNowTimeSource</c>, used in 3 files, renamed to <c>SystemClockTimeSource</c> as the very next call after a git
///   checkout of <see cref="ACommitOfThousandsOfChangedFiles"/>, which changes 2,108 of the fixture's files on disk, its
///   own and those that use it among them, adds 300 and changes 5 sprojs. Then the copy is checked out at its own commit
///   again, and the specification waits until Rider has taken that in.
/// </summary>
/// <remarks>
///   On 2026-12-03 an agent's rename right after a fast-forward of 2,519 files took 62 s of work on Rider's main thread,
///   past its caller's deadline. That was the first rename in a solution just opened in a new profile, on a busy machine:
///   ReSharper computed its module references there (<c>ModuleReferences</c>). Here, in a warm sandbox, the rename
///   right after the checkout took 11.5 to 12.8 s on 2026-12-03, nearly all of it the disk sync's waiting for Rider to
///   take in 6 files that a sproj in whose folder they are doesn't compile (<c>tests/live_edit_after_large_change.py</c>),
///   and 0.3 s of work. That wait is now made once per file, not at each change (<c>DiskSync</c>).
/// </remarks>
public class When_renaming_a_type_right_after_a_checkout_that_changes_thousands_of_files(TheSandboxWithTheFixtureSolution sandbox)
{
   /// <summary>
   ///   Three times the 13.5 s it took in the run that added it, on 2026-12-03, 12.8 of them the disk sync's; and well
   ///   within the 55 s an MCP client waits.
   /// </summary>
   const double SecondsTheRenameMayTake = 40;

   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_rename_answers_that_it_renamed_it() =>
      _the.Answer.Must().StartWith("Renamed class Compze.Abstractions.Time.DateTimeNowTimeSource to SystemClockTimeSource.");

   [XF] public void the_rename_takes_less_than_its_time_limit() => _the.Record.Must().Satisfy(it => it.TotalMs < SecondsTheRenameMayTake * 1000);

   [XF] public void the_files_that_use_it_use_the_new_name() =>
      _the.FilesThatUseIt.Must().Satisfy(it => it[0].Contains("= SystemClockTimeSource.Instance;") && it[1].Contains("new SystemClockTimeSource()"));

   sealed record Observed(string Answer, ToolCallRecord Record, IReadOnlyList<string> FilesThatUseIt);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var copy = sandbox.PathOf(".");
      var largeChange = ACommitOfThousandsOfChangedFiles.MakeIn(copy);
      var itsOwnBranch = ExternalCommand.Output("git", ["symbolic-ref", "--short", "HEAD"], copy).Trim();
      try
      {
         Git(copy, "checkout", "--quiet", "--force", largeChange);
         var answer = "";
         var record = sandbox.RecordsOfTheCallsMadeBy(() => answer = sandbox.McpServer.CallTool("rename_symbol",
                                                                                                 new
                                                                                                 {
                                                                                                    symbolName = "Compze.Abstractions.Time.DateTimeNowTimeSource",
                                                                                                    newName = "SystemClockTimeSource"
                                                                                                 }))
                             .Single();
         var filesThatUseIt = new[] { "Compze/src/Compze.Abstractions/Time/UtcTimeSource.cs", "Compze/test/Compze.Abstractions.Specifications/Time/DateTimeNowTimeSourceTests.cs" }
                             .Select(it => File.ReadAllText(sandbox.PathOf(it)))
                             .ToList();
         return new Observed(answer, record, filesThatUseIt);
      }
      finally
      {
         Git(copy, "checkout", "--quiet", "--force", itsOwnBranch);
         Git(copy, "clean", "-d", "--force", "--quiet");
         sandbox.McpServer.WaitUntilRiderHasTakenInTheChangesOnDisk(sandbox.PathOf("Shapes/Circle.cs"), TimeSpan.FromMinutes(3));
      }
   }

   static void Git(string folder, params string[] arguments) => ExternalCommand.Run("git", arguments, folder);
}
