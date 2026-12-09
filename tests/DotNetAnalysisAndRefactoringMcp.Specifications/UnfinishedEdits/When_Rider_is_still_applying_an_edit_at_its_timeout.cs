using System.Diagnostics;
using System.Text.Json.Nodes;
using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.UnfinishedEdits;

/// <summary>
///   A rename of <c>Stove.Heat</c> whose work holds Rider's main thread for 8 seconds as it begins, with a timeout of 3: an
///   edit Rider has begun and is still applying when its call times out, as a rename was on 2026-12-02, for four
///   minutes. Until 2026-12-03 its call was answered as having timed out, while it could still land, and did.
/// </summary>
/// <remarks>
///   The hold and the short timeout are faults a specification's call can ask for (<c>FaultsForSpecifications</c>): a
///   call's own timeout is 120 seconds.
/// </remarks>
public class When_Rider_is_still_applying_an_edit_at_its_timeout(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Stove = "Shapes.Drawing/UnfinishedEdits/Stove.cs";

   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_edit_is_answered_as_still_being_applied() =>
      _the.Answer.Must().Satisfy(it => it.IsError && it.Text.StartsWithOrdinal("Rider began this edit and is still applying it"));

   [XF] public void the_answer_says_it_may_still_land_in_the_files_that_declare_or_use_the_renamed_method() =>
      _the.Answer.Text.Must().Contain("It may still land, in any file it changes, such as those that declare or use Shapes.Drawing.UnfinishedEdits.Stove.Heat");

   [XF] public void the_answers_meta_says_it_is_still_being_applied() =>
      _the.Answer.MetaOf("dev.magnus.royder/unfinishedEdit").Must().Be("stillBeingApplied");

   [XF] public void the_edit_lands_after_the_answer() => _the.StoveOnceItLanded.Must().Contain("public static int Warm(Kettle kettle)");

   sealed record Observed(ToolAnswer Answer, string StoveOnceItLanded);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var answer = sandbox.McpServer.CallWithMeta("rename_symbol", new { symbolName = "Shapes.Drawing.UnfinishedEdits.Stove.Heat", newName = "Warm" },
                                                  new JsonObject { ["dev.magnus.royder/holdTheMainThreadSeconds"] = 8, ["dev.magnus.royder/timeoutSeconds"] = 3 });
      var waiting = Stopwatch.StartNew();
      string stove;
      while(!(stove = StoveAsRiderLeftIt()).ContainsOrdinal("Warm") && waiting.Elapsed < TimeSpan.FromSeconds(30))
         Thread.Sleep(200);
      return new Observed(answer, stove);

      // Rider writes it as the rename lands, and holds it against reading meanwhile.
      string StoveAsRiderLeftIt()
      {
         try { return File.ReadAllText(sandbox.PathOf(Stove)); }
         catch(IOException sharingViolation) when(sharingViolation.HResult == unchecked((int)0x80070020)) { return ""; }
      }
   }
}
