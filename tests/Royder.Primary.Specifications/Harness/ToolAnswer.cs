using Compze.Internals.SystemCE;

namespace Royder.Primary.Specifications.Harness;

/// <summary>The primary's answer to a tool call: its text, and whether it answered with an error.</summary>
public sealed record ToolAnswer(string Text, bool IsError)
{
   internal bool OnlyTheWarmUpContinues => IsError && Text.EndsWithOrdinal("Only the warm-up continues: retry the tool call in half a minute.");
   internal bool TooLateToSendTheEdit => IsError && Text.StartsWithOrdinal("Royder didn't send this edit to Rider,")
                                                 && Text.EndsWithOrdinal("Nothing was changed: send it again.");
}
