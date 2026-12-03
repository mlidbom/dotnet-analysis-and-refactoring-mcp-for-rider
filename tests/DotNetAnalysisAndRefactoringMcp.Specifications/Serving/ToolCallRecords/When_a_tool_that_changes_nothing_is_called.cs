using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving.ToolCallRecords;

/// <summary>find_usages at a position in Circle.cs: a call that names one file and changes nothing.</summary>
public class When_a_tool_that_changes_nothing_is_called(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<ToolCallRecord> Once = new();
   readonly ToolCallRecord _record = Once.Result(() => CallAndReadItsRecord(sandbox));
   readonly string _solution = sandbox.PathOf(TheSandboxWithTheFixtureSolution.SolutionFile);

   [XF] public void its_record_names_the_tool() => _record.Tool.Must().Be("find_usages");

   [XF] public void its_record_names_the_solution() => _record.Solution.Must().Satisfy(it => string.Equals(it, _solution, StringComparison.OrdinalIgnoreCase));

   [XF] public void its_record_counts_the_one_file_the_arguments_name() => _record.Files.Must().Be(1);

   [XF] public void its_record_times_the_disk_sync_the_wait_for_indexing_and_the_work_and_no_save() =>
      _record.Steps.Keys.Order(StringComparer.Ordinal).Must().SequenceEqual(["diskSync", "indexing", "work"]);

   /// <summary>Within the rounding of each time to a tenth of a millisecond.</summary>
   [XF] public void its_records_total_time_holds_the_time_of_its_steps() => _record.Must().Satisfy(it => it.TotalMs + 0.5 >= it.Steps.Values.Sum());

   [XF] public void its_record_says_it_answered_without_an_error() => _record.Error.Must().BeFalse();

   [XF] public void its_record_is_of_no_batch() => _record.Must().Satisfy(it => !it.IsAnEditOfABatch && !it.IsABatchOfEdits);

   static ToolCallRecord CallAndReadItsRecord(TheSandboxWithTheFixtureSolution sandbox)
   {
      var circle = sandbox.PathOf("Shapes/Circle.cs");
      var line = Array.FindIndex(File.ReadAllLines(circle), it => it.Contains("class Circle", StringComparison.Ordinal)) + 1;
      var column = File.ReadAllLines(circle)[line - 1].IndexOf("Circle", StringComparison.Ordinal) + 1;
      return sandbox.RecordsOfTheCallsMadeBy(() => sandbox.McpServer.CallTool("find_usages", new { filePath = circle, line, column })).Single();
   }
}
