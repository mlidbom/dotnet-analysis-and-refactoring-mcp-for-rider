using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   <c>Name</c> in <c>NameLookup.Find</c>'s return type, <c>(bool Found, string? Name)</c>, read as
///   <c>lookedUp.Name</c> in the same file, renamed at its name in the tuple type to <c>Title</c>. Until 2026-12-03 the
///   tool refused every tuple element, as a field of <c>System.ValueTuple</c> of an unsupported language.
/// </summary>
/// <remarks>
///   It changes files, so it renames once, for every fact: xUnit makes an instance per fact, and runs a class's facts
///   one at a time.
/// </remarks>
public class When_renaming_a_named_tuple_element(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_answer_says_it_renamed_it() => _the.Answer.Must().StartWith("Renamed tuple element Name of (bool Found, string? Name) to Title.");
   [XF] public void its_name_in_the_tuple_type_is_renamed() => _the.Lookup.Must().Contain("public static (bool Found, string? Title) Find(");
   [XF] public void the_code_that_reads_it_is_renamed() => _the.Lookup.Must().Contain("return lookedUp.Found ? lookedUp.Title! : \"none\";");
   [XF] public void and_leaves_no_errors() => _the.Errors.Must().Contain("0 diagnostics");

   sealed record Observed(string Answer, string Lookup, string Errors);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var file = sandbox.PathOf("Shapes.Drawing/Lookups/NameLookup.cs");
      var lines = File.ReadAllLines(file);
      var line = Array.FindIndex(lines, it => it.ContainsOrdinal("string? Name) Find("));
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { filePath = file, line = line + 1, column = lines[line].IndexOfOrdinal("Name)") + 1, newName = "Title" });
      return new Observed(answer, File.ReadAllText(file), sandbox.McpServer.CallTool("get_file_errors", new { filePath = file }));
   }
}
