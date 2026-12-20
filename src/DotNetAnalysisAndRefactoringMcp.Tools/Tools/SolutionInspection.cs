#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.Application.Components;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.ProjectsHost;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost;
using JetBrains.ReSharper.Daemon;
using JetBrains.ReSharper.Daemon.Impl;
using JetBrains.ReSharper.Daemon.SolutionAnalysis;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Resources.Shell;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   Whether Inspect Code can reuse solution-wide results for the requested files.
///   A reload can change access rights without changing any caller's text.
/// </summary>
/// <remarks>
///   <see cref="SolutionAnalysisManager.IsFileUpToDate"/> can stay true across that reload.
///   Request analysis once per file version after each load. <see cref="SolutionAnalysisService.ReanalyzeFile"/>
///   marks the file as new immediately. Only then can its return to up-to-date tell us anything.
/// </remarks>
sealed class SolutionInspection
{
   readonly ISolution _solution;
   readonly ISolutionHost _host;
   readonly TimeSpan _reloads;
   readonly SolutionAnalysisConfiguration _analysis;
   readonly DaemonEnablePolicy _policy;

   /// <summary>
   ///   One solution per backend. Only Rider's main thread accesses this record. A new tools
   ///   build has seen no requests and must establish freshness for itself.
   /// </summary>
   static readonly AnalysisRequests Requested = new();

   public SolutionInspection(ISolution solution)
   {
      _solution = solution;
      _host = solution.ProjectsHostContainer().GetComponent<ISolutionHost>();
      _reloads = _host.GetTotalReloadsTime();
      _analysis = SolutionAnalysisConfiguration.GetInstance(solution);
      _policy = solution.GetComponent<DaemonEnablePolicy>();
   }

   public bool Reloaded => _reloads != _host.GetTotalReloadsTime();

   public async Task Refresh(IReadOnlyList<IPsiSourceFile> files, McpToolExecution execution, TimeSpan budget)
   {
      var elapsed = Stopwatch.StartNew();
      if(!await execution.OnMainThread("inspect_code", () => RequestAnalysis(files)).ConfigureAwait(false)) return;

      // Leave time for a local pass if the daemon is busy with other files.
      var wait = TimeSpan.FromMilliseconds(Math.Min(2000, budget.TotalMilliseconds / 4));
      while(!_analysis.Completed.Value && elapsed.Elapsed < wait)
         await Task.Delay(TimeSpan.FromMilliseconds(50), execution.Lifetime).ConfigureAwait(false);
   }

   bool RequestAnalysis(IReadOnlyList<IPsiSourceFile> files)
   {
      if(Reloaded || Unavailable != null) return false;
      var service = SolutionAnalysisService.GetInstance(_solution);
      var daemon = DaemonBase.GetInstance(_solution);
      var requested = false;
      Requested.BeginLoad(_reloads);
      foreach(var file in files)
      {
         if(!file.IsValid() || !_policy.IsSwaEnabled(file) || Requested.Includes(file)) continue;
         service.ReanalyzeFile(file);
         Requested.Record(file);
         requested = true;
      }

      if(requested) daemon.Invalidate("inspect_code needs current solution analysis");
      return requested;
   }

   string? Unavailable =>
      CorruptedCaches.In(_solution) ? "can't be trusted with Rider's caches corrupted"
      : !_analysis.Enabled.Value ? "is off"
      : _analysis.Paused.Value ? "is paused"
      : !_analysis.Loaded.Value || !_analysis.Completed.Value ? "is still running"
      : null;

   /// <summary>Checked on Rider's main thread immediately before the engine starts.</summary>
   public string? WhyLocal(IReadOnlyList<IPsiSourceFile> files)
   {
      using var reading = ReadLockCookie.Create();
      if(Unavailable is {} reason) return reason;
      var manager = SolutionAnalysisManager.GetInstance(_solution);
      if(manager == null || Reloaded || !Requested.ForCurrentLoad(_reloads) || !files.All(Current))
         return "has yet to check these files after changes";
      return null;

      bool Current(IPsiSourceFile file) => file.IsValid() &&
         (!_policy.IsSwaEnabled(file) || Requested.Includes(file) && manager.IsFileUpToDate(file));
   }

   sealed class AnalysisRequests
   {
      readonly Dictionary<IPsiSourceFile, long> _versions = [];
      TimeSpan _reloads;

      public void BeginLoad(TimeSpan reloads)
      {
         if(ForCurrentLoad(reloads)) return;
         _reloads = reloads;
         _versions.Clear();
      }

      public bool ForCurrentLoad(TimeSpan reloads) => reloads == _reloads;
      public bool Includes(IPsiSourceFile file) => _versions.TryGetValue(file, out var stamp) && stamp == file.GetAggregatedTimestamp();
      public void Record(IPsiSourceFile file) => _versions[file] = file.GetAggregatedTimestamp();
   }
}
