using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;
using Royder.Primary.Specifications.Harness.StandIns;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

/// <summary>A specification of the answer to a call the stand-in has received and still holds when the primary must answer.</summary>
public abstract class A_call_held_past_the_answer_deadline : APrimaryWithStandInRiders
{
   protected A_call_held_past_the_answer_deadline() => Settings["answerWithinSeconds"] = 1;

   /// <summary>
   ///   A call in a specification of an edit already in Rider. During setup the primary can answer before dispatch,
   ///   either because the worktree is still warming up or because too little of the short deadline remains to send
   ///   the edit. Only those two answers invite sending it again. The first dispatched call's answer is kept.
   /// </summary>
   async Task<ToolAnswer> CallOnceReadyToDispatch(string tool, JObject arguments)
   {
      var waited = System.Diagnostics.Stopwatch.StartNew();
      while(true)
      {
         var answer = await Call(tool, arguments);
         if(!answer.OnlyTheWarmUpContinues && !answer.TooLateToSendTheEdit) return answer;
         if(waited.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException($"The primary could not dispatch {tool} in 15 seconds. Its last answer: {answer.Text}");
      }
   }

   /// <summary>Waits for the private Rider's worktree even when a short answer deadline expires during warm-up.</summary>
   protected async Task WarmTheNamedWorktree()
   {
      var solution = GitRepositories.SolutionOf(Repositories.Named);
      var answer = await CallOnceReadyToDispatch("warm_worktree", new JObject { ["solutionPath"] = solution });
      if(answer != new ToolAnswer($"Ready: {solution}", IsError: false)) throw new InvalidOperationException(answer.Text);
   }

   /// <summary>The primary's answer at the deadline, with the stand-in holding the dispatched call for the specification to release.</summary>
   private protected async Task<ToolAnswer> CallHeldBy(AStandInRider rider, string tool, JObject arguments)
   {
      var received = rider.HoldsItsAnswerTo(tool);
      var answer = await CallOnceReadyToDispatch(tool, arguments);
      await received.WaitAsync(TimeSpan.FromSeconds(15));
      return answer;
   }
}
