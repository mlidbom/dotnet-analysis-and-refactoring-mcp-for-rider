using System.Text.Json;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>
///   A tool's whole answer, as <see cref="SandboxMcpServer.CallWithMeta"/> returns it: its text, whether it is an error,
///   and its <c>_meta</c>, if it has one.
/// </summary>
public sealed record ToolAnswer(string Text, bool IsError, JsonElement? Meta)
{
   /// <summary>The string its <c>_meta</c> gives <paramref name="key"/>, or null.</summary>
   public string? MetaOf(string key) => Meta is { } meta && meta.TryGetProperty(key, out var value) ? value.GetString() : null;
}
