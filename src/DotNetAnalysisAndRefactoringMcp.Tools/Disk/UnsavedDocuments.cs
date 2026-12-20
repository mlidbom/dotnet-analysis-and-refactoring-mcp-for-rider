using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.Application.Threading;
using JetBrains.DocumentManagers.impl;
using JetBrains.DocumentModel;
using JetBrains.DocumentModel.Storage;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.Util;
using JetBrains.Util.Logging;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   The documents of a solution whose text differs from their files on disk until Rider saves them, such as those an
///   edit tool changed: Rider saves those a while later, so a build started right after the edit would build the old
///   text.
/// </summary>
/// <remarks>
///   <para>
///     Rider's frontend owns a document's text and saves it: Rider's backend saves a document by asking the frontend
///     to (<c>RiderDocumentOperationsImpl.SaveDocument</c>, through the protocol's <c>SaveFiles</c>), and it is saved
///     once the frontend has written it. Its <c>SaveDocumentAsync</c> waits for that, and could replace the waiting
///     here since the plugin builds against the 2026.3 SDK, which has it. Not tried yet.
///   </para>
///   <para>
///     Unsaved means that the text on disk differs, by <see cref="DiskText"/>. Rider's own <c>IsDocumentUnsaved</c>
///     still said so of a document 10 s after the frontend had written it (2026-11-15), so it only picks the documents
///     to compare.
///   </para>
/// </remarks>
sealed class UnsavedDocuments
{
   static readonly ILogger Log = Logger.GetLogger<UnsavedDocuments>();
   static readonly TimeSpan HowLongSavingMayTake = TimeSpan.FromSeconds(10);

   /// <summary>
   ///   How long Rider's own save of what a refactoring changed may take, which Rider sends right after its transaction,
   ///   before the call saves what it left. Rider's own landed within 50 ms, in the logs of 2026-11-15. And how long a
   ///   file holding another text than the edit gave Rider's copy must keep it before the call says so.
   /// </summary>
   /// <remarks>
   ///   <para>
   ///     A second save, sent 2 ms after Rider's own, had the file written twice in a row, and Rider, reloading it from
   ///     disk meanwhile, was left with an empty copy of it, in 2 of 50 moves (2026-11-15). The empty copy stayed until
   ///     the next call's disk sync reloaded it, and the call waited <see cref="HowLongSavingMayTake"/> for nothing.
   ///   </para>
   ///   <para>
   ///     A file can hold another text for a moment while Rider saves it: in <c>tests/live_save_window.py</c> on
   ///     2026-12-03, the first rename's file held a text that was neither the one before the rename nor the rename's for
   ///     46 ms, and then the rename's.
   ///   </para>
   /// </remarks>
   static readonly TimeSpan HowLongRidersOwnSaveMayTake = TimeSpan.FromMilliseconds(500);
   static readonly TimeSpan BetweenChecks = TimeSpan.FromMilliseconds(50);

   readonly ISolution _solution;
   readonly DocumentOperationsImpl _operations;
   readonly IShellLocks _locks;
   readonly Reconciliation _reconciliation;

   public UnsavedDocuments(ISolution solution)
   {
      _solution = solution;
      _operations = (DocumentOperationsImpl)solution.GetComponent<IDocumentStorageHelpers>();
      _locks = solution.Locks;
      _reconciliation = new Reconciliation(solution, solution.Locks);
   }

   /// <summary>
   ///   The documents now, before an edit: those unsaved, which its saving leaves alone, and from now on a record of those
   ///   the edit changes, which <see cref="SaveThoseUnsavedSince"/> saves.
   /// </summary>
   public async Task<DocumentsOfAnEdit> Now(Lifetime lifetime) =>
      new([.. (await UnsavedOf(() => _operations.GetUnsavedDocuments(), lifetime).ConfigureAwait(false)).Select(it => it.Document)], _solution, lifetime);

   /// <summary>
   ///   Saves the documents the edit changed since <paramref name="edit"/>, and those unsaved now that weren't then,
   ///   and returns once Rider's frontend has saved them or Royder has tried to complete failed writes
   ///   after <see cref="HowLongSavingMayTake"/>. What Rider saves by itself, until
   ///   <see cref="HowLongRidersOwnSaveMayTake"/> passes with none of them saved, isn't saved again. A saved file that
   ///   doesn't hold the text the edit gave Rider's copy is returned too: see <see cref="FileNotTheEditsResult"/>.
   /// </summary>
   /// <remarks>
   ///   Not those unsaved before: their unsaved text is someone's work in progress, such as Magnus's typing in Rider,
   ///   which is his to save.
   /// </remarks>
   public async Task<SavedEdit> SaveThoseUnsavedSince(DocumentsOfAnEdit edit, Lifetime lifetime)
   {
      var saving = Stopwatch.StartNew();
      var editsTexts = edit.ChangedByIt();
      var unsavedNow = await UnsavedOf(() => _operations.GetUnsavedDocuments(), lifetime).ConfigureAwait(false);
      var edited = editsTexts.Keys.Union(unsavedNow.Select(it => it.Document))
                             .Where(it => !edit.UnsavedAsItBegan.Contains(it) && HasItsFile(it))
                             .ToDictionary(it => it, it => new FileSave(it, EditsText(it)));
      var leftByRider = await UnsavedAfter(edited, [.. edited.Keys], HowLongRidersOwnSaveMayTake, saving, lifetime).ConfigureAwait(false);
      var unsaved = leftByRider.Count == 0 || saving.Elapsed >= HowLongSavingMayTake
                       ? leftByRider
                       : await SavedByTheFrontend(edited, leftByRider, saving, lifetime).ConfigureAwait(false);

      var saved = edited.Where(it => unsaved.All(notSaved => notSaved.Document != it.Key)).Select(it => it.Value).ToList();
      var (notWritten, notTheEditsResult) = await FilesStillMissingTheEdit(saved, saving, lifetime).ConfigureAwait(false);
      if(unsaved.Count == 0 && notWritten.Count == 0) return new SavedEdit([], notTheEditsResult);

      var pending = unsaved.Select(it => edited[it.Document]).Concat(notWritten).ToList();
      return await RecoverWrites(pending, edited.Values, editsTexts, notTheEditsResult, lifetime).ConfigureAwait(false);

      // The text the edit gave the document as it made it, or else the document's text now: one unsaved that ReSharper
      // reported no change to.
      string EditsText(IDocument document) =>
         editsTexts.TryGetValue(document, out var change) ? change.After : unsavedNow.First(it => it.Document == document).Text;
   }

   /// <summary>
   ///   A document can look saved while its file still lacks the edit, or stay marked unsaved after
   ///   the frontend stopped trying. Reconcile only the copies that still hold our own unsaved edit
   ///   or have no unsaved changes at all.
   /// </summary>
   async Task<SavedEdit> RecoverWrites(List<FileSave> pending, IEnumerable<FileSave> edited,
                                       Dictionary<IDocument, DocumentEdit> changes, List<FileNotTheEditsResult> different, Lifetime lifetime)
   {
      var reasons = new Dictionary<FileSave, string>();
      foreach(var save in pending)
      {
         lifetime.ThrowIfNotAlive();
         if(DiskText.Holds(save.File, save.EditsText)) continue;
         reasons[save] = changes.TryGetValue(save.Document, out var change)
                            ? FailedWrite.Complete(save.File, change)
                            : "no original text was recorded";
      }

      await _reconciliation.Reconcile(lifetime, () => pending.Select(it => it.Document), changes).ConfigureAwait(false);
      var failed = new List<DocumentNotSaved>();
      var written = new List<string>();
      foreach(var save in edited)
      {
         if(save.HowTheFileDiffers is not {} difference) written.Add(save.File);
         else if(different.All(it => it.File != save.File))
         {
            reasons.TryGetValue(save, out var reason);
            failed.Add(new DocumentNotSaved(save.File, reason ?? difference));
         }
      }
      return failed.Count == 0 ? new SavedEdit([], different) : new SavedEdit(failed, different, FailureAfterTheEdit.WritingFailed(failed, written));
   }

   /// <summary>
   ///   Waits until the file of each of <paramref name="saved"/> holds the text the edit gave Rider's copy, and Rider's
   ///   frontend has let go of it. Returns those whose files don't: as not written yet when
   ///   <see cref="HowLongSavingMayTake"/> passes while the frontend is writing them or hasn't begun, and as not holding
   ///   the edit's result once each has held another text for <see cref="HowLongRidersOwnSaveMayTake"/>.
   /// </summary>
   /// <remarks>
   ///   <para>
   ///     Rider's copy of a document can agree with its file on the text before the edit, as if saved, while the
   ///     frontend hasn't written the edit yet (<see cref="FileSave"/>), and the frontend writes a file empty first
   ///     (<see cref="SafeWrite"/>). Each took longer than <see cref="HowLongRidersOwnSaveMayTake"/> at times, and until
   ///     2026-12-03 such a file was reported as not holding the edit's result after that long: a false WARNING that an
   ///     agent acts on, and a batch of renames stopped at it.
   ///   </para>
   ///   <para>
   ///     The answer waits until the frontend has let go of the file, too: a read right after it that shares the file
   ///     only with readers, such as <see cref="File.ReadAllText(string)"/>, failed while the frontend still wrote it.
   ///   </para>
   /// </remarks>
   /// <param name="saved">The saves of the files Rider saved, as far as their documents tell.</param>
   /// <param name="saving">How long the call has been saving the edit.</param>
   /// <param name="lifetime">The tool call waiting for the save.</param>
   static async Task<(List<FileSave> NotWritten, List<FileNotTheEditsResult> NotTheEditsResult)> FilesStillMissingTheEdit(List<FileSave> saved, Stopwatch saving, Lifetime lifetime)
   {
      while(true)
      {
         var unfinished = saved.Select(it => (Save: it, State: it.Look())).Where(it => it.State != FileSaveState.Done).ToList();
         if(unfinished.All(HeldAnotherTextLongEnough) || saving.Elapsed >= HowLongSavingMayTake)
         {
            var different = unfinished.Select(it => (it.Save, it.State, Difference: it.Save.HowTheFileDiffers)).Where(it => it.Difference != null).ToList();
            return ([.. different.Where(it => it.State != FileSaveState.AnotherText).Select(it => it.Save)],
                    [.. different.Where(it => it.State == FileSaveState.AnotherText).Select(it => new FileNotTheEditsResult(it.Save.File, it.Difference))]);
         }

         saved = [.. unfinished.Select(it => it.Save)];
         await Task.Delay(BetweenChecks, lifetime).ConfigureAwait(false);
      }

      static bool HeldAnotherTextLongEnough((FileSave Save, FileSaveState State) look) =>
         look.State == FileSaveState.AnotherText && look.Save.HowLongItHasHeldAnotherText >= HowLongRidersOwnSaveMayTake;
   }

   /// <summary>Asks the frontend to save what Rider left, and returns those it still hadn't saved after <see cref="HowLongSavingMayTake"/>.</summary>
   async Task<List<(IDocument Document, string Text)>> SavedByTheFrontend(IReadOnlyDictionary<IDocument, FileSave> edited,
                                                                           List<(IDocument Document, string Text)> leftByRider,
                                                                           Stopwatch saving,
                                                                           Lifetime lifetime)
   {
      await OnTheMainThread(lifetime,
                            () =>
                            {
                               foreach(var (document, _) in leftByRider)
                                  _operations.SaveDocument(document);
                               return leftByRider;
                            }).ConfigureAwait(false);

      return await UnsavedAfter(edited, [.. leftByRider.Select(it => it.Document)], HowLongSavingMayTake, saving, lifetime).ConfigureAwait(false);
   }

   /// <summary>
   ///   Those of <paramref name="documents"/> whose files don't hold their text once they all do, or once
   ///   <paramref name="howLong"/> has passed with none of them saved. One whose file holds the text the edit gave it,
   ///   while Rider's copy has gone back to an older one, is reconciled with its file meanwhile.
   /// </summary>
   /// <remarks>
   ///   <para>
   ///     Rider takes in its own save of a document as a change on disk, and at times its copy then goes back to the text
   ///     before the edit while the file gets the edit's, as if it had read the file before the frontend wrote it. Its own
   ///     save was taken in as an external change 102 times in 104 renames in a row, and in one the copy went back
   ///     (<c>tests/live_edit_race.py</c>, 2026-11-24). Until the next call's <see cref="DiskSync"/>
   ///     reconciled it, the PSI had the old text, and a move found the file unsaved and didn't move it.
   ///   </para>
   ///   <para>
   ///     The wait goes on while the saving goes on: until 2026-12-02 it ended <paramref name="howLong"/> after it
   ///     began, and a rename of a namespace in 682 files answered that Rider hadn't saved many of them, which it had a
   ///     little later. Rider's own save of so many takes longer than the half second it was given, too, and the call
   ///     would save the rest a second time as Rider wrote them: see <see cref="HowLongRidersOwnSaveMayTake"/> for what a
   ///     second save did. So it goes on while the frontend is writing one of the files, too, until the call has been
   ///     saving for <see cref="HowLongSavingMayTake"/>: under load a write took longer than half a second
   ///     (<see cref="SafeWrite"/>).
   ///   </para>
   /// </remarks>
   /// <param name="edited">The documents the edit changed, with their saves.</param>
   /// <param name="documents">The documents whose save is still pending.</param>
   /// <param name="howLong">How long to wait without seeing another document saved.</param>
   /// <param name="saving">How long the call has been saving the edit.</param>
   /// <param name="lifetime">The tool call waiting for the save.</param>
   async Task<List<(IDocument Document, string Text)>> UnsavedAfter(IReadOnlyDictionary<IDocument, FileSave> edited, List<IDocument> documents, TimeSpan howLong, Stopwatch saving, Lifetime lifetime)
   {
      var waiting = Stopwatch.StartNew();
      var deadline = howLong;
      var fewestUnsaved = int.MaxValue;
      while(true)
      {
         var unsaved = await UnsavedOf(() => documents, lifetime).ConfigureAwait(false);
         if(unsaved.Count == 0) return unsaved;
         if(unsaved.Count < fewestUnsaved || OneIsBeingWritten(unsaved))
         {
            fewestUnsaved = Math.Min(fewestUnsaved, unsaved.Count);
            deadline = waiting.Elapsed + howLong;
         }
         else if(waiting.Elapsed >= deadline)
            return unsaved;

         var wentBack = unsaved.Where(it => DiskText.Holds(it.Document.Moniker, edited[it.Document].EditsText)).Select(it => it.Document).ToList();
         if(wentBack.Count > 0)
         {
            Log.Warn($"Rider's copy of {string.Join(", ", wentBack.Select(it => it.Moniker))} went back to an older text after the edit, which its file holds: reconciling it with disk.");
            await _reconciliation.Reconcile(lifetime, () => wentBack).ConfigureAwait(false);
         }
         await Task.Delay(BetweenChecks, lifetime).ConfigureAwait(false);
      }

      // Not past HowLongSavingMayTake: a copy beside a file that a failed save left behind isn't a save under way.
      bool OneIsBeingWritten(List<(IDocument Document, string Text)> unsaved) =>
         saving.Elapsed < HowLongSavingMayTake && unsaved.Any(it => edited[it.Document].Look() == FileSaveState.Writing);
   }

   /// <summary>
   ///   Whether <paramref name="document"/>'s file is on disk. One whose file isn't, and that was saved before the edit,
   ///   is one whose file the edit renamed, such as a renamed type's: the document of the file's new name holds its text.
   /// </summary>
   /// <remarks>
   ///   Saving the old one waited <see cref="HowLongSavingMayTake"/> for a file that wasn't coming, and then said that Rider
   ///   hadn't saved it (2026-11-15).
   /// </remarks>
   static bool HasItsFile(IDocument document) => File.Exists(document.Moniker);

   /// <summary>
   ///   Those of <paramref name="documents"/> whose files on disk don't hold their text, with that text: the texts are
   ///   taken on the main thread, the files read off it.
   /// </summary>
   async Task<List<(IDocument Document, string Text)>> UnsavedOf(Func<IEnumerable<IDocument>> documents, Lifetime lifetime)
   {
      var texts = await OnTheMainThread(lifetime, () => documents().Select(it => (Document: it, Text: it.GetText())).ToList()).ConfigureAwait(false);
      return [.. texts.Where(it => !DiskText.Holds(it.Document.Moniker, it.Text))];
   }

   /// <summary>Under the read lock on the main thread, where Rider saves documents.</summary>
   Task<T> OnTheMainThread<T>(Lifetime lifetime, Func<T> read) =>
      _locks.ExecuteOrQueueReadLockAsync(lifetime, "DotNetAnalysisAndRefactoringMcp.UnsavedDocuments", read);
}
