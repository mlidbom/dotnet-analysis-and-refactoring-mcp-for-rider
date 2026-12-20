#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.Tools;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   What became of the files named after the types a rename renamed, which Rider's Rename renames with them: those
///   renamed, and those Rider refused to rename.
/// </summary>
sealed class FilesNamedAfterTheRenamedTypes
{
   public FilesNamedAfterTheRenamedTypes(IReadOnlyList<RenamedFile> renamed, IReadOnlyList<FileNotRenamed> notRenamed)
   {
      Renamed = renamed;
      NotRenamed = notRenamed;
   }

   public IReadOnlyList<RenamedFile> Renamed { get; }

   public IReadOnlyList<FileNotRenamed> NotRenamed { get; }

   /// <summary>
   ///   A destination remembered by Rider may be free on disk. Try those moves after the save and let
   ///   later batch items follow the files that actually moved.
   /// </summary>
   public object Answer(Func<FilesNamedAfterTheRenamedTypes, string> describe, Action<RenamedFile>? follow)
   {
      foreach(var file in Renamed) follow?.Invoke(file);
      var retries = NotRenamed.Select(it => it.Retry).OfType<FileMove>().ToList();
      if(retries.Count == 0) return describe(this);

      return new EditWithFileMoves(retries, () =>
      {
         var moved = NotRenamed.Where(it => it.Retry?.Made == true).Select(it => it.Planned).ToList();
         foreach(var file in moved) follow?.Invoke(file);
         return describe(new([.. Renamed, .. moved], [.. NotRenamed.Where(it => it.Retry?.Made != true)]));
      });
   }
}
