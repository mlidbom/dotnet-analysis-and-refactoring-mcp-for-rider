using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
/// Marker for tools that edit source files. They are refused while Rider's copy of a file differs from disk,
/// because the edit would be applied to the old text and saved over the newer one. A call with
/// <c>dryRun: true</c> edits nothing and is never refused.
/// </summary>
/// <remarks>
/// Orthogonal to <see cref="IMcpWriteTool"/>, <see cref="IMcpMainThreadTool"/> and <see cref="IMcpAsyncTool"/>, which
/// choose a thread and a lock.
/// </remarks>
public interface IMcpEditTool : IMcpTool {}

/// <summary>Folders in which an edit may rename or move a file. Rider checks its cached children for collisions.</summary>
interface IFileDestinations
{
   IReadOnlyCollection<string> DestinationFolders(JObject arguments);
}

/// <summary>
/// An edit tool whose edit moves files too: on disk, once Rider has saved the edit, by the call (<see cref="FileMoves"/>),
/// which adds what became of each to the answer.
/// </summary>
public interface IMcpFileMovingTool : IMcpEditTool
{
   /// <summary>The files the last <see cref="IMcpTool.Execute"/> moves; none for a dry run, which says where they'd go.</summary>
   IReadOnlyList<FileMove> FileMoves { get; }
}

/// <summary>
/// An edit tool whose call can be a batch of edits. Each edit runs as a call of its own would: the disk sync before it,
/// its work on the main thread, and the save after it, all before the next edit begins.
/// </summary>
/// <remarks>
/// Not one disk sync and one save for the whole batch: a prototype that shared them left files that didn't hold the
/// edits, in its sixth batch of twelve renames (2026-12-03, <c>tests/live_batch_rename.py</c>).
/// </remarks>
interface IMcpEditBatchTool : IMcpEditTool
{
   /// <summary>Whether <paramref name="arguments"/> ask for a batch, not a single edit.</summary>
   bool IsABatch(JObject arguments);

   /// <summary>
   /// Runs the batch <paramref name="arguments"/> ask for, each edit through <paramref name="asACallOfItsOwn"/> while the
   /// <paramref name="time"/> allows another, and answers for them all.
   /// </summary>
   Task<object> RunTheBatch(JObject arguments, McpToolExecution execution, BatchTimeBudget time, Func<IBatchedEdit, Task<object>> asACallOfItsOwn);
}

/// <summary>One edit of an <see cref="IMcpEditBatchTool"/>'s batch, which runs as a call of its own.</summary>
interface IBatchedEdit : IFileDestinations
{
   /// <summary>The edit's arguments, as a call of its own would have them: the files it names, and whether it is a dry run.</summary>
   JObject Arguments { get; }

   /// <summary>Makes the edit. It runs on the main thread, under a read lock, with every document committed.</summary>
   object Apply();

   /// <summary>Learns how the save after the edit went.</summary>
   void AfterSave(SavedEdit saved);
}

/// <summary>
/// Marker for tools whose arguments name more files than they list, e.g. "every file changed since a git ref".
/// <see cref="Expand"/> runs before any lock is taken, so it may touch the file system or start processes.
/// </summary>
public interface IMcpExpandableTool : IMcpTool
{
   JObject Expand(JObject arguments);
}
