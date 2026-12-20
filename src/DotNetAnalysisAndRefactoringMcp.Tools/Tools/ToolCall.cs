using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.FileErrors;
using DotNetAnalysisAndRefactoringMcp.Serving;
using DotNetAnalysisAndRefactoringMcp.ToolCallRecords;
using DotNetAnalysisAndRefactoringMcp.Tools.Json;
using JetBrains.Application.Threading;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Daemon;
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
sealed class ToolCall(IMcpSolution solution, IMcpTool tool, CallersDeadline deadline, FaultsForSpecifications faults)
{
   /// <summary>How long a call may take before it is answered with a timeout, and its work is asked to stop.</summary>
   public const int TimeoutSeconds = 120;

   /// <summary>How long ReSharper's indexing of the files a change touched may take before the call begins anyway.</summary>
   static readonly TimeSpan HowLongIndexingAChangeMayTake = TimeSpan.FromSeconds(1);

   /// <summary>How long a read waits for Rider's source generators to catch up with a change before it begins anyway, with a note.</summary>
   static readonly TimeSpan HowLongSourceGeneratorsMayTake = TimeSpan.FromSeconds(2);

   static readonly ILogger Log = Logger.GetLogger<ToolCall>();

   readonly IShellLocks _locks = solution.Solution.GetComponent<IShellLocks>();
   readonly Indexing _indexing = new(solution.Solution);
   readonly UnsavedDocuments _unsaved = new(solution.Solution);
   readonly IMcpSolution _solution = solution;
   readonly IMcpTool _tool = tool;
   readonly CallersDeadline _deadline = deadline;
   readonly FaultsForSpecifications _faults = faults;

   /// <summary>The tool's answer to <paramref name="arguments"/>, as text. The call's <see cref="ToolCallRecord"/> is appended before it returns.</summary>
   /// <exception cref="UnfinishedEdit">An edit's call that ended before its edit did.</exception>
   public string Answer(JObject arguments)
   {
      var record = ToolCallRecord.OfACall(_solution, _tool);
      return record.Records(() => AnswerAsync(arguments, record)).GetAwaiter().GetResult();
   }

   /// <summary>
   ///   The answer, once the work is done, or once it has run out of time. An edit that Rider hasn't begun on its main
   ///   thread by <see cref="CallersDeadline.EditMustBeginWithin"/> is cancelled, and never begins. One it has begun goes
   ///   on, and is answered as still being applied if it hasn't ended by <see cref="TimeoutSeconds"/>: it may still land.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-03 an edit that ran out of time was answered as having timed out, like a read, while Rider could
   ///   still begin it, or was still applying it. On 2026-12-02 a rename's call so answered after 120 seconds while the
   ///   rename hung on Rider's main thread for four minutes, waiting for Rider's frontend: it could have landed over
   ///   what the agent did after.
   /// </remarks>
   async Task<string> AnswerAsync(JObject arguments, ToolCallRecord record)
   {
      using var request = Lifetime.Define(_solution.Lifetime, $"DotNetAnalysisAndRefactoringMcp.{_tool.Name}");
      var execution = new McpToolExecution(request.Lifetime, _locks, _solution.Solution, _faults, _deadline, record);
      var task = RunAsync(arguments, execution, record);
      // A call that times out goes on until it notices its lifetime ended, on the build it started on.
      var running = _solution.KeepTheBuildLoaded();
      _ = task.ContinueWith(_ => running.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

      var edit = EditCallOf(arguments);
      if(edit != null && !await task.EndsWithin(EditMustBeginWithin - record.SinceItBegan).ConfigureAwait(false) && execution.CancelUnlessBegunOnTheMainThread())
      {
         // DiskSync.WaitForReload may still be polling. Terminating the request completes pending rescans by cancellation.
         var frontendNotAnswering = execution.Rescans.AllStillUnanswered;
         request.Terminate();
         // It ended as it was cancelled, without Rider's main thread: such as refused, for a file Rider hadn't reloaded.
         if(task is { IsCompleted: true, IsFaulted: false, IsCanceled: false })
            return JsonOf.Text(await task.ConfigureAwait(false));

         LogWhenItFails(task, "being cancelled before it began");
         var cancelled = $"Cancelled: Rider hadn't begun this edit {Seconds(record.SinceItBegan)} after Royder took up the call, and now never will: "
                       + "nothing was changed. ";
         if(frontendNotAnswering) throw UnfinishedEdit.FrontendNotAnswering(cancelled);
         throw new UnfinishedEdit(EditCall.CancelledBeforeItBegan, cancelled + "Rider is busy. Try again in a minute.");
      }

      if(!await task.EndsWithin(_faults.Timeout - record.SinceItBegan).ConfigureAwait(false))
      {
         request.Terminate();
         LogWhenItFails(task, "timing out");
         if(edit != null)
            throw new UnfinishedEdit(EditCall.StillBeingApplied,
                                     $"Rider began this edit and is still applying it, {Seconds(record.SinceItBegan)} after Royder took up the call. It may still land, "
                                   + $"{edit.WhereItMayLand(_solution.Root.Relative)}: nothing in Royder can stop it in this Rider. Change none of those files "
                                   + "until it has landed, and before repeating it, check whether it did (git status).");

         throw new TimeoutException($"Timed out after {Seconds(_faults.Timeout)} processing '{_tool.Name}'. "
                                  + "The IDE may be busy indexing or performing another operation.");
      }

      return JsonOf.Text(await task.ConfigureAwait(false));
   }

   /// <summary>
   ///   How long after the call's beginning an edit not begun on Rider's main thread is cancelled: by the caller's deadline
   ///   (<see cref="CallersDeadline.EditMustBeginWithin"/>), or a specification's shorter timeout.
   /// </summary>
   TimeSpan EditMustBeginWithin => _deadline.EditMustBeginWithin < _faults.Timeout ? _deadline.EditMustBeginWithin : _faults.Timeout;

   /// <summary>Logs the failure of the call's work, which goes on after the call was answered <paramref name="after"/>.</summary>
   void LogWhenItFails(Task task, string after) =>
      // As text: an exception kept keeps loaded every build its stack trace runs through.
      _ = task.ContinueWith(completed => Log.Warn($"DotNetAnalysisAndRefactoringMcp: '{_tool.Name}' failed after {after}: {completed.Exception}"),
                            CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted,
                            TaskScheduler.Default);

   static string Seconds(TimeSpan time) => $"{time.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s";

   Task<object> RunAsync(JObject arguments, McpToolExecution execution, ToolCallRecord record)
   {
      var readiness = new ReadinessForAnEdit(_solution, execution, record, EditMustBeginWithin, _faults);
      if(_tool is not IMcpEditBatchTool batching || !batching.IsABatch(arguments))
         return RunInSyncWithDisk(arguments, execution, record, readiness, savesTheEdit: true, work: synced => Work(synced, execution));

      var time = new BatchTimeBudget(record, _deadline);
      if(time.AllowsNoEdit)
         return EditsFiles(arguments)
                   ? Task.FromException<object>(new UnfinishedEdit(EditCall.CancelledBeforeItBegan, time.NoEditCanStart))
                   : Task.FromResult(record.Answered(new { error = time.NoEditCanStart }));

      // The batch's edits each save themselves, as calls of their own.
      return RunInSyncWithDisk(arguments, execution, record, readiness, savesTheEdit: false,
                               work: synced => batching.RunTheBatch(synced, execution, time, edit => AsACallOfItsOwn(edit, execution, record, readiness)));
   }

   /// <summary>
   ///   An edit of an <see cref="IMcpEditBatchTool"/>'s batch, run as a call of its own would be, with a record of its own,
   ///   which names the <paramref name="batch"/>'s.
   /// </summary>
   Task<object> AsACallOfItsOwn(IBatchedEdit edit, McpToolExecution execution, ToolCallRecord batch, ReadinessForAnEdit readiness)
   {
      var record = batch.OfItsNextEdit();
      return record.Records(() => RunInSyncWithDisk(edit.Arguments, execution, record, readiness, savesTheEdit: true,
                                                    work: _ => execution.OnMainThread(_tool.Name, edit.Apply), edit));
   }

   /// <summary>
   ///   A call's flow around its <paramref name="work"/>, which is given the <paramref name="given"/> arguments as an
   ///   <see cref="IMcpExpandableTool"/> expands them: the disk sync before it, a refusal of an edit on a stale file, the
   ///   wait until Rider is ready for the work (<paramref name="readiness"/>), the save of what it edited, when
   ///   <paramref name="savesTheEdit"/>, and the notes a caller should know of. The <paramref name="record"/> times each
   ///   step.
   /// </summary>
   async Task<object> RunInSyncWithDisk(JObject given, McpToolExecution execution, ToolCallRecord record, ReadinessForAnEdit readiness, bool savesTheEdit,
                                        Func<JObject, Task<object>> work, IBatchedEdit batchItem = null)
   {
      var lifetime = execution.Lifetime;
      // Files the caller named, not the ones an expansion added: only those deserve a note of their own.
      var requested = FileArguments.Absolute(given, _solution.Root);
      record.NamesFiles(requested.Count);
      var arguments = _tool is IMcpExpandableTool expandable ? record.Timed(ToolCallStep.Expand, () => expandable.Expand(given)) : given;

      var edits = EditsFiles(arguments);
      var inspecting = _tool is InspectCodeTool;
      TimeSpan? readBudget = inspecting ? InspectCodeTool.HowLongInspectingMayTake(execution) : null;
      if(readBudget == TimeSpan.Zero)
         return record.Answered(InspectCodeTool.CannotInspect(arguments, "The deadline left no time to inspect."));

      using var suspension = _faults.HoldSolutionAnalysis && inspecting ? DaemonBase.GetInstance(_solution.Solution).Suspend() : null;
      var modelBehind = _tool is not ReloadProjectsTool
                     && !await record.TimedAsync(ToolCallStep.DiskSync, () => readiness.ProjectModelCaughtUp(edits, readBudget)).ConfigureAwait(false);
      if(inspecting && modelBehind)
         return record.Answered(InspectCodeTool.CannotInspect(arguments, "Rider is still loading the project model."));

      var sync = new DiskSync(_solution.Solution, _locks, _solution.Changes, _solution.DiskSyncState);
      var disk = await record.TimedAsync(ToolCallStep.DiskSync, () => readiness.CheckFiles(sync, FileArguments.Absolute(arguments, _solution.Root), edits))
                             .ConfigureAwait(false);

      var refusal = Refusal(disk, arguments);
      if(refusal != null)
         return record.Answered(new { error = refusal });

      if(edits)
         await record.TimedAsync(ToolCallStep.DiskSync, () => readiness.UntilTheFrontendHasAnswered(disk)).ConfigureAwait(false);

      // An edit waits until ReSharper is done, or is cancelled: one begun while it indexes can miss what changed.
      var indexingAsTheWorkBegan = edits
                                      ? await record.TimedAsync(ToolCallStep.Indexing, () => readiness.UntilIndexed(_indexing)).ConfigureAwait(false)
                                      : await record.TimedAsync(ToolCallStep.Indexing, () => IndexingAsTheWorkBegins(lifetime)).ConfigureAwait(false);
      var sourceGeneratorsBehind = !edits && !await record.TimedAsync(ToolCallStep.Indexing, () => SourceGeneratorReadiness.CaughtUpWithin(_solution.Solution, HowLongSourceGeneratorsMayTake, lifetime))
                                                             .ConfigureAwait(false);
      if(indexingAsTheWorkBegan && JsonFormat.IsAskedFor(arguments))
         return record.Answered(new { error = "The solution is still loading or being indexed, so the answer could miss symbols. Ask again when GET /health says indexing is false." });

      if(_tool is IMcpMainThreadTool)
         await record.TimedAsync(ToolCallStep.ModuleReferences, () => readiness.UntilTheModuleReferencesAreComputed(arguments, edits)).ConfigureAwait(false);

      if(suspension != null)
         await execution.OnMainThread(_tool.Name, () =>
         {
            SolutionAnalysisService.GetInstance(_solution.Solution).AllFilesAnalyzed();
            return true;
         }).ConfigureAwait(false);

      var saves = savesTheEdit && edits;
      if(saves && (batchItem ?? _tool as IFileDestinations) is {} destinations)
         await record.TimedAsync(ToolCallStep.DiskSync, () => readiness.RescanDestinations(destinations, arguments)).ConfigureAwait(false);

      var edit = saves ? await record.TimedAsync(ToolCallStep.Save, () => _unsaved.Now(lifetime)).ConfigureAwait(false) : null;
      var check = saves ? new ErrorsOfEdit(_solution.Solution, _faults.ErrorCheckBudget) : null;
      object result;
      execution.ErrorCheck = check;
      try
      {
         result = record.Answered(await record.TimedAsync(ToolCallStep.Work, () => work(arguments)).ConfigureAwait(false));
      }
      finally
      {
         execution.ErrorCheck = null;
         if(check != null) record.Took(ToolCallStep.ErrorCheck, check.Elapsed);
      }
      var pending = result as EditWithFileMoves;
      var (saved, moved) = edit == null ? (SavedEdit.Nothing, []) : await SavedAndMoved(edit, execution, record, pending).ConfigureAwait(false);
      batchItem?.AfterSave(saved);

      var notes = Notes(disk, requested, indexingAsTheWorkBegan, sourceGeneratorsBehind, modelBehind, saved);
      if(check != null) notes.AddRange(check.Warnings(_solution.Root, pending?.Moves ?? (_tool as IMcpFileMovingTool)?.FileMoves));
      return WithNotes(pending?.Answer() ?? result, [.. moved, .. notes], JsonFormat.IsAskedFor(arguments) || saves);
   }

   /// <summary>
   ///   What became of the files <paramref name="edit"/> changed: saved, and moved where the tool moves them, with what
   ///   became of each move. Rider has applied the edit by then, so a failure in either is the saved edit's
   ///   <see cref="SavedEdit.Failure"/>, which the answer warns of, with the edit's result: as the tool's error, it would
   ///   tell the agent that the edit failed.
   /// </summary>
   async Task<(SavedEdit Saved, List<string> Moved)> SavedAndMoved(DocumentsOfAnEdit edit, McpToolExecution execution, ToolCallRecord record, EditWithFileMoves pending)
   {
      var lifetime = execution.Lifetime;
      var moves = pending?.Moves ?? (_tool as IMcpFileMovingTool)?.FileMoves;
      SavedEdit saved = null;
      try
      {
         if(_faults.FailTheSave)
            throw new InvalidOperationException("the save failed as it began, as the specification's call asked");
         saved = await record.TimedAsync(ToolCallStep.Save, () => _unsaved.SaveThoseUnsavedSince(edit, lifetime)).ConfigureAwait(false);
         var moved = moves == null || saved.Failure != null
                        ? []
                        : await record.TimedAsync(ToolCallStep.FileMoves,
                                                  () => new FileMoves(_solution.Solution).Make(moves, saved, execution, _solution.Root, reportedByEdit: pending != null))
                                      .ConfigureAwait(false);
         return (saved, moved);
      }
      // Once the call's lifetime has ended, as at its timeout, AnswerAsync has answered the edit as still being applied.
      catch(Exception exception) when(lifetime.IsAlive)
      {
         var failure = ToolFailure.Logged(exception, saved == null ? "saving this edit's files" : "moving this edit's files");
         var files = edit.ChangedFiles.Concat(moves?.Select(it => it.To) ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
         return ((saved ?? SavedEdit.Nothing).With(new FailureAfterTheEdit(failure, files)), []);
      }
   }

   /// <summary>The tool's work, on the thread and under the lock its kind asks for.</summary>
   Task<object> Work(JObject arguments, McpToolExecution execution) =>
      _tool switch
      {
         IMcpAsyncTool asyncTool => asyncTool.ExecuteAsync(arguments, execution),
         IMcpMainThreadTool      => execution.OnMainThread(_tool.Name, () => _tool.Execute(arguments)),
         IMcpWriteTool           => execution.UnderTheWriteLock(_tool.Name, _tool is IMcpSelfTransactingWriteTool, () => _tool.Execute(arguments)),
         _                       => execution.Read(() => _tool.Execute(arguments)),
      };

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
   bool EditsFiles(JObject arguments) => EditCallOf(arguments) != null;

   /// <summary>The call, if it edits files: an edit tool's, and not a dry run.</summary>
   EditCall EditCallOf(JObject arguments) => _tool is IMcpEditTool ? EditCall.OfAnEditTool(arguments) : null;

   /// <summary>Why an edit tool may not run: an edit applied to Rider's old copy of a file would be saved over the newer text on disk.</summary>
   string Refusal(DiskReport disk, JObject arguments)
   {
      if(!EditsFiles(arguments) || (disk.Stale.Count == 0 && !disk.NeedsReload))
         return null;

      var reasons = new List<string>();
      if(disk.Stale.Count > 0)
         reasons.Add("Rider's copy of these files differs from disk (unsaved edits in Rider, or Rider has not reloaded the file yet):"
                   + string.Concat(disk.Stale.Select(x => $"\n  {x}"))
                   + "\nSave or revert unsaved edits in Rider, or re-run in a few seconds. In a checkout Royder opened on demand, "
                   + "which no desktop Rider has open, nobody can save them: if it persists, close_worktree and warm_worktree, "
                   + "and Rider reads every file from disk again. reload_projects doesn't.");
      if(disk.Deleted.Count > 0)
         reasons.Add($"{Paths(disk.Deleted)} {(disk.Deleted.Count == 1 ? "was" : "were")} deleted on disk, still in Rider's project model. "
                   + "Restore missing files or remove any explicit includes.");
      if(disk.PendingAdditions.Count > 0)
         reasons.Add($"Rider hasn't finished checking whether these files belong to the solution: {Paths(disk.PendingAdditions)}.");
      if(disk.NeedsReload)
         reasons.Add($"Run reload_projects on {(disk.AffectedProjects.Count > 0 ? Paths(disk.AffectedProjects) : "the affected projects")} before retrying.");
      return $"Refused: {_tool.Name} edits Rider's copy of files and saves it.\n" + string.Join("\n", reasons);

      string Paths(IReadOnlyList<string> files) => string.Join(", ", files.Select(_solution.Root.Relative));
   }

   List<string> Notes(DiskReport disk, IReadOnlyList<string> requested, bool indexingAsTheWorkBegan, bool sourceGeneratorsBehind, bool modelBehind, SavedEdit saved)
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

      if(saved.NotTheEditsResult.Count > 0)
         notes.Add($"WARNING: {Listed([.. saved.NotTheEditsResult.Select(it => it.File)])} on disk {(saved.NotTheEditsResult.Count == 1 ? "doesn't" : "don't")} hold this edit's result: "
                 + "Rider applied it to a copy that hadn't taken in a change on disk yet, at the wrong places. Check and fix the file before going on. "
                 + string.Join("; ", saved.NotTheEditsResult.Take(3).Select(it => $"{_solution.Root.Relative(it.File)} differs {it.HowTheFileDiffers}")));

      if(saved.Failure?.Written is {} written)
         notes.Add("WARNING: Rider applied this edit, but writing failed. Check these files before continuing."
                 + string.Concat(saved.NotSaved.Select(it => $"\n  Missing the edit: {_solution.Root.Relative(it.File)} ({it.Reason})"))
                 + string.Concat(written.Select(it => $"\n  Holds the edit: {_solution.Root.Relative(it)}")));
      else if(saved.Failure != null)
         notes.Add($"WARNING: Rider applied this edit, but Royder couldn't verify that the files on disk hold it ({saved.Failure.Line}). "
                 + $"Check {(saved.Failure.Files.Count == 0 ? "the files this answer names" : Listed(saved.Failure.Files))} on disk before going on.");

      if(indexingAsTheWorkBegan)
         notes.Add("(index still building — results may be incomplete)");

      if(modelBehind)
         notes.Add("note: Rider was still loading the project model, including NuGet restores. References may be missing. Ask again once it has finished.");

      if(sourceGeneratorsBehind)
         notes.Add("note: Rider's source generators haven't caught up with the latest changes, so code they generate, such as "
                 + "an Avalonia view's InitializeComponent, may be missing or reported unresolved: ask again in half a minute");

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
