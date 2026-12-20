#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.Lifetimes;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches;

/// <summary>
///   A batch item's refactoring and its save. Whether the save verified the files on disk, which ToolCall tells it,
///   a failure to save them included, decides whether the batch goes on (<see cref="SaveUnverified"/>). Keeps the
///   refactoring's answer when another step after it fails, so the caller learns which files Rider changed.
/// </summary>
sealed class PreparedRename(BatchRenameTarget target, Func<object> refactor) : IBatchedEdit
{
   readonly BatchRenameTarget _target = target;
   readonly Func<object> _refactor = refactor;
   object? _answerBeforeSaving;
   bool _started;
   bool _writingFailed;

   public JObject Arguments => _target.Arguments;
   public IReadOnlyCollection<string> DestinationFolders(JObject arguments) => _target.DestinationFolders;

   /// <summary>Whether the files on disk may not hold this rename: <see cref="RenameBatch"/> then attempts none of the later ones.</summary>
   public bool SaveUnverified { get; private set; }

   public object Apply()
   {
      _started = true;
      return _answerBeforeSaving = _refactor();
   }

   public void AfterSave(SavedEdit saved)
   {
      SaveUnverified = !saved.Verified;
      _writingFailed = saved.NotSaved.Count > 0;
   }

   public async Task<object> Run(Func<IBatchedEdit, Task<object>> run, Lifetime lifetime)
   {
      try
      {
         var answer = await run(this).ConfigureAwait(false);
         if(!_writingFailed || _target.BeforeRename is not {} retry) return answer;
         return $"{ToolText.Of(answer)}\nIf the declaration still has its old spelling at this position, send it again as {retry.ToString(Formatting.None)}";
      }
      // One rename of the batch: its failure is its answer, and RenameBatch stops the later ones when it may have landed.
      // Once the call's lifetime has ended, as at its timeout, the failure is the whole call's, which ToolCall answers.
      catch(Exception exception) when(lifetime.IsAlive)
      {
         var failure = ToolFailure.Logged(exception, _target.OriginalName);
         if(!_started) return $"Not attempted: {failure}";
         SaveUnverified = true;
         var outcome = _answerBeforeSaving switch
         {
            null => "The refactoring started.",
            EditWithFileMoves pending => pending.Answer(),
            _ => ToolText.Of(_answerBeforeSaving)
         };
         return $"{outcome}\nWARNING: Could not verify the files on disk. {failure}";
      }
   }
}
