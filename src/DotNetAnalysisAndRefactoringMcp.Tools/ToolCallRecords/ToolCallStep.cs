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

   /// <summary>
   ///   Waiting for ReSharper's indexing of a change to end before the work begins: for at most a second, or for an edit
   ///   as long as <see cref="Tools.ReadinessForAnEdit"/> waits.
   /// </summary>
   Indexing,

   /// <summary>
   ///   ReSharper computing the references between the solution's modules, before a refactoring's work begins on Rider's
   ///   main thread: <see cref="DotNetAnalysisAndRefactoringMcp.ModuleReferences"/>.
   /// </summary>
   ModuleReferences,

   /// <summary>The tool's own work: for a batch of edits, every edit, each a call of its own with a record of its own.</summary>
   Work,

   /// <summary>Time within the work spent comparing errors before and after the edit.</summary>
   ErrorCheck,

   /// <summary>
   ///   Saving the documents an edit changed: what was unsaved before it, and the save after it, through
   ///   <see cref="Disk.UnsavedDocuments"/>.
   /// </summary>
   Save,

   /// <summary>Moving on disk the files an <see cref="Tools.IMcpFileMovingTool"/>'s edit moves: <see cref="Disk.FileMoves"/>.</summary>
   FileMoves
}
