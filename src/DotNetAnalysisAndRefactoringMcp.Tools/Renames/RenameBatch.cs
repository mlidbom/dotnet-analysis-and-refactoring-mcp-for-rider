using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   A batch resolves every target in one committed view of the solution. Each rename then goes through the
///   same disk sync, main-thread refactoring and save as an individual call, before the next rename starts.
/// </summary>
sealed class RenameBatch(ISolution solution, RenameSymbolTool tool, JObject arguments)
{
   readonly ISolution _solution = solution;
   readonly RenameSymbolTool _tool = tool;
   readonly JObject _arguments = arguments;

   public const int MaximumSize = 16;
   readonly List<BatchRenameTarget> _targets = [];

   public async Task<object> Run(McpToolExecution execution, Lifetime lifetime, Func<PreparedRename, Task<object>> runItem)
   {
      if(_arguments["renames"] is not JArray { Count: > 0 and <= MaximumSize })
         return new { error = $"'renames' must be an array of 1 to {MaximumSize} items. No renames were applied." };

      var batch = ToolBatch.Of(_arguments, "renames", "newName");
      var prepared = await execution.OnMainThread(_tool.Name, () => batch.Items.Select(it => (Item: it, Target: it.Isolated(() => Resolve(it.Arguments)))).ToList())
                                    .ConfigureAwait(false);
      var answers = new List<string>(prepared.Count);
      var saveUnverified = false;
      foreach(var (item, target) in prepared)
      {
         var answer = target;
         if(target is BatchRenameTarget resolved)
         {
            if(saveUnverified)
               answer = "Not attempted: check the files reported by the earlier rename before continuing.";
            else
            {
               var rename = new PreparedRename(resolved, () => item.Isolated(() => Apply(resolved)));
               answer = await rename.Run(runItem, lifetime).ConfigureAwait(false);
               saveUnverified = rename.SaveUnverified;
            }
         }
         answers.Add(item.Section(answer));
      }
      return string.Join("\n\n", answers);
   }

   object Resolve(JObject item)
   {
      // Only the call may choose whether to edit or preview, including for a client that bypasses schema validation.
      item["dryRun"] = _arguments["dryRun"]?.Value<bool>() ?? false;
      item["applyDespiteConflicts"] = _arguments["applyDespiteConflicts"]?.Value<bool>() ?? false;
      var (element, error) = _tool.Resolve(item);
      if(error != null) return error;
      var target = new BatchRenameTarget(_solution, element, item);
      _targets.Add(target);
      return target;
   }

   object Apply(BatchRenameTarget target)
   {
      foreach(var pending in _targets) pending.BeforeEdit(_solution);
      try
      {
         return target.Current() is {} element
                   ? _tool.Rename(element, target.Arguments, Follow)
                   : new { error = $"The previously resolved symbol '{target.OriginalName}' is no longer available to rename." };
      }
      finally
      {
         foreach(var pending in _targets) pending.AfterEdit();
      }
   }

   void Follow(RenamedFile file)
   {
      foreach(var target in _targets) target.Follow(file);
   }
}
