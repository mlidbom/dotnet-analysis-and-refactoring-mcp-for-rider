using System.Text.Json;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

/// <summary>
///   The record of one tool call, as Royder's tools append it to a <see cref="ToolCallRecordFile"/>: when it began, its
///   solution and tool, how many files its arguments named, how long it took in all and in each step, and whether it
///   answered with an error. Each edit of a batch of edits, such as <c>rename_symbol</c>'s <c>renames</c>, runs as a call
///   of its own and has a record of its own, which names the batch's.
/// </summary>
/// <param name="Time">When the call began.</param>
/// <param name="Solution">The solution the call ran in, by the path of its solution file.</param>
/// <param name="Tool">The tool called, by its MCP name, such as <c>rename_symbol</c>.</param>
/// <param name="Id">Which call it was, by which the records of a batch's edits name it.</param>
/// <param name="Files">How many files its arguments named.</param>
/// <param name="TotalMs">How long it took, from its arguments to its answer, in milliseconds.</param>
/// <param name="Steps">
///   How long each step it ran took, in milliseconds, by the step's name, such as <c>diskSync</c>: the tools'
///   <c>ToolCallStep</c>.
/// </param>
/// <param name="Error">Whether it answered with an error, or threw.</param>
/// <param name="Batch">The <see cref="Id"/> of the batch of edits it is an edit of; null for any other call.</param>
/// <param name="Edit">Which of its batch's edits it is, from 1; null for any other call.</param>
/// <param name="Edits">How many of its edits began, for a batch of edits; null for any other call.</param>
public sealed record ToolCallRecord(DateTimeOffset Time, string Solution, string Tool, string Id, int Files, double TotalMs,
                                    IReadOnlyDictionary<string, double> Steps, bool Error, string? Batch = null, int? Edit = null, int? Edits = null)
{
   static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

   /// <summary>The record a line of the file holds.</summary>
   public static ToolCallRecord Parse(string line) => JsonSerializer.Deserialize<ToolCallRecord>(line, Json)!;

   /// <summary>Whether it is an edit of a batch of edits, which ran as a call of its own.</summary>
   public bool IsAnEditOfABatch => Batch is not null;

   /// <summary>Whether it is a batch of edits, whose edits have records of their own.</summary>
   public bool IsABatchOfEdits => Edits is not null;
}
