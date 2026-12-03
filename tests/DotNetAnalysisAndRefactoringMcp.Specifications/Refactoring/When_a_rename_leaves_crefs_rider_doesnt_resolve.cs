using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   Two renames in <c>Shapes.Drawing/Ledgers</c>, each of something a cref names that Rider's rename leaves as it was:
///   an interface nested in an interface, which a doc comment names through a sibling of the interface it is on, which
///   the compiler resolves and Rider doesn't; and an enum named in the doc comment of a JSON source-generation context,
///   where the cref resolves to the property the generator writes for the enum, which it renames later. On 2026-12-02 a
///   ClaudeTooling rename left four such crefs, which only its build then found.
/// </summary>
/// <remarks>
///   It changes files, so it renames once, for every fact: xUnit makes an instance per fact, and runs a class's facts
///   one at a time.
/// </remarks>
public class When_a_rename_leaves_crefs_rider_doesnt_resolve(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_answer_warns_that_the_rename_left_a_cref() =>
      _the.NestedRename.Must().Contain("\nWARNING: the rename left 1 cref with the old name, which Rider doesn't resolve");

   [XF] public void and_lists_the_cref_through_a_sibling_interface_by_its_file_and_line() =>
      _the.NestedRename.Must().Contain("\n  Shapes.Drawing\\Ledgers\\ILedgerEvent.cs:16: /// <summary>Its owner opened it, with an entry of its own as its first (<see cref=\"InItsThread.ByTheOwner\"/>).</summary>");

   [XF] public void the_qualified_cref_rider_resolves_is_renamed_and_shortened() =>
      _the.Events.Must().Contain("by whom is the type, such as <see cref=\"ByTheKeeper\"/>.");

   [XF] public void and_isnt_listed() => _the.NestedRename.Must().NotContain("ILedgerEvent.cs:20:");

   [XF] public void the_answer_for_the_enum_lists_the_cref_in_the_json_contexts_doc_comment() =>
      _the.EnumRename.Must().Contain("\n  Shapes.Drawing\\Ledgers\\LedgerJson.cs:6: /// How a ledger's header is written as JSON, generated at compile time, with the <see cref=\"KindOfLedger\"/> by its name, as");

   sealed record Observed(string NestedRename, string EnumRename, string Events);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var nested = sandbox.McpServer.CallTool("rename_symbol", new { symbolName = "Shapes.Drawing.Ledgers.ILedgerEvent.InItsThread.ByTheOwner", newName = "ByTheKeeper" });
      var enumRename = sandbox.McpServer.CallTool("rename_symbol", new { symbolName = "Shapes.Drawing.Ledgers.KindOfLedger", newName = "KindOfBook" });
      return new Observed(nested, enumRename, File.ReadAllText(sandbox.PathOf("Shapes.Drawing/Ledgers/ILedgerEvent.cs")));
   }
}
