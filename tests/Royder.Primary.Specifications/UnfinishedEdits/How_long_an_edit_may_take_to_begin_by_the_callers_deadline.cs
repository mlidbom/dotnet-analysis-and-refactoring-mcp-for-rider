using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.Tools;
using Newtonsoft.Json.Linq;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

/// <summary>
///   <see cref="CallersDeadline"/>, which the primary shares with the tools: the time left of its deadline, which it
///   writes into the <c>_meta</c> of a call it forwards, and how long the tools then give an edit to begin on Rider's
///   main thread before they cancel it.
/// </summary>
public class How_long_an_edit_may_take_to_begin_by_the_callers_deadline
{
   [XF] public void five_seconds_less_than_the_time_the_primary_has_left() =>
      BeginWithin(new JObject { ["_meta"] = CallersDeadline.Meta(TimeSpan.FromSeconds(30)) }).Must().Be(TimeSpan.FromSeconds(25));

   [XF] public void half_of_a_time_left_too_short_for_five_seconds_less() =>
      BeginWithin(new JObject { ["_meta"] = CallersDeadline.Meta(TimeSpan.FromSeconds(4)) }).Must().Be(TimeSpan.FromSeconds(2));

   [XF] public void fifty_seconds_for_a_caller_that_gives_no_deadline_as_MCP_clients_wait_about_a_minute() =>
      BeginWithin(new JObject()).Must().Be(TimeSpan.FromSeconds(50));

   [XF] public void no_time_for_a_deadline_with_no_time_left() =>
      BeginWithin(new JObject { ["_meta"] = CallersDeadline.Meta(TimeSpan.Zero) }).Must().Be(TimeSpan.Zero);

   static TimeSpan BeginWithin(JObject callParameters) => CallersDeadline.Of(callParameters).EditMustBeginWithin;
}
