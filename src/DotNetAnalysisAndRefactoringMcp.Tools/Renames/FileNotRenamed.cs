#nullable enable
using System.IO;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   A file named after a type that a rename renamed, which Rider refused to rename with it: the code has the type's new
///   name, the file still the old one.
/// </summary>
/// <remarks>
///   On 2026-12-02 Rider's frontend refused one such move of 37 in a ClaudeTooling worktree: a read action of its own was
///   cancelled by a write action waiting, and it reported that as a failed move ("Can't move file or folder").
/// </remarks>
sealed class FileNotRenamed
{
   readonly RenamedFile _planned;

   /// <summary>Rider's reason for refusing it, the last time it was asked to.</summary>
   readonly string _reason;

   public FileNotRenamed(RenamedFile planned, string reason)
   {
      _planned = planned;
      _reason = reason;
   }

   /// <summary>
   ///   Its line in an answer, saying what to do about it:
   ///   <c>WARNING: Rider didn't rename Shapes\Circle.cs to Disk.cs (...). The code is renamed: rename the file with git mv.</c>
   /// </summary>
   public string LineIn(SolutionRoot root) =>
      $"WARNING: Rider didn't rename {root.Relative(_planned.From)} to {Path.GetFileName(_planned.To)} ({_reason}). "
    + "The code is renamed: rename the file with git mv.";
}
