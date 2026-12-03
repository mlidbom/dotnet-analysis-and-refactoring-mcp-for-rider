using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

/// <summary>
///   How an edit ended, which the primary had answered by its deadline while Rider was still applying it, recorded for
///   the worktree <c>C:\Dev\Shapes</c>: the next answer for that worktree tells it.
/// </summary>
public class When_an_edits_late_outcome_is_recorded_for_a_worktree
{
   const string Outcome = "What became of the rename_symbol call: Renamed Circle to Disk.";

   readonly LateEditOutcomes _outcomes = new();

   public When_an_edits_late_outcome_is_recorded_for_a_worktree() => _outcomes.Record(@"C:\Dev\Shapes", Outcome);

   [XF] public void the_next_answer_for_the_worktree_tells_it_in_a_text_block_of_its_own_after_the_answers() =>
      TextsOf(_outcomes.AddedTo(AnAnswer("0 usages"), @"C:\Dev\Shapes")).Must().SequenceEqual(["0 usages", Outcome]);

   [XF] public void the_worktree_is_the_same_whatever_the_case_of_its_path() =>
      TextsOf(_outcomes.AddedTo(AnAnswer("0 usages"), @"c:\dev\shapes")).Must().SequenceEqual(["0 usages", Outcome]);

   [XF] public void an_answer_for_another_worktree_doesnt_tell_it() =>
      TextsOf(_outcomes.AddedTo(AnAnswer("0 usages"), @"C:\Dev\Drawing")).Must().SequenceEqual(["0 usages"]);

   public class and_the_next_answer_for_the_worktree_has_told_it : When_an_edits_late_outcome_is_recorded_for_a_worktree
   {
      public and_the_next_answer_for_the_worktree_has_told_it() => _outcomes.AddedTo(AnAnswer("0 usages"), @"C:\Dev\Shapes");

      [XF] public void the_answer_after_it_doesnt_tell_it_again() =>
         TextsOf(_outcomes.AddedTo(AnAnswer("1 usage"), @"C:\Dev\Shapes")).Must().SequenceEqual(["1 usage"]);
   }

   static JObject AnAnswer(string text) => Rpc.ToolResult(1, text);

   static string[] TextsOf(JObject answer) => [.. answer.SelectToken("result.content")!.Select(it => (string)it["text"]!)];
}
