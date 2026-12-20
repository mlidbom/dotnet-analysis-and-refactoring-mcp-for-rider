#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Threading;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.Application.Components;
using JetBrains.Application.Threading.Tasks;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.NuGet.Common.FileTracking;
using JetBrains.ProjectModel.ProjectsHost;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost;
using JetBrains.Util;
using JetBrains.Util.Logging;

namespace DotNetAnalysisAndRefactoringMcp.Disk.Restores;

/// <summary>
///   Brings Rider's references up to date before a tool uses them. A caller may see a transitive reference
///   only in its <c>project.assets.json</c>. Until Rider loads it a rename can silently miss that caller.
/// </summary>
sealed class ProjectModelSync(ISolution solution, Lifetime lifetime, Rescans rescans, FaultsForSpecifications faults)
{
   static readonly ILogger Log = Logger.GetLogger<ProjectModelSync>();
   static readonly TimeSpan CheckTimeout = TimeSpan.FromMinutes(2);

   /// <summary>
   ///   A Rider backend serves one solution. Keep its checks in this tools build alone. With a
   ///   <c>ConditionalWeakTable</c> keyed by the solution, the live key kept every swapped build alive.
   /// </summary>
   static readonly IThreadShared<Checks> Current = ThreadShared.New(new Checks());

   readonly ISolution _solution = solution;
   readonly Lifetime _lifetime = lifetime;
   readonly Rescans _rescans = rescans;
   readonly TimeSpan _holdReload = faults.HoldReload;
   readonly CommittedRead _read = new(solution, lifetime);
   readonly TrackedFileContent? _trackedFiles = TrackedFileContent.ForThisRider(faults.MissingTrackerMethod);
   readonly NuGetProjectModelFilesTracker? _tracker = solution.TryGetComponent<NuGetProjectModelFilesTracker>();
   readonly IProjectModelMonitor _model = solution.GetComponent<IProjectModelMonitor>();
   readonly ISolutionHost _host = solution.ProjectsHostContainer().GetComponent<ISolutionHost>();
   InputTimes? _sample;

   /// <summary>
   ///   A caller waits only as long as it can. Its tools lease stays with the shared check until Rider
   ///   has applied the reload or the check reaches its own <see cref="CheckTimeout"/>.
   /// </summary>
   public static async Task TakeInChanges(IMcpSolution solution, Rescans caller, FaultsForSpecifications faults)
   {
      using var lease = solution.KeepTheBuildLoaded();
      var (sampleAtArrival, check) = Join();
      // Only a late joiner needs another sample. A steady stream of calls must let earlier ones finish.
      if(await check.ConfigureAwait(false) == sampleAtArrival)
         await Join().Check.ConfigureAwait(false);

      (long Sample, Task<long?> Check) Join() => Current.Locked(it => it.JoinOrStart(solution, caller, faults));
   }

   /// <summary>
   ///   A stalled ready signal or missing load event must not keep the tools lease or delay all later
   ///   calls. Remember only the times we saw. A change during the wait still needs a check.
   /// </summary>
   async Task<long?> CheckWithin(LifetimeDefinition check, TimeSpan limit)
   {
      if(!Ready && Current.Locked(it => it.AlreadyWaitedFor(_host))) return null;
      using var deadline = new CancellationTokenSource(limit);
      using var stop = deadline.Token.Register(check.Terminate);
      try
      {
         return await Check().ConfigureAwait(false);
      }
      catch(OperationCanceledException) when(deadline.IsCancellationRequested)
      {
         Current.Locked(it => it.TimedOut(_host, _sample));
         Log.Warn($"Rider's project model check timed out after {limit}. Letting calls proceed. References may be stale.");
         return null;
      }
   }

   async Task<long> Check()
   {
      while(true)
      {
         _lifetime.ThrowIfNotAlive();
         // An opening solution may be partway through Rider's own restore. Its marks are written last.
         while(!Ready) await Pause().ConfigureAwait(false);
         var (sample, before) = Current.Locked(it => it.BeginSample(_host));
         var inputs = before != null && before.Inputs.StillCurrent(_host)
                         ? before.Inputs
                         : await SolutionInputs.Of(_solution, _host, _read).ConfigureAwait(false);
         var now = _sample = new InputTimes(inputs);
         if(!Ready || !inputs.StillCurrent(_host)) continue;
         if(now.SameAs(before)) return sample;
         var changed = await _read.Run(() => ChangedInputs.Since(before, now, _solution, _trackedFiles)).ConfigureAwait(false);
         if(!Ready || !inputs.StillCurrent(_host)) continue;
         if(changed.Projects.Count > 0 && !await Reload(changed.Projects, changed).ConfigureAwait(false))
            throw new InvalidOperationException("Rider doesn't report project loads.");
         Current.Locked(it => it.Remember(_host, now));
         if(changed.Projects.Count == 0) return sample;
      }
   }

   /// <summary>
   ///   Rider marks a restore when it schedules a reload. Its NuGet tracker becomes ready once it hands
   ///   the reload to the solution host, whose model monitor becomes ready after the result is applied.
   /// </summary>
   bool Ready => _model.Loaded.Value && _tracker?.IsReady.Value != false && _model.Ready.Value;

   Task Pause() => Task.Delay(50, _lifetime);

   /// <summary>
   ///   With MSBuild or NuGet <paramref name="changes"/>, let Rider group its own reloads first.
   ///   For membership changes that outlasted the disk sync's rescans, ask directly. In either case,
   ///   only request sprojs that Rider hasn't started loading.
   /// </summary>
   internal async Task<bool> Reload(IReadOnlyCollection<IProjectMark> projects, ChangedInputs? changes = null)
   {
      if(projects.Count == 0) return true;
      using var watch = Lifetime.Define(_lifetime, "DotNetAnalysisAndRefactoringMcp.ProjectModelSync");
      var observing = watch.Lifetime;
      var load = new ProjectsLoad(projects);
      if(!load.Observe(_host, observing)) return false;
      var structure = _solution.ProjectsHostContainer().GetComponent<ISolutionStructureContainer>();
      await _solution.Locks.Tasks.StartNew(observing, Scheduling.MainGuard,
                                          () => load.IgnoreUnavailable(_host, structure, observing)).ConfigureAwait(false);
      if(load.Done.IsCompleted) return true;

      var waitForTracker = TimeSpan.Zero;
      if(changes != null)
      {
         Log.Verbose($"Rescanning {changes.Paths.Count} changed MSBuild or NuGet files for {projects.Count} projects.");
         await _rescans.UntilAnswered(changes.Paths, _lifetime).ConfigureAwait(false);
         waitForTracker = TimeSpan.FromSeconds(changes.IncludesRestore ? 3 : 1);
      }
      var timer = Stopwatch.StartNew();
      while(!load.Done.IsCompleted && (timer.Elapsed < waitForTracker || !Ready)) await Pause().ConfigureAwait(false);
      if(!load.Done.IsCompleted)
         await _solution.Locks.Tasks.StartNew(_lifetime, Scheduling.MainGuard, () =>
         {
            var remaining = load.NotStarted(_host);
            if(remaining.Length == 0) return;
            Log.Verbose($"Reloading the {remaining.Length} projects Rider didn't start loading after the rescan.");
            _host.ReloadProjectsAsync(remaining);
         }).ConfigureAwait(false);

      while(!load.Done.IsCompleted || !Ready || timer.Elapsed < _holdReload) await Pause().ConfigureAwait(false);
      await new Indexing(_solution).Done(_lifetime).ConfigureAwait(false);
      return true;
   }

   sealed class Checks
   {
      (Task<long?> Check, Rescans Rescans)? _running;
      long _sample;
      ISolutionHost? _host;
      ISolutionHost? _timedOut;
      InputTimes? _last;

      public (long Sample, Task<long?> Check) JoinOrStart(IMcpSolution solution, Rescans caller, FaultsForSpecifications faults)
      {
         if(_running is not { Check.IsCompleted: false } running)
         {
            var lifetime = Lifetime.Define(solution.Lifetime, "DotNetAnalysisAndRefactoringMcp.ProjectModel");
            var rescans = caller.ForCheck(lifetime.Lifetime);
            var check = Run(solution.Solution, lifetime, rescans, faults);
            _running = running = (check, rescans);
            _ = check.ContinueWith(it => Log.Warn($"Project model check failed: {it.Exception}"),
                                   CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
         }
         caller.Include(running.Rescans);
         return (_sample, running.Check);
      }

      static async Task<long?> Run(ISolution solution, LifetimeDefinition check, Rescans rescans, FaultsForSpecifications faults)
      {
         using(check)
         {
            await Task.Yield(); // Leave the lock before asking Rider for anything or reading the disk.
            var sync = new ProjectModelSync(solution, check.Lifetime, rescans, faults);
            return await sync.CheckWithin(check, faults.CheckTimeout ?? CheckTimeout).ConfigureAwait(false);
         }
      }

      /// <summary>A check's final sample must have begun after the joining call, which may have changed a file.</summary>
      public (long Sample, InputTimes? Before) BeginSample(ISolutionHost host)
      {
         _timedOut = null;
         return (++_sample, host == _host ? _last : null);
      }

      public bool AlreadyWaitedFor(ISolutionHost host) => _timedOut == host;

      public void TimedOut(ISolutionHost host, InputTimes? sample)
      {
         _timedOut = host;
         if(sample != null) Remember(host, sample);
      }

      public void Remember(ISolutionHost host, InputTimes times)
      {
         _host = host;
         _last = times;
      }
   }
}
