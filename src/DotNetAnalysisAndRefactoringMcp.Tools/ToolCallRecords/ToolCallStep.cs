namespace DotNetAnalysisAndRefactoringMcp.ToolCallRecords;

/// <summary>
///   A step of a <see cref="Tools.ToolCall"/>, which its <see cref="ToolCallRecord"/> times: they run in this order,
///   and a call runs only those its tool and its arguments need.
/// </summary>
/// <remarks>
///   The record names each by its camel-cased name, such as <c>diskSync</c>, and the development tools' <c>calls</c>
///   command shows them in this order.
/// </remarks>
enum ToolCallStep
{
   /// <summary>An <see cref="Tools.IMcpExpandableTool"/> widening its arguments, such as to the files changed since a git ref.</summary>
   Expand,

   /// <summary>Bringing Rider's copy of the files in line with disk: <see cref="Disk.DiskSync"/>.</summary>
   DiskSync,

   /// <summary>Waiting for ReSharper's indexing of a change to end, for at most a second, before the work begins.</summary>
   Indexing,

   /// <summary>The tool's own work: for a batch of edits, every edit, each a call of its own with a record of its own.</summary>
   Work,

   /// <summary>
   ///   Saving the documents an edit changed: what was unsaved before it, and the save after it, through
   ///   <see cref="Disk.UnsavedDocuments"/>.
   /// </summary>
   Save,

   /// <summary>Moving on disk the files an <see cref="Tools.IMcpFileMovingTool"/>'s edit moves: <see cref="Disk.FileMoves"/>.</summary>
   FileMoves
}
