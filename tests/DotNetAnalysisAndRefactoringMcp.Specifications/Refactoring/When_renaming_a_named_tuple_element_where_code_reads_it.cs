using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   <c>Size</c> in <c>SizeLookup.Measure</c>'s return type, <c>(int Size, bool Exact)</c>, renamed to <c>Length</c> at
///   <c>Measure(names).Size</c>, where code reads it.
/// </summary>
/// <remarks>
///   It changes files, so it renames once, for every fact: xUnit makes an instance per fact, and runs a class's facts
///   one at a time.
/// </remarks>
public class When_renaming_a_named_tuple_element_where_code_reads_it(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_code_that_reads_it_is_renamed() => _the.Lookup.Must().Contain("=> Measure(names).Length;");
   [XF] public void and_its_name_in_the_tuple_type() => _the.Lookup.Must().Contain("public static (int Length, bool Exact) Measure(");
   [XF] public void and_leaves_no_errors() => _the.Errors.Must().Contain("0 diagnostics");

   sealed record Observed(string Answer, string Lookup, string Errors);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var file = sandbox.PathOf("Shapes.Drawing/Lookups/SizeLookup.cs");
      var lines = File.ReadAllLines(file);
      var line = Array.FindIndex(lines, it => it.ContainsOrdinal("Measure(names).Size"));
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { filePath = file, line = line + 1, column = lines[line].IndexOfOrdinal(".Size") + 2, newName = "Length" });
      return new Observed(answer, File.ReadAllText(file), sandbox.McpServer.CallTool("get_file_errors", new { filePath = file }));
   }
}
