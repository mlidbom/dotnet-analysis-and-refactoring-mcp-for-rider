using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.ToolCallRecords;
using DotNetAnalysisAndRefactoringMcp.Tools.Json;
using JetBrains.Application.Threading;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Transactions;
using JetBrains.Util;
using JetBrains.Util.Logging;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   One call of one tool, from the arguments to the answer: the disk sync before it, an edit tool refused on a stale
///   file, the dispatch by the tool's kind (a read, a write under the write lock, or the tool's own scheduling), the
///   timeout, the notes a caller should know of, and its <see cref="ToolCallRecord"/>: how long it took, step by step.
/// </summary>
/// <remarks>
///   In the tools, so that changing it is a deploy, not a Rider restart; until 2026-11-15 it was the host's
///   <c>McpServerComponent</c>. What it needs to outlive the build, such as the disk sync's memory, the host holds in
///   <paramref name="solution"/>.
/// </remarks>
sealed class ToolCall(IMcpSolution solution, IMcpTool tool)
{
   /// <summary>How long a call may take before it is answered with a timeout, and its work is asked to stop.</summary>
   public const int TimeoutSeconds = 120;

   /// <summary>How long ReSharper's indexing of the files a change touched may take before the call begins anyway.</summary>
   static readonly TimeSpan HowLongIndexingAChangeMayTake = TimeSpan.FromSeconds(1);

   static readonly ILogger Log = Logger.GetLogger<ToolCall>();

   readonly IShellLocks _locks = solution.Solution.GetComponent<IShellLocks>();
   readonly Indexing _indexing = new(solution.Solution);
   readonly UnsavedDocuments _unsaved = new(solution.Solution);
   readonly IMcpSolution _solution = solution;
   readonly IMcpTool _tool = tool;

   /// <summary>The tool's answer to <paramref name="arguments"/>, as text. The call's <see cref="ToolCallRecord"/> is appended before it returns.</summary>
   public string Answer(JObject arguments)
   {
      var record = ToolCallRecord.OfACall(_solution, _tool);
      return record.Records(() => AnswerAsync(arguments, record)).GetAwaiter().GetResult();
   }

   async Task<string> AnswerAsync(JObject arguments, ToolCallRecord record)
   {
      using var request = Lifetime.Define(_solution.Lifetime, $"DotNetAnalysisAndRefactoringMcp.{_tool.Name}");
      using var timer = new CancellationTokenSource();
      var execution = new McpToolExecution(request.Lifetime, _locks, _solution.Solution);
      var task = RunAsync(arguments, request.Lifetime, execution, record);
      // A call that times out goes on until it notices its lifetime ended, on the build it started on.
      var running = _solution.KeepTheBuildLoaded();
      _ = task.ContinueWith(_ => running.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
      var timeout = Task.Delay(TimeSpan.FromSeconds(TimeoutSeconds), timer.Token);

      if(await Task.WhenAny(task, timeout).ConfigureAwait(false) != task)
      {
         request.Terminate();
         // As text: an exception kept keeps loaded every build its stack trace runs through.
         _ = task.ContinueWith(completed => Log.Warn($"DotNetAnalysisAndRefactoringMcp: '{_tool.Name}' failed after timing out: {completed.Exception}"),
                               CancellationToken.None,
                               TaskContinuationOptions.OnlyOnFaulted,
                               TaskScheduler.Default);
         throw new TimeoutException($"Timed out after {TimeoutSeconds}s processing '{_tool.Name}'. "
                                  + "The IDE may be busy indexing or performing another operation.");
      }

      timer.Cancel();
      return JsonOf.Text(await task.ConfigureAwait(false));
   }

   Task<object> RunAsync(JObject arguments, Lifetime lifetime, McpToolExecution execution, ToolCallRecord record) =>
      _tool is IMcpEditBatchTool batching && batching.IsABatch(arguments)
         // The batch's edits each save themselves, as calls of their own.
         ? RunInSyncWithDisk(arguments, lifetime, execution, record, savesTheEdit: false,
                             work: synced => batching.RunTheBatch(synced, execution, lifetime, edit => AsACallOfItsOwn(edit, lifetime, execution, record)))
         : RunInSyncWithDisk(arguments, lifetime, execution, record, savesTheEdit: true, work: synced => Work(synced, lifetime, execution));

   /// <summary>
   ///   An edit of an <see cref="IMcpEditBatchTool"/>'s batch, run as a call of its own would be, with a record of its own,
   ///   which names the <paramref name="batch"/>'s.
   /// </summary>
   Task<object> AsACallOfItsOwn(IBatchedEdit edit, Lifetime lifetime, McpToolExecution execution, ToolCallRecord batch)
   {
      var record = batch.OfItsNextEdit();
      return record.Records(() => RunInSyncWithDisk(edit.Arguments, lifetime, execution, record, savesTheEdit: true,
                                                    work: _ => execution.OnMainThread(_tool.Name, edit.Apply), edit.AfterSave));
   }

   /// <summary>
   ///   A call's flow around its <paramref name="work"/>: the disk sync before it, a refusal of an edit on a stale file,
   ///   the save of what it edited, when <paramref name="savesTheEdit"/>, and the notes a caller should know of. The
   ///   <paramref name="record"/> times each step.
   /// </summary>
   /// <param name="work">The work, given the arguments as an <see cref="IMcpExpandableTool"/> expanded them.</param>
   /// <remarks>
   ///   refactor: the call's lifetime, its <see cref="McpToolExecution"/> and its <see cref="ToolCallRecord"/> travel
   ///   together through <see cref="RunAsync"/>, <see cref="AsACallOfItsOwn"/>, this and <see cref="Work"/>, and into
   ///   <see cref="IMcpEditBatchTool.RunTheBatch"/>: seven parameters here. A type for a call under way should hold
   ///   them, each edit of a batch being one of its own with the batch's lifetime and execution. To do once the time
   ///   budget for batch renames has merged, which changes <see cref="IMcpEditBatchTool.RunTheBatch"/>'s callers
   ///   (royder-call-timings, 2026-12-03).
   /// </remarks>
   async Task<object> RunInSyncWithDisk(JObject arguments, Lifetime lifetime, McpToolExecution execution, ToolCallRecord record, bool savesTheEdit,
                                        Func<JObject, Task<object>> work, Action<SavedEdit> afterSave = null)
   {
      // Files the caller named, not the ones an expansion added: only those deserve a note of their own.
      var requested = FileArguments.Absolute(arguments, _solution.Root);
      record.NamesFiles(requested.Count);
      if(_tool is IMcpExpandableTool expandable)
         arguments = record.Timed(ToolCallStep.Expand, () => expandable.Expand(arguments));

      var disk = await record.TimedAsync(ToolCallStep.DiskSync,
                                         () => new DiskSync(_solution.Solution, _locks, _solution.Changes, _solution.DiskSyncState)
                                                  .Run(lifetime, execution, FileArguments.Absolute(arguments, _solution.Root), EditsFiles(arguments)))
                             .ConfigureAwait(false);

      var refusal = Refusal(disk, arguments);
      if(refusal != null)
         return record.Answered(new { error = refusal });

      var indexingAsTheWorkBegan = await record.TimedAsync(ToolCallStep.Indexing, () => IndexingAsTheWorkBegins(lifetime)).ConfigureAwait(false);
      if(indexingAsTheWorkBegan && JsonFormat.IsAskedFor(arguments))
         return record.Answered(new { error = "The solution is still loading or being indexed, so the answer could miss symbols. Ask again when GET /health says indexing is false." });

      var saves = savesTheEdit && EditsFiles(arguments);
      var unsavedBefore = saves ? await record.TimedAsync(ToolCallStep.Save, () => _unsaved.Now(lifetime)).ConfigureAwait(false) : null;
      var result = record.Answered(await record.TimedAsync(ToolCallStep.Work, () => work(arguments)).ConfigureAwait(false));
      var saved = unsavedBefore == null
                     ? SavedEdit.Nothing
                     : await record.TimedAsync(ToolCallStep.Save, () => _unsaved.SaveThoseUnsavedSince(unsavedBefore, lifetime)).ConfigureAwait(false);
      afterSave?.Invoke(saved);
      var moved = _tool is IMcpFileMovingTool mover && saves
                     ? await record.TimedAsync(ToolCallStep.FileMoves,
                                               () => new FileMoves(_solution.Solution, _locks).Make(mover.FileMoves, saved.NotSaved, lifetime, execution, _solution.Root))
                                   .ConfigureAwait(false)
                     : [];

      return WithNotes(result, [.. moved, .. Notes(disk, requested, indexingAsTheWorkBegan, saved)], JsonFormat.IsAskedFor(arguments));
   }

   /// <summary>The tool's work, on the thread and under the lock its kind asks for.</summary>
   Task<object> Work(JObject arguments, Lifetime lifetime, McpToolExecution execution) =>
      _tool switch
      {
         IMcpAsyncTool asyncTool => asyncTool.ExecuteAsync(arguments, execution),
         IMcpMainThreadTool      => execution.OnMainThread(_tool.Name, () => _tool.Execute(arguments)),
         IMcpWriteTool           => WriteAsync(arguments, lifetime),
         _                       => execution.Read(() => _tool.Execute(arguments)),
      };

   Task<object> WriteAsync(JObject arguments, Lifetime lifetime) =>
      _locks.ExecuteOrQueueReadLockAsync(lifetime,
                                         $"DotNetAnalysisAndRefactoringMcp.{_tool.Name}",
                                         () =>
                                         {
                                            object result = null;
                                            _locks.ExecuteWithWriteLock(() =>
                                            {
                                               if(!lifetime.IsAlive)
                                                  throw new OperationCanceledException();

                                               var psiServices = _solution.Solution.GetPsiServices();
                                               psiServices.Files.CommitAllDocuments();
                                               if(_tool is IMcpSelfTransactingWriteTool)
                                               {
                                                  result = _tool.Execute(arguments);
                                               } else
                                               {
                                                  using var transaction = PsiTransactionCookie.CreateAutoCommitCookieWithCachesUpdate(
                                                     psiServices,
                                                     $"DotNetAnalysisAndRefactoringMcp.{_tool.Name}");
                                                  result = _tool.Execute(arguments);
                                               }
                                            });

                                            return result;
                                         });

   /// <summary>
   ///   Whether ReSharper is indexing as the tool's work begins, for longer than
   ///   <see cref="HowLongIndexingAChangeMayTake"/>, which the work waits for it: what the tool reads may then be
   ///   incomplete, and the answer says so.
   /// </summary>
   /// <remarks>
   ///   Not after <see cref="HowLongIndexingAChangeMayTake"/>, the disk sync's reloading a file that was just edited sets
   ///   ReSharper indexing it for tens of milliseconds, and most answers right after an edit had the note. And not as
   ///   the work ends: an edit's own changes, or a dry run's rolling them back, set ReSharper indexing the files they
   ///   changed, and every edit tool's answer had it (both 2026-11-15).
   /// </remarks>
   async Task<bool> IndexingAsTheWorkBegins(Lifetime lifetime) =>
      _indexing.IsRunning && !await _indexing.IsDoneWithin(HowLongIndexingAChangeMayTake, lifetime).ConfigureAwait(false);

   /// <summary>
   ///   Whether this call edits files: an edit tool's, and not a dry run. Such a call saves the documents it changed
   ///   before it answers: Rider saves them a while later, and a build started right after the answer built the text
   ///   before the edit.
   /// </summary>
   bool EditsFiles(JObject arguments) => _tool is IMcpEditTool && arguments["dryRun"]?.Value<bool>() != true;

   /// <summary>Why an edit tool may not run: an edit applied to Rider's old copy of a file would be saved over the newer text on disk.</summary>
   string Refusal(DiskReport disk, JObject arguments)
   {
      if(!EditsFiles(arguments) || (disk.Stale.Count == 0 && disk.Deleted.Count == 0))
         return null;

      var reasons = new List<string>();
      if(disk.Stale.Count > 0)
         reasons.Add("Rider's copy of these files differs from disk (unsaved edits in Rider, or Rider has not reloaded the file yet):"
                   + string.Concat(disk.Stale.Select(x => $"\n  {x}"))
                   + "\nSave or revert unsaved edits in Rider, or re-run in a few seconds.");
      if(disk.Deleted.Count > 0)
         reasons.Add(Deletion(disk.Deleted) + ". Retry the edit.");
      return $"Refused: {_tool.Name} edits Rider's copy of files and saves it.\n" + string.Join("\n", reasons);
   }

   List<string> Notes(DiskReport disk, IReadOnlyList<string> requested, bool indexingAsTheWorkBegan, SavedEdit saved)
   {
      var notes = new List<string>();
      if(disk.Stale.Count > 0)
         notes.Add($"note: Rider's copy of {Listed(disk.Stale)} differs from disk (unsaved edits in Rider, or not "
                 + "reloaded yet); results reflect Rider's copy");
      if(disk.Deleted.Count > 0)
         notes.Add("note: " + Deletion(disk.Deleted));

      var absent = disk.Absent.Where(requested.Contains).ToList();
      if(absent.Count > 0)
         notes.Add($"note: {Listed(absent)} {(absent.Count == 1 ? "is" : "are")} on disk but in no project yet");

      if(saved.NotSaved.Count > 0)
         notes.Add($"note: Rider hadn't saved {Listed([.. saved.NotSaved.Select(it => it.File)])} after this edit yet: a build started before it has reads the text before the edit. "
                 + string.Join("; ", saved.NotSaved.Take(3).Select(it => $"{_solution.Root.Relative(it.File)} differs {it.HowTheFileDiffers}")));

      if(saved.NotTheEditsResult.Count > 0)
         notes.Add($"WARNING: {Listed([.. saved.NotTheEditsResult.Select(it => it.File)])} on disk {(saved.NotTheEditsResult.Count == 1 ? "doesn't" : "don't")} hold this edit's result: "
                 + "Rider applied it to a copy that hadn't taken in a change on disk yet, at the wrong places. Check and fix the file before going on. "
                 + string.Join("; ", saved.NotTheEditsResult.Take(3).Select(it => $"{_solution.Root.Relative(it.File)} differs {it.HowTheFileDiffers}")));

      if(indexingAsTheWorkBegan)
         notes.Add("(index still building — results may be incomplete)");

      if(CorruptedCaches.In(_solution.Solution))
         notes.Add(CorruptedCaches.Warning);

      notes.AddRange(_solution.BuildNotes);
      return notes;
   }

   string Deletion(IReadOnlyList<string> files) =>
      $"{Listed(files)} {(files.Count == 1 ? "was" : "were")} deleted on disk, still in Rider's project model";

   string Listed(IReadOnlyList<string> files)
   {
      const int shown = 3;
      var listed = string.Join(", ", files.Take(shown).Select(_solution.Root.Relative));

      return files.Count > shown ? $"{files.Count} files ({listed}, +{files.Count - shown} more)" : listed;
   }

   /// <summary>
   ///   <paramref name="result"/> with the call's notes: after its text, or in the JSON form, as its <c>notes</c>, so
   ///   that the answer stays one JSON object.
   /// </summary>
   static object WithNotes(object result, List<string> notes, bool asJson)
   {
      if(notes.Count == 0) return result;
      if(asJson && result is not string && JsonOf.Value(result) is JObject json)
      {
         json["notes"] = new JArray(notes);
         return json;
      }

      return $"{JsonOf.Text(result)}\n\n{string.Join("\n", notes)}";
   }
}
