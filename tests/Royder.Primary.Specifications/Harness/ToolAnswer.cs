namespace Royder.Primary.Specifications.Harness;

/// <summary>The primary's answer to a tool call: its text, and whether it answered with an error.</summary>
public sealed record ToolAnswer(string Text, bool IsError)
{
   internal bool OnlyTheWarmUpContinues => IsError && Text.EndsWith("Only the warm-up continues: retry the tool call in half a minute.", StringComparison.Ordinal);
   internal bool TooLateToSendTheEdit => IsError && Text.StartsWith("Royder didn't send this edit to Rider,", StringComparison.Ordinal)
                                                 && Text.EndsWith("Nothing was changed: send it again.", StringComparison.Ordinal);
}
