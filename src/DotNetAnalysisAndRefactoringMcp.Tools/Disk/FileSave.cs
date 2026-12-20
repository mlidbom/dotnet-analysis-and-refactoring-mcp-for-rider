using System;
using System.Diagnostics;
using JetBrains.DocumentModel;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   Rider's save of the text an edit gave its copy of a document, to the document's file: done once the file holds that
///   text and Rider's frontend has let go of it.
/// </summary>
/// <remarks>
///   <para>
///     Rider's backend asks the frontend to save a document right after an edit, and the frontend writes the file a
///     while later, slowly under load (<see cref="SafeWrite"/>). The file's text before the edit, an empty file and the
///     copy beside it each say that the save hasn't happened yet, or is under way: only another text says that the edit
///     went wrong (<see cref="FileNotTheEditsResult"/>).
///   </para>
///   <para>
///     Meanwhile Rider's copy can go back to the file's text before the edit, so that the document no longer looks
///     unsaved: in <c>tests/live_save_window.py</c> on 2026-12-03, Rider's backend took in a change on disk from the
///     save before, and the frontend wrote the edit 0.8 s after the call began, after Royder had warned that the file
///     didn't hold it. Only the text the edit gave Rider's copy tells whether the file holds the edit.
///   </para>
/// </remarks>
sealed class FileSave
{
   readonly DiskText _textBefore;
   readonly Stopwatch _sinceItHeldTheOtherText = new();
   DiskText _otherText;

   /// <param name="document">The edited document whose file we check before and after the save.</param>
   /// <param name="editsText">The text the edit gave Rider's copy of the document.</param>
   public FileSave(IDocument document, string editsText)
   {
      Document = document;
      File = document.Moniker;
      EditsText = editsText;
      _textBefore = DiskText.Now(File);
   }

   public IDocument Document { get; }
   public string File { get; }

   /// <summary>The text the edit gave Rider's copy of the document.</summary>
   public string EditsText { get; }

   /// <summary>Looks at the file on disk: whether the save is done, and if it isn't, why.</summary>
   public FileSaveState Look()
   {
      var underWay = SafeWrite.IsUnderWay(File);
      var onDisk = DiskText.Now(File);
      if(onDisk.Holds(EditsText)) return underWay ? FileSaveState.Writing : FileSaveState.Done;
      if(underWay || onDisk.IsEmpty) return FileSaveState.Writing;
      if(onDisk.IsSameAs(_textBefore)) return FileSaveState.NotBegun;

      if(_otherText == null || !onDisk.IsSameAs(_otherText))
      {
         _otherText = onDisk;
         _sinceItHeldTheOtherText.Restart();
      }
      return FileSaveState.AnotherText;
   }

   /// <summary>
   ///   How long the file has held the other text it held at the last <see cref="Look"/> that found
   ///   <see cref="FileSaveState.AnotherText"/>.
   /// </summary>
   public TimeSpan HowLongItHasHeldAnotherText => _sinceItHeldTheOtherText.Elapsed;

   /// <summary>How the file differs from the edit's text now, or null when it holds it: see <see cref="DiskText.DifferenceFrom"/>.</summary>
   public string HowTheFileDiffers => DiskText.DifferenceOf(File, EditsText);
}
