#nullable enable
using System;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.Lifetimes;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches;

/// <summary>
///   A batch item's refactoring and its save. Keeps the refactoring's answer even when a later step fails,
///   so the caller learns which files Rider changed and whether it could verify the save.
/// </summary>
sealed class PreparedRename(BatchRenameTarget target, Func<object> refactor) : IBatchedEdit
{
   readonly BatchRenameTarget _target = target;
   readonly Func<object> _refactor = refactor;
   object? _answerBeforeSaving;
   bool _started;

   public JObject Arguments => _target.Arguments;
   public bool SaveUnverified { get; private set; }

   public object Apply()
   {
      _started = true;
      return _answerBeforeSaving = _refactor();
   }

   public void AfterSave(SavedEdit saved) => SaveUnverified = saved.NotSaved.Count > 0 || saved.NotTheEditsResult.Count > 0;

   public async Task<object> Run(Func<IBatchedEdit, Task<object>> run, Lifetime lifetime)
   {
      try { return await run(this).ConfigureAwait(false); }
      catch(Exception exception) when(lifetime.IsAlive)
      {
         var failure = ToolFailure.Logged(exception, _target.OriginalName);
         if(!_started) return $"Not attempted: {failure}";
         SaveUnverified = true;
         var outcome = _answerBeforeSaving == null ? "The refactoring started." : ToolText.Of(_answerBeforeSaving);
         return $"{outcome}\nWARNING: Could not verify the files on disk. {failure}";
      }
   }
}
