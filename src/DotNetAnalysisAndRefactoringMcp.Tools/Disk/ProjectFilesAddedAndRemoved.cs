using System.Collections.Generic;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Threading;
using JetBrains.Application.changes;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   A record of the files added to the solution's projects and removed from them, from the record's creation until it
///   ends, by their full paths: what an edit did to the solution's files besides changing their text.
/// </summary>
/// <remarks>
///   <para>
///     A Roslyn analyzer's quick-fix can add a document to a project or remove one: Rider writes or deletes the file on
///     disk and changes the project model, and no document of the solution changes in a document transaction, so
///     <see cref="DocumentsChangedInTransactions" /> doesn't see it. Until 2026-12-10, <c>apply_quick_fix</c> answered a fix
///     that added a file with no changed files.
///   </para>
///   <para>
///     It records every file the project model takes in or lets go of meanwhile, through ReSharper's notice of every change
///     to it. Rider runs a Roslyn fix as a modal task that goes on dispatching the main thread's other work, such as a
///     file another program created on disk, which would be recorded too.
///   </para>
/// </remarks>
sealed class ProjectFilesAddedAndRemoved
{
   readonly ISolution _solution;
   readonly LifetimeDefinition _recording;
   readonly IThreadShared<HashSet<string>> _added = ThreadShared.New(new HashSet<string>());
   readonly IThreadShared<HashSet<string>> _removed = ThreadShared.New(new HashSet<string>());

   /// <param name="solution">The solution whose projects' files are recorded.</param>
   /// <param name="lifetime">The record ends with it at the latest.</param>
   public ProjectFilesAddedAndRemoved(ISolution solution, Lifetime lifetime)
   {
      _solution = solution;
      _recording = lifetime.CreateNested();
      solution.GetComponent<ChangeManager>().Changed.Advise(_recording.Lifetime, Record);
   }

   /// <summary>The files added to a project so far.</summary>
   public IReadOnlyList<string> Added => _added.Locked(it => it.OrderBy(path => path).ToList());

   /// <summary>The files removed from a project so far.</summary>
   public IReadOnlyList<string> Removed => _removed.Locked(it => it.OrderBy(path => path).ToList());

   /// <summary>Ends the record: what <see cref="Added" /> and <see cref="Removed" /> list no longer grows.</summary>
   public void End() => _recording.Terminate();

   void Record(ChangeEventArgs change)
   {
      if(change.ChangeMap.GetChange<ProjectModelChange>(_solution) is {} projectModelChange)
         Record(projectModelChange);
   }

   void Record(ProjectModelChange change)
   {
      if(change.ProjectModelElement is IProjectFile file)
      {
         if(change.IsAdded) _added.Locked(it => it.Add(file.Location.FullPath));
         else if(change.IsRemoved) _removed.Locked(it => it.Add(file.Location.FullPath));
      }

      foreach(var child in change.GetChildren())
         Record(child);
   }
}
