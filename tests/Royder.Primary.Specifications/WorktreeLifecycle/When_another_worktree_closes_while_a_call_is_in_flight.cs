using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>
///   Two worktrees open in the private Rider, each served by a backend of its own, and <c>close_worktree</c> closes one
///   of them, which ends its backend, while a call in the other is in flight in that worktree's backend.
/// </summary>
/// <remarks>
///   On 2026-12-07 the backend of the worktree Royder closed was the one that relayed every call to the others' backends,
///   from the private Rider's base port: an <c>apply_suggestions</c> in another worktree landed, and its agent was told
///   "An existing connection was forcibly closed by the remote host".
/// </remarks>
public class When_another_worktree_closes_while_a_call_is_in_flight : APrimaryWithStandInRiders
{
   const string TheBackendsAnswer = "The backend of the call's own worktree answered the call it held.";

   ToolAnswer _close = null!;
   ToolAnswer _answer = null!;
   ToolAnswer _next = null!;

   string TheCallsSolution => GitRepositories.SolutionOf(Repositories.Named);
   string TheClosedSolution => GitRepositories.SolutionOf(Repositories.Linked);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await Call("warm_worktree", new JObject { ["solutionPath"] = TheCallsSolution });
      await Call("warm_worktree", new JObject { ["solutionPath"] = TheClosedSolution });
      var received = PrivateRider.HoldsItsAnswerTo("find_usages");
      var call = CallNamingAFileIn(Repositories.Named);
      await received.WaitAsync(TimeSpan.FromSeconds(15));
      _close = await Call("close_worktree", new JObject { ["solutionPath"] = TheClosedSolution });
      PrivateRider.AnswersTheHeldCall("find_usages", TheBackendsAnswer, isError: false);
      _answer = await call;
      _next = await CallNamingAFileIn(Repositories.Named);
   }

   [XF] public void the_close_is_answered_Closed() => _close.Must().Satisfy(it => !it.IsError && it.Text.StartsWithOrdinal($"Closed: {TheClosedSolution}."));

   [XF] public void the_closed_worktree_s_backend_has_ended() => PrivateRider.HasABackendFor(TheClosedSolution).Must().BeFalse();

   [XF] public void the_call_is_answered_by_the_backend_of_its_own_worktree() => _answer.Must().Be(new ToolAnswer(TheBackendsAnswer, IsError: false));

   [XF] public void the_next_call_in_its_worktree_is_answered_by_the_same_backend() =>
      _next.Must().Be(new ToolAnswer($"The private Rider answered find_usages for {TheCallsSolution}", IsError: false));

   [XF] public void the_private_Rider_opens_neither_worktree_again() => PrivateRider.Opened.Must().SequenceEqual([TheCallsSolution, TheClosedSolution]);
}
