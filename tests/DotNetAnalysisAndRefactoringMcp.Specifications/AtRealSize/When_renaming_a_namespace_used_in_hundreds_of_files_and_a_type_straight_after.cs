using System.Text.RegularExpressions;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   <c>Compze.Must</c>, the fixture's Compze's assertions, whose namespaces are declared or used in 584 files,
///   renamed at its declaration to <c>Compze.Expect</c>, as an agent renamed a namespace of 682 files on 2026-12-02; and
///   as the very next call, <c>DateTimeNowTimeSource</c>, used in 3 files, renamed to <c>SystemClockTimeSource</c>.
///   That day the edit after the rename of 682 files hung Rider's backend: its disk sync had the frontend rescan the 683
///   files the rename saved, and the edit then waited on the frontend for good.
/// </summary>
/// <remarks>
///   It changes files, so it renames once, for every fact: a rename that failed fails every fact at once, rather than
///   each waiting for its own. Both renames in one observation, so that no other specification's call comes between
///   them.<br/>
///   The hang didn't happen here in three runs on 2026-12-03: it happened in the standalone primary's private Rider,
///   and the sandbox Rider's frontend answered the disk sync's rescan of the saved files at once.
/// </remarks>
public class When_renaming_a_namespace_used_in_hundreds_of_files_and_a_type_straight_after(TheSandboxWithTheFixtureSolution sandbox)
{
   /// <summary>
   ///   Twice the 16 to 34 s it took in the sandbox on 2026-12-03, about half of it saving. With 7485887's check of the
   ///   crefs a rename leaves put back, which read every file of the solution, it ran past the call's 120 s.
   /// </summary>
   const double SecondsTheNamespaceRenameMayTake = 70;

   /// <summary>
   ///   It took 0.9 to 1.9 s on 2026-12-03, right after the namespace rename, most of it the disk sync of the files that
   ///   rename saved. The hang of 2026-12-02 waited minutes.
   /// </summary>
   const double SecondsTheTypeRenameMayTake = 10;

   static Lazy<Observed>? _observed;

   readonly Observed _the = (_observed ??= new Lazy<Observed>(() => Observe(sandbox))).Value;

   [XF] public void the_namespace_rename_answers_that_it_renamed_it() => _the.NamespaceRename.Answer.Must().StartWith("Renamed namespace Compze.Must to Expect.");

   [XF] public void the_namespace_rename_takes_less_than_its_time_limit() =>
      _the.NamespaceRename.Record.Must().Satisfy(it => it.TotalMs < SecondsTheNamespaceRenameMayTake * 1000);

   [XF] public void the_namespace_rename_changes_more_than_500_files() =>
      _the.NamespaceRename.Answer.Must().Satisfy(it => int.Parse(Regex.Match(it, @"\nChanged (\d+) files:").Groups[1].Value) > 500);

   [XF] public void the_namespaces_declaration_is_renamed() => _the.NamespaceDeclaration.Must().StartWith("namespace Compze.Expect;");

   [XF] public void the_type_rename_answers_that_it_renamed_it() =>
      _the.TypeRename.Answer.Must().StartWith("Renamed class Compze.Abstractions.Time.DateTimeNowTimeSource to SystemClockTimeSource.");

   [XF] public void the_type_rename_takes_less_than_its_time_limit() =>
      _the.TypeRename.Record.Must().Satisfy(it => it.TotalMs < SecondsTheTypeRenameMayTake * 1000);

   sealed record Call(string Answer, ToolCallRecord Record);

   sealed record Observed(Call NamespaceRename, string NamespaceDeclaration, Call TypeRename);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var declaration = sandbox.PathOf("Compze/src/Compze.Must/AssertionFailedException.cs");
      var namespaceRename = RenameRecorded(sandbox, new { filePath = declaration, line = 1, column = 18, newName = "Expect" });
      var typeRename = RenameRecorded(sandbox, new { symbolName = "Compze.Abstractions.Time.DateTimeNowTimeSource", newName = "SystemClockTimeSource" });
      return new Observed(namespaceRename, File.ReadAllText(declaration), typeRename);
   }

   static Call RenameRecorded(TheSandboxWithTheFixtureSolution sandbox, object arguments)
   {
      var answer = "";
      var record = sandbox.RecordsOfTheCallsMadeBy(() => answer = sandbox.McpServer.CallTool("rename_symbol", arguments)).Single();
      return new Call(answer, record);
   }
}
