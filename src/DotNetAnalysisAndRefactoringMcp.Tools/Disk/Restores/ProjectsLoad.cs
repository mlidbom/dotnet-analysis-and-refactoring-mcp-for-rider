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

   /// <summary>Drop removed sprojs before asking Rider to reload the ones it hasn't started on.</summary>
   public IProjectMark[] NotStarted(ISolutionHost host) =>
      _projects.Locked(it =>
      {
         it.WaitingFor.RemoveWhere(project => host.GetProjectHost(project) == null);
         if(it.WaitingFor.Count == 0) _done.TrySetResult(true);
         return it.WaitingFor.Except(it.Loading).ToArray();
      });

   public bool Observe(ISolutionHost host, Lifetime lifetime)
   {
      if(host is not SolutionHost rider) return false;
      rider.LoadEvents.Start.Advise(lifetime, Started);
      rider.LoadEvents.Finish.Advise(lifetime, Finished);
      return true;
   }

   public Task Done => _done.Task;

   /// <summary>
   ///   Rider omits unloaded and filtered sprojs from its start signal. A sproj can also leave the
   ///   solution between the rescan and the request to reload what Rider hasn't started on.
   /// </summary>
   public void IgnoreUnavailable(ISolutionHost host, ISolutionStructureContainer structure, Lifetime lifetime)
   {
      structure.ProjectMarkStateChanged.Advise(lifetime, ExcludeIfUnavailable);
      foreach(var project in NotStarted(host)) ExcludeIfUnavailable(project);

      void ExcludeIfUnavailable(IProjectMark project)
      {
         if(structure.GetProjectState(project) is ProjectMarkState.Unloaded or ProjectMarkState.Filtered)
            _projects.Locked(it =>
            {
               it.WaitingFor.Remove(project);
               if(it.WaitingFor.Count == 0) _done.TrySetResult(true);
            });
      }
   }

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
