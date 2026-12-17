#nullable enable
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.Disk.Restores;
using DotNetAnalysisAndRefactoringMcp.ToolCallRecords;
using JetBrains.Application.Threading;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   What a refactoring's call waits for before its work begins on Rider's main thread, where nothing stops it once it has
///   begun: what Rider would otherwise do or wait for there first. ReSharper's <see cref="ModuleReferences"/>, which
///   it computes on first use; and for an edit, Rider having taken in what changed on disk: its frontend answering the
///   disk sync's request to rescan the changed files, and ReSharper done <see cref="Indexing"/> them.
/// </summary>
/// <remarks>
///   <para>
///     On 2026-12-03 the first rename in a solution the standalone primary had just opened, in a new profile, took 62 s
///     on Rider's main thread, about 30 of them ReSharper computing its module references, while the machine was busy:
///     past its caller's deadline, with nothing to stop it. On 2026-12-02 a rename right after a rename of 682 files
///     waited for good on Rider's frontend, which hadn't answered the disk sync's rescan of the files that rename saved.
///   </para>
///   <para>
///     An edit waits until it must begin (<see cref="CallersDeadline.EditMustBeginWithin"/>), as it would for Rider's main
///     thread. Not ready by then, it is cancelled before it began (<see cref="EditCall.CancelledBeforeItBegan"/>), and the
///     answer says what Rider was still doing. A dry run, which changes nothing, waits as long as it takes, up to the
///     call's timeout.
///   </para>
/// </remarks>
sealed class ReadinessForAnEdit
{
   /// <summary>
   ///   How long before the edit must begin the wait gives up: before the call cancels the edit by itself, with an answer
   ///   that can't say what Rider was doing.
   /// </summary>
   static readonly TimeSpan BeforeTheCallCancelsIt = TimeSpan.FromSeconds(0.5);

   static readonly TimeSpan BetweenRescans = TimeSpan.FromSeconds(1);

   readonly ISolution _solution;
   readonly IShellLocks _locks;
   readonly McpToolExecution _execution;
   readonly ToolCallRecord _call;
   readonly TimeSpan _waitsUntil;
   readonly FaultsForSpecifications _faults;

   /// <summary>
   ///   The readiness for the edits of the call that <paramref name="call"/> records, which must begin within
   ///   <paramref name="editMustBeginWithin"/> of it: for a batch, the batch's record, whose clock its caller's deadline
   ///   counts by, not its edit's.
   /// </summary>
   public ReadinessForAnEdit(ISolution solution, IShellLocks locks, McpToolExecution execution, ToolCallRecord call, TimeSpan editMustBeginWithin, FaultsForSpecifications faults)
   {
      _solution = solution;
      _locks = locks;
      _execution = execution;
      _call = call;
      _waitsUntil = editMustBeginWithin > BeforeTheCallCancelsIt ? editMustBeginWithin - BeforeTheCallCancelsIt : TimeSpan.Zero;
      _faults = faults;
   }

   /// <summary>
   ///   Before an edit, waits until Rider's frontend has answered a request to rescan what the <paramref name="disk"/>
   ///   sync's last request asked for, if it didn't answer that one in time.
   /// </summary>
   public Task UntilTheFrontendHasAnswered(DiskReport disk) =>
      disk.UnansweredRescan.Count == 0
         ? Task.CompletedTask
         : Until(async () =>
                 {
                    while(await new Rescans(_solution, _locks).Request(_execution.Lifetime, disk.UnansweredRescan).ConfigureAwait(false) == Rescan.Unanswered)
                       await Task.Delay(BetweenRescans, _execution.Lifetime).ConfigureAwait(false);
                 },
                 edit: true,
                 $"taking in {disk.UnansweredRescan.Count} files changed on disk: it hadn't answered a request to rescan them");

   /// <summary>A read can proceed with a note after four seconds. An edit must have current references.</summary>
   public async Task<bool> ProjectModelCaughtUp(bool edit)
   {
      var model = new ProjectModelSync(_solution, _execution);
      if(edit)
      {
         await Until(() => model.TakeInChanges(_execution.Lifetime), true, "reloading projects after a NuGet restore or MSBuild change").ConfigureAwait(false);
         return true;
      }

      using var check = Lifetime.Define(_execution.Lifetime, "DotNetAnalysisAndRefactoringMcp.ProjectModel");
      var waiting = model.TakeInChanges(check.Lifetime);
      if(await waiting.EndsWithin(TimeSpan.FromSeconds(4)).ConfigureAwait(false))
      {
         await waiting.ConfigureAwait(false);
         return true;
      }
      _ = waiting.ContinueWith(it => it.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
      return false;
   }

   /// <summary>Before an edit, waits until ReSharper is done <paramref name="indexing"/> what changed. Whether it is still indexing then: never.</summary>
   public async Task<bool> UntilIndexed(Indexing indexing)
   {
      if(indexing.IsRunning)
         await Until(() => indexing.Done(_execution.Lifetime), edit: true, "indexing the files that changed").ConfigureAwait(false);
      return false;
   }

   /// <summary>Waits until ReSharper has computed the <see cref="ModuleReferences"/> a refactoring of what <paramref name="arguments"/> name asks for.</summary>
   public Task UntilTheModuleReferencesAreComputed(JObject arguments, bool edit) =>
      Until(async () =>
            {
               if(_faults.HoldTheModuleReferences > TimeSpan.Zero) await Task.Delay(_faults.HoldTheModuleReferences, _execution.Lifetime).ConfigureAwait(false);
               await new ModuleReferences(_solution).ComputeFor(_execution, arguments).ConfigureAwait(false);
            },
            edit,
            "computing the references between the solution's modules, which a refactoring needs, and ReSharper computes once after opening a solution, "
          + "and again after a project's references change");

   /// <summary>
   ///   Waits for <paramref name="ready"/>: for an <paramref name="edit"/>, until <see cref="_waitsUntil"/>, after which the
   ///   edit is cancelled before it began, with an answer that says Rider was still <paramref name="doing"/> it.
   /// </summary>
   async Task Until(Func<Task> ready, bool edit, string doing)
   {
      var waiting = ready();
      if(!edit)
      {
         await waiting.ConfigureAwait(false);
         return;
      }

      if(await waiting.EndsWithin(_waitsUntil - _call.SinceItBegan).ConfigureAwait(false))
      {
         await waiting.ConfigureAwait(false);
         return;
      }

      // Ends as the call's lifetime does, which the answer ends: what it threw then is no news.
      _ = waiting.ContinueWith(it => it.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
      _execution.CancelUnlessBegunOnTheMainThread();
      throw new UnfinishedEdit(EditCall.CancelledBeforeItBegan,
                               $"Cancelled: Rider wasn't ready to begin this call's edit {Seconds(_call.SinceItBegan)} after Royder took up the call, and now never will: "
                             + $"nothing was changed. Rider was still {doing}. Try again in a minute.");
   }

   static string Seconds(TimeSpan time) => $"{time.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s";
}
