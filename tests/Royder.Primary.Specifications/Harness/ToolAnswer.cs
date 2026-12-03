namespace Royder.Primary.Specifications.Harness;

/// <summary>The primary's answer to a tool call: its text, and whether it answered with an error.</summary>
public sealed record ToolAnswer(string Text, bool IsError);
