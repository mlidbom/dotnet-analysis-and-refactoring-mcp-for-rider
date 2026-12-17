#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Threading;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel.ProjectsHost;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost.Impl;

namespace DotNetAnalysisAndRefactoringMcp.Disk.Restores;

/// <summary>
///   Which of the projects Rider has loaded: a load reports the projects it starts on, and then that it finished.
///   A project Rider has unloaded, or filters out, is never started on.
/// </summary>
sealed class ProjectsLoad
{
   readonly IThreadShared<Projects> _projects;
   readonly TaskCompletionSource<bool> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

   public ProjectsLoad(IEnumerable<IProjectMark> projects) => _projects = ThreadShared.New(new Projects([.. projects]));

   /// <summary>Those neither loaded nor loading when Rider's own trackers have had time to request a reload.</summary>
   public IProjectMark[] NotStarted => _projects.Locked(it => it.WaitingFor.Except(it.Loading).ToArray());

   public bool Observe(ISolutionHost host, Lifetime lifetime)
   {
      if(host is not SolutionHost rider) return false;
      rider.LoadEvents.Start.Advise(lifetime, Started);
      rider.LoadEvents.Finish.Advise(lifetime, Finished);
      return true;
   }

   public Task Done => _done.Task;

   void Started(ICollection<IProjectMark> projects)
   {
      _projects.Locked(it =>
      {
         it.Loading.Clear();
         it.Loading.UnionWith(projects.Where(it.WaitingFor.Contains));
      });
   }

   /// <remarks>
   ///   The batch's end, not <c>FinishLoadProject</c>'s per project: the result is queued for applying only once the
   ///   whole batch is loaded.
   /// </remarks>
   /// <param name="_">Nothing: what a <c>SimpleSignal</c> hands its subscribers.</param>
   void Finished(bool _)
   {
      _projects.Locked(it =>
      {
         it.WaitingFor.ExceptWith(it.Loading);
         it.Loading.Clear();
         if(it.WaitingFor.Count == 0) _done.TrySetResult(true);
      });
   }

   /// <summary>The projects not loaded yet, and those the load in progress started on: what Rider's load signals share.</summary>
   sealed class Projects(HashSet<IProjectMark> waitingFor)
   {
      public readonly HashSet<IProjectMark> WaitingFor = waitingFor;
      public readonly HashSet<IProjectMark> Loading = [];
   }
}
