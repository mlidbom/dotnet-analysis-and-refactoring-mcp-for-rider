using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving.ToolCallRecords;

/// <summary>rename_symbol with two renames in Barometer.cs: the class, and its method.</summary>
public class When_a_batch_of_renames_is_applied(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<IReadOnlyList<ToolCallRecord>> Once = new();

   /// <summary>The steps an edit's record times: its disk sync, its work and its save.</summary>
   static readonly string[] TheStepsOfAnEdit = ["diskSync", "work", "save"];
   readonly IReadOnlyList<ToolCallRecord> _records = Once.Result(() => Apply(sandbox));

   ToolCallRecord TheBatch => _records.Single(it => it.IsABatchOfEdits);
   IReadOnlyList<ToolCallRecord> ItsEdits => [.. _records.Where(it => it.Batch == TheBatch.Id)];

   [XF] public void the_batch_has_a_record_that_counts_its_two_edits() => TheBatch.Edits.Must().Be(2);

   [XF] public void each_edit_has_a_record_of_its_own_that_names_the_batch_and_its_place_in_it() =>
      ItsEdits.Select(it => it.Edit).Must().SequenceEqual([1, 2]);

   [XF] public void the_records_of_the_batch_and_its_edits_are_all_the_call_writes() => _records.Count.Must().Be(3);

   [XF] public void each_edits_record_times_its_disk_sync_its_work_and_its_save() =>
      ItsEdits.Must().Satisfy(edits => edits.All(edit => TheStepsOfAnEdit.All(edit.Steps.ContainsKey)));

   [XF] public void each_edits_record_names_the_rename_tool() => ItsEdits.Select(it => it.Tool).Must().SequenceEqual(["rename_symbol", "rename_symbol"]);

   static IReadOnlyList<ToolCallRecord> Apply(TheSandboxWithTheFixtureSolution sandbox)
   {
      object[] renames =
      [
         new { symbolName = "Shapes.Drawing.Renaming.Barometer", newName = "Hygrometer" },
         new { symbolName = "Shapes.Drawing.Renaming.Barometer.Height", newName = "Dampness" }
      ];
      return sandbox.RecordsOfTheCallsMadeBy(() => sandbox.McpServer.CallTool("rename_symbol", new { renames }));
   }
}
