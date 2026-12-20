using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.ProjectModel;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches;

/// <summary>
///   A batch resolves every target in one committed view of the solution. Each rename then goes through the
///   same disk sync, main-thread refactoring and save as an individual call, before the next rename starts.
/// </summary>
/// <remarks>
///   A rename starts only while the <see cref="BatchTimeBudget"/> allows it. Those it doesn't are answered with where
///   they are now, after the renames before them, to send again.
/// </remarks>
sealed class RenameBatch(ISolution solution, RenameSymbolTool tool, JObject arguments)
{
   readonly ISolution _solution = solution;
   readonly RenameSymbolTool _tool = tool;
   readonly JObject _arguments = arguments;

   /// <summary>The most renames a batch takes, so that its answer fits what an MCP client shows its model.</summary>
   /// <remarks>
   ///   For the answer's size, not for time, which the <see cref="BatchTimeBudget"/> bounds. Claude Code passes a model at
   ///   most 25,000 tokens of a call's answer by default, and is said to save an answer of over 50,000 characters to a
   ///   file instead. Measured on 2026-12-03: a parameter's rename answers about 300 characters, so 100 answer about
   ///   30,000, and took 19 to 24 seconds; 300 previews took 6 seconds, and answered 114,000 characters.
   /// </remarks>
   public const int MaximumSize = 100;

   readonly List<BatchRenameTarget> _targets = [];

   public async Task<object> Run(McpToolExecution execution, BatchTimeBudget time, Func<IBatchedEdit, Task<object>> runItem)
   {
      if(_arguments["renames"] is not JArray { Count: > 0 and <= MaximumSize })
         return new { error = $"'renames' must be an array of 1 to {MaximumSize} items. No renames were applied." };

      var batch = ToolBatch.Of(_arguments, "renames", "newName");
      var prepared = await execution.OnMainThread(_tool.Name, () => batch.Items.Select(it => (Item: it, Target: it.Isolated(() => Resolve(it.Arguments)))).ToList())
                                    .ConfigureAwait(false);
      var answers = new object[prepared.Count];
      var outOfTime = new List<(int Index, ToolBatchItem Item, BatchRenameTarget Target)>();
      var saveUnverified = false;
      for(var index = 0; index < prepared.Count; index++)
      {
         var (item, target) = prepared[index];
         answers[index] = target;
         if(target is not BatchRenameTarget resolved) continue;
         if(saveUnverified)
            answers[index] = "Not attempted: check the files reported by the earlier rename before continuing.";
         else if(!time.AllowsAnotherEdit)
            outOfTime.Add((index, item, resolved));
         else
         {
            var rename = new PreparedRename(resolved, () => item.Isolated(() => Apply(resolved)));
            answers[index] = await time.Timed(() => rename.Run(runItem, execution.Lifetime)).ConfigureAwait(false);
            saveUnverified = rename.SaveUnverified;
         }
      }

      if(outOfTime.Count > 0)
      {
         var files = outOfTime.Select(it => it.Target.Site?.File).Where(it => it != null).Distinct(StringComparer.OrdinalIgnoreCase)
                              .ToDictionary(it => it, DiskText.Now, StringComparer.OrdinalIgnoreCase);
         var again = await execution.OnMainThread(_tool.Name, () => outOfTime.Select(it => it.Item.Isolated(() => NotAttemptedInTime(it.Target, files))).ToList())
                                    .ConfigureAwait(false);
         for(var index = 0; index < outOfTime.Count; index++)
            answers[outOfTime[index].Index] = again[index];
      }

      var sections = string.Join("\n\n", prepared.Select((it, index) => it.Item.Section(answers[index])));
      return outOfTime.Count == 0 ? sections : $"{sections}\n\n{time.Stopped(outOfTime.Count, prepared.Count)}";
   }

   /// <summary>The answer of a rename the <see cref="BatchTimeBudget"/> didn't allow, with the item to send it again as.</summary>
   static string NotAttemptedInTime(BatchRenameTarget target, Dictionary<string, DiskText> files) =>
      (target.Site is not {} site || site.Matches(files[site.File])) && target.AsSentAgain() is {} item
         ? $"Not attempted: the batch stopped to answer in time. Send it again as {item.ToString(Formatting.None)}"
         : $"Not attempted: the batch stopped to answer in time. Royder could not verify the position of {target.OriginalName}. Look it up before sending it again.";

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

   object Apply(BatchRenameTarget target) =>
      WithTheSitesTracked(() => target.ForRename() is {} element
                                   ? _tool.Rename(element, target.Arguments, Follow)
                                   : new { error = $"The previously resolved symbol '{target.OriginalName}' is no longer available to rename." });

   /// <summary>
   ///   Runs <paramref name="work"/> with every target's site tracked in the documents as they are now, which the disk
   ///   sync can have replaced since the last edit, and remembers where the sites are after it.
   /// </summary>
   T WithTheSitesTracked<T>(Func<T> work)
   {
      foreach(var pending in _targets) pending.BeforeEdit(_solution);
      try
      {
         return work();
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
