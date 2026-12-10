using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   What a quick-fix did to the solution's files, by their full paths: the files whose text it changed, those it added
///   to a project and those it removed from one. <c>apply_quick_fix</c> answers with them, and <c>apply_suggestions</c>
///   counts them.
/// </summary>
sealed class FilesOfAFix
{
   readonly DocumentsChangedInTransactions _documents;
   readonly ProjectFilesAddedAndRemoved _projectFiles;

   FilesOfAFix(ISolution solution, Lifetime lifetime)
   {
      _documents = new DocumentsChangedInTransactions(solution, lifetime);
      _projectFiles = new ProjectFilesAddedAndRemoved(solution, lifetime);
   }

   /// <summary>
   ///   Begins recording what a fix about to run does to the files of <paramref name="solution" />, until
   ///   <see cref="End" />, or the end of <paramref name="lifetime" /> at the latest.
   /// </summary>
   public static FilesOfAFix Record(ISolution solution, Lifetime lifetime) => new(solution, lifetime);

   /// <summary>The files whose text the fix changed, those it added and removed aside, once <see cref="End" /> is called.</summary>
   public IReadOnlyList<string> Changed { get; private set; } = [];

   /// <summary>The files the fix added to a project, once <see cref="End" /> is called.</summary>
   public IReadOnlyList<string> Added => _projectFiles.Added;

   /// <summary>The files the fix removed from a project, once <see cref="End" /> is called.</summary>
   public IReadOnlyList<string> Removed => _projectFiles.Removed;

   /// <summary>How many files the fix changed, added and removed.</summary>
   public int Count => Changed.Count + Added.Count + Removed.Count;

   /// <summary>Ends the record, once the fix has run.</summary>
   public FilesOfAFix End()
   {
      _projectFiles.End();
      var addedOrRemoved = new HashSet<string>(Added.Concat(Removed), StringComparer.OrdinalIgnoreCase);
      Changed = _documents.End().Keys.Select(it => it.Moniker).Where(it => !addedOrRemoved.Contains(it)).OrderBy(it => it).ToList();
      return this;
   }
}
