#nullable enable
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Threading;
using JetBrains.Application.Components;
using JetBrains.Application.Threading.Tasks;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.NuGet.Common.FileTracking;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost;
using JetBrains.Util;
using JetBrains.Util.Logging;

namespace DotNetAnalysisAndRefactoringMcp.Disk.Restores;

/// <summary>
///   Brings Rider's references up to date before a tool uses them. A caller may see a transitive reference
///   only in its <c>project.assets.json</c>. Until Rider loads it a rename can silently miss that caller.
/// </summary>
sealed class ProjectModelSync(ISolution solution, McpToolExecution execution, TrackedFileContent? trackedFiles)
{
   static readonly ILogger Log = Logger.GetLogger<ProjectModelSync>();

   /// <summary>
   ///   A Rider backend serves one solution. Keep its checks in this tools build alone. With a
   ///   <c>ConditionalWeakTable</c> keyed by the solution, the live key kept every swapped build alive.
   /// </summary>
   static readonly IThreadShared<Checks> Current = ThreadShared.New(new Checks());

   readonly ISolution _solution = solution;
   readonly McpToolExecution _execution = execution;
   readonly TrackedFileContent? _trackedFiles = trackedFiles;
   readonly NuGetProjectModelFilesTracker? _tracker = solution.TryGetComponent<NuGetProjectModelFilesTracker>();
   readonly IProjectModelMonitor _model = solution.GetComponent<IProjectModelMonitor>();
   readonly ISolutionHost _host = solution.ProjectsHostContainer().GetComponent<ISolutionHost>();

   /// <summary>
   ///   Overlapping calls share a reload. Only remember a check that reached the end, so a call after
   ///   a cancelled edit or a read that gave up waiting checks the same files again.
   /// </summary>
   public async Task TakeInChanges(Lifetime lifetime)
   {
      while(!Current.Locked(it => it.Begin())) await Pause(lifetime).ConfigureAwait(false);
      try
      {
         while(true)
         {
            // An opening solution may be partway through Rider's own restore. Its marks are written last.
            while(!Ready) await Pause(lifetime).ConfigureAwait(false);
            var before = Current.Locked(it => it.LastFor(_host));
            var inputs = before != null && before.Inputs.StillCurrent(_host)
                            ? before.Inputs
                            : await SolutionInputs.Of(_solution, _host, _execution).ConfigureAwait(false);
            var now = new InputTimes(inputs);
            if(!Ready || !inputs.StillCurrent(_host)) continue;
            if(now.SameAs(before)) return;
            var changed = await _execution.Read(() => ChangedInputs.Since(before, now, _solution, _trackedFiles)).ConfigureAwait(false);
            if(!Ready || !inputs.StillCurrent(_host)) continue;
            if(changed.Projects.Count > 0)
               await Reload(changed, lifetime).ConfigureAwait(false);
            Current.Locked(it => it.Remember(_host, now));
            if(changed.Projects.Count == 0) return;
         }
      }
      finally
      {
         Current.Locked(it => it.Checking = false);
      }
   }

   /// <summary>
   ///   Rider marks a restore when it schedules a reload. Its NuGet tracker becomes ready once it hands
   ///   the reload to the solution host, whose model monitor becomes ready after the result is applied.
   /// </summary>
   bool Ready => _model.Loaded.Value && _tracker?.IsReady.Value != false && _model.Ready.Value;

   static Task Pause(Lifetime lifetime) => Task.Delay(50, lifetime);

   /// <summary>
   ///   Let Rider group its own reloads, including its two-second wait for further NuGet changes.
   ///   Ask it directly only for sprojs it didn't start loading, as when a fresh restore had no
   ///   previous tracker mark to compare with.
   /// </summary>
   async Task Reload(ChangedInputs changes, Lifetime lifetime)
   {
      using var watch = Lifetime.Define(lifetime, "DotNetAnalysisAndRefactoringMcp.ProjectModelSync");
      var load = new ProjectsLoad(changes.Projects);
      if(!load.Observe(_host, watch.Lifetime)) throw new InvalidOperationException("Rider doesn't report project loads.");

      Log.Verbose($"Rescanning {changes.Paths.Count} changed MSBuild or NuGet files for {changes.Projects.Count} projects.");
      await _execution.Rescans.UntilAnswered(changes.Paths, lifetime).ConfigureAwait(false);
      var waitForTracker = TimeSpan.FromSeconds(changes.IncludesRestore ? 3 : 1);
      var timer = Stopwatch.StartNew();
      while(!load.Done.IsCompleted && (timer.Elapsed < waitForTracker || !Ready)) await Pause(lifetime).ConfigureAwait(false);
      if(!load.Done.IsCompleted)
         await _solution.Locks.Tasks.StartNew(lifetime, Scheduling.MainGuard, () =>
         {
            var remaining = load.NotStarted;
            if(remaining.Length == 0) return;
            Log.Verbose($"Reloading the {remaining.Length} projects Rider didn't start loading after the rescan.");
            _host.ReloadProjectsAsync(remaining);
         }).ConfigureAwait(false);

      while(!load.Done.IsCompleted || !Ready) await Pause(lifetime).ConfigureAwait(false);
      await new Indexing(_solution).Done(lifetime).ConfigureAwait(false);
   }

   sealed class Checks
   {
      public bool Checking;
      ISolutionHost? _host;
      InputTimes? _last;

      public InputTimes? LastFor(ISolutionHost host) => host == _host ? _last : null;

      public void Remember(ISolutionHost host, InputTimes times)
      {
         _host = host;
         _last = times;
      }

      public bool Begin()
      {
         if(Checking) return false;
         Checking = true;
         return true;
      }
   }
}
