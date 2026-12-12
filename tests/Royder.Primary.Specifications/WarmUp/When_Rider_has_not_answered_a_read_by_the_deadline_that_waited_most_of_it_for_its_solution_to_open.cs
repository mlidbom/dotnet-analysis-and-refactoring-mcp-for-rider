using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WarmUp;

/// <summary>
///   A find_usages for a worktree no Rider has open, whose deadline is 4 seconds: the private Rider opens its solution
///   in about 2.5 of them, and then holds its answer past the deadline.
/// </summary>
/// <remarks>
///   On 2026-12-12 such a call in a Cloyt worktree waited about 50 of its 55 seconds for the solution to open, and Rider
///   answered it 2 seconds late. Told to retry in a minute, the aigent gave up on Royder for its task.
/// </remarks>
public class When_Rider_has_not_answered_a_read_by_the_deadline_that_waited_most_of_it_for_its_solution_to_open : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   public When_Rider_has_not_answered_a_read_by_the_deadline_that_waited_most_of_it_for_its_solution_to_open() => Settings["answerWithinSeconds"] = 4;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      var openTheSolution = PrivateRider.HoldTheOpens();
      _ = PrivateRider.HoldsItsAnswerTo("find_usages");
      var answer = CallNamingAFileIn(Repositories.Named);
      await Task.Delay(TimeSpan.FromSeconds(2.5));
      openTheSolution();
      _answer = await answer;
   }

   [XF] public void the_answer_says_how_long_opening_the_solution_took_and_to_retry_now_as_it_is_open() =>
      _answer.Must().Satisfy(it => it.IsError
                                && it.Text.StartsWithOrdinal("Rider has not answered within 4 seconds, and MCP clients give up soon after. Opening ")
                                && it.Text.EndsWithOrdinal("It is open now, and the call goes on in Rider: retry it now."));
}
