using System.Text.Json.Nodes;
using Compze.Must;
using Compze.SystemBX;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.UnfinishedEdits;

/// <summary>
///   Each request times out after five seconds. The edit must begin in ten. A reply after six seconds arrives
///   while the call waits for a retry and shows the frontend is alive even though neither request answers in time.
/// </summary>
public class When_an_edit_waits_for_the_frontend_to_answer_a_rescan(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Kettle = "Shapes.Drawing/UnfinishedEdits/Kettle.cs";
   const string FrontendNotAnswering = "dev.magnus.royder/frontendNotAnswering";

   static readonly RunOnce<Observed> Unanswered = new();
   static readonly RunOnce<Observed> Late = new();
   static readonly RunOnce<Observed> Outside = new();
   readonly TheSandboxWithTheFixtureSolution _sandbox = sandbox;
   Observed NoReply => Unanswered.Result(() => RenameWithRescanAnswersAfter(30));
   Observed LateReply => Late.Result(() => RenameWithRescanAnswersAfter(6));

   [XF] public void no_answer_cancels_the_edit_before_it_begins() =>
      NoReply.Answer.Must().Satisfy(it => it.IsError && it.MetaOf("dev.magnus.royder/unfinishedEdit") == "cancelledBeforeItBegan");

   [XF] public void no_answer_marks_the_frontend_as_unresponsive_for_the_primary() =>
      NoReply.Answer.Meta!.Value.GetProperty(FrontendNotAnswering).GetBoolean().Must().BeTrue();

   [XF] public void no_answer_warns_of_a_possible_dialog_instead_of_suggesting_a_retry() =>
      NoReply.Answer.Text.Must().Satisfy(it => it.ContainsOrdinal("nothing was changed") && it.ContainsOrdinal("frontend isn't answering")
                                           && it.ContainsOrdinal("may be showing a dialog") && !it.ContainsOrdinal("Try again"));

   [XF] public void no_answer_leaves_the_file_alone() => NoReply.FileText.Must().Contain("public int Boil()");

   /// <summary>
   ///   A file outside every sproj keeps the disk sync waiting for Rider to list it. The call itself
   ///   must notice the unanswered rescans at the deadline, before it cancels them.
   /// </summary>
   [XF] public void no_answer_while_waiting_for_a_file_to_join_a_sproj_also_marks_the_frontend_as_unresponsive() =>
      Outside.Result(RenameOutsideEverySproj).Answer.Meta!.Value.GetProperty(FrontendNotAnswering).GetBoolean().Must().BeTrue();

   [XF] public void a_late_answer_still_leaves_the_edit_cancelled_before_it_begins() =>
      LateReply.Answer.Must().Satisfy(it => it.IsError && it.MetaOf("dev.magnus.royder/unfinishedEdit") == "cancelledBeforeItBegan"
                                      && it.Text.ContainsOrdinal("Try again in a minute"));

   [XF] public void a_late_answer_keeps_the_primary_from_ending_the_private_Rider() =>
      LateReply.Answer.Meta!.Value.TryGetProperty(FrontendNotAnswering, out _).Must().BeFalse();

   [XF] public void a_late_answer_leaves_the_file_alone() => LateReply.FileText.Must().Contain("public int Boil()");

   sealed record Observed(ToolAnswer Answer, string FileText);

   Observed RenameOutsideEverySproj()
   {
      var file = _sandbox.PathOf("UnregisteredKettle.cs");
      File.Copy(_sandbox.PathOf(Kettle), file);
      try
      {
         return RenameWithRescanAnswersAfter(30, file);
      }
      finally
      {
         File.Delete(file);
      }
   }

   Observed RenameWithRescanAnswersAfter(int secondsPerAnswer, string? file = null)
   {
      file ??= _sandbox.PathOf(Kettle);
      var answer = _sandbox.McpServer.CallWithMeta("rename_symbol", new { filePath = file, line = 6, column = 14, newName = "Simmer" },
                                                   new JsonObject
                                                   {
                                                      ["dev.magnus.royder/answerWithinSeconds"] = 15,
                                                      ["dev.magnus.royder/holdRescanAnswersSeconds"] = secondsPerAnswer
                                                   });
      return new Observed(answer, File.ReadAllText(file));
   }
}
