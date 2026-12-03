#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.Application.Threading;
using JetBrains.Application.Threading.Tasks;
using JetBrains.IDE;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.Rd.Tasks;
using JetBrains.ReSharper.Feature.Services.Protocol;
using JetBrains.Rider.Model;
using JetBrains.Util;
using JetBrains.Util.Logging;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   Rider's frontend asked to rescan paths on disk, as it does when its file watcher sees a change: new files reach the
///   project model, and changed ones Rider's copies, some time after.
/// </summary>
/// <remarks>
///   It queues them (debounced by 200 ms) and returns. Without a frontend, or when it doesn't answer in time, a request
///   does nothing, and whatever checks the result afterwards still sees what wasn't rescanned.
/// </remarks>
sealed class Rescans(ISolution solution, IShellLocks locks)
{
   static readonly ILogger Log = Logger.GetLogger<Rescans>();

   static readonly TimeSpan RefreshTimeout = TimeSpan.FromSeconds(5);

   readonly ISolution _solution = solution;
   readonly IShellLocks _locks = locks;

   /// <summary>Asks the frontend to rescan <paramref name="paths"/>, and waits for its answer, up to <see cref="RefreshTimeout"/>.</summary>
   public async Task<Rescan> Request(Lifetime lifetime, IReadOnlyCollection<string> paths)
   {
      try
      {
         var refresh = _locks.Tasks.StartNew(lifetime,
                                             Scheduling.MainGuard,
                                             () =>
                                             {
                                                var request = new RdFsRefreshRequest([.. paths.Select(it => VirtualFileSystemPath.Parse(it, InteractionContext.SolutionContext).ToRd())], false);

                                                return _solution.GetProtocolSolution().GetFileSystemModel().RefreshPaths.Start(lifetime, request).AsTask();
                                             });

         var asked = Stopwatch.StartNew();
         // WhenAny hands back a faulted task without throwing; await it to see why.
         if(await Task.WhenAny(refresh, Task.Delay(RefreshTimeout)).ConfigureAwait(false) == refresh)
         {
            await refresh.ConfigureAwait(false);
            Log.Verbose($"Rider's frontend answered a rescan of {paths.Count} paths in {asked.ElapsedMilliseconds} ms.");
            return Rescan.Answered;
         }

         Log.Warn($"Rider's frontend didn't answer a rescan of {paths.Count} paths within {RefreshTimeout.TotalSeconds} s.");
         return Rescan.Unanswered;
      }
      catch(Exception exception) when(exception is not OperationCanceledException)
      {
         Log.Warn(exception, ExceptionOrigin.Algorithmic, "DotNetAnalysisAndRefactoringMcp could not ask Rider to rescan changed files");
         return Rescan.NotAsked;
      }
   }
}

/// <summary>How a request of <see cref="Rescans"/> went.</summary>
enum Rescan
{
   /// <summary>Rider's frontend answered it: it has queued the paths, and takes them in some time after.</summary>
   Answered,

   /// <summary>
   ///   Rider didn't answer it in time: its frontend was busy, as on 2026-12-02, when it didn't answer a rescan of 683
   ///   files a rename had just saved, and the next edit then waited on it for good; or its backend's main thread, which
   ///   sends the request, was.
   /// </summary>
   Unanswered,

   /// <summary>The request couldn't be made, which the log says why.</summary>
   NotAsked
}
