using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.ProjectModel;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   A batch resolves every target in one committed view of the solution. Each rename then goes through the
///   same disk sync, main-thread refactoring and save as an individual call, before the next rename starts.
/// </summary>
sealed class RenameBatch(ISolution solution, RenameSymbolTool tool, JObject arguments)
{
   public const int MaximumSize = 16;
   readonly List<BatchRenameTarget> _targets = [];
   readonly Dictionary<string, string> _renamedFiles = new(StringComparer.OrdinalIgnoreCase);
   bool _previousSaveFailed;

   public async Task<object> Run(McpToolExecution execution, Func<JObject, Func<object>, Task<object>> runItem)
   {
      if(arguments["renames"] is not JArray { Count: > 0 and <= MaximumSize })
         return new { error = $"'renames' must be an array of 1 to {MaximumSize} items. No renames were applied." };

      var batch = ToolBatch.Of(arguments, "renames", "newName");
      var prepared = await execution.OnMainThread(tool.Name, () => batch.Items.Select(it => (Item: it, Target: it.Isolated(() => Resolve(it.Arguments)))).ToList())
                                    .ConfigureAwait(false);
      var answers = new List<string>(prepared.Count);
      foreach(var (item, target) in prepared)
      {
         var answer = target;
         if(target is BatchRenameTarget resolved)
            answer = _previousSaveFailed
                        ? "Not attempted: check the files reported by the earlier rename before continuing."
                        : await runItem(CurrentArguments(item.Arguments), () => item.Isolated(() => Apply(resolved, item.Arguments))).ConfigureAwait(false);
         answers.Add(item.Section(answer));
      }
      return string.Join("\n\n", answers);
   }

   object Resolve(JObject item)
   {
      // Only the call may choose whether to edit or preview, including for a client that bypasses schema validation.
      item["dryRun"] = arguments["dryRun"]?.Value<bool>() ?? false;
      item["applyDespiteConflicts"] = arguments["applyDespiteConflicts"]?.Value<bool>() ?? false;
      var (element, error) = tool.Resolve(item);
      if(error != null) return error;
      var target = new BatchRenameTarget(element);
      _targets.Add(target);
      return target;
   }

   JObject CurrentArguments(JObject item)
   {
      var current = (JObject)item.DeepClone();
      if(item["filePath"]?.ToString() is {} path && SolutionRoot.Of(solution).Absolute(path) is {} absolute
         && _renamedFiles.TryGetValue(absolute, out var renamed)) current["filePath"] = renamed;
      return current;
   }

   object Apply(BatchRenameTarget target, JObject item)
   {
      foreach(var pending in _targets) pending.RebindAfterFileRename(solution);
      return target.Current is {} element
                ? tool.Rename(element, item, Follow)
                : new { error = $"The previously resolved symbol '{target.OriginalName}' is no longer available to rename." };
   }

   void Follow(RenamedFile file)
   {
      foreach(var earlier in _renamedFiles.Where(it => string.Equals(it.Value, file.From, StringComparison.OrdinalIgnoreCase)).ToList())
         _renamedFiles[earlier.Key] = file.To;
      _renamedFiles[file.From] = file.To;
      foreach(var target in _targets) target.Follow(file);
   }

   public void AfterSave(SavedEdit saved) => _previousSaveFailed = saved.NotSaved.Count > 0 || saved.NotTheEditsResult.Count > 0;
}
