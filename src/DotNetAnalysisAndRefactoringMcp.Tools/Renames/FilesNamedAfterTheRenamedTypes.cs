#nullable enable
using System.Collections.Generic;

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
}
