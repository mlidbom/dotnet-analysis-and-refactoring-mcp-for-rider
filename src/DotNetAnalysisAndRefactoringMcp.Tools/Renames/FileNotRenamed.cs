#nullable enable
using System.IO;
using DotNetAnalysisAndRefactoringMcp.Disk;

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
   public RenamedFile Planned { get; }
   public FileMove? Retry { get; }

   /// <summary>Rider's reason for refusing it, the last time it was asked to.</summary>
   readonly string _reason;

   public FileNotRenamed(RenamedFile planned, string reason)
   {
      Planned = planned;
      if(!planned.DestinationExists && planned.StillHasItsOldName)
         Retry = new FileMove(planned.From, planned.To);
      _reason = reason;
   }

   /// <summary>What the caller should check before renaming the file by hand.</summary>
   public string LineIn(SolutionRoot root) =>
      $"WARNING: Rider didn't rename {root.Relative(Planned.From)} to {Path.GetFileName(Planned.To)} ({_reason}). "
    + (Retry?.Refusal is {} reason ? $"Royder didn't move it on disk because {reason}. Check both paths."
       : Planned.DestinationExists ? "The code is renamed. Check the existing destination before renaming the file."
       : "Check the saved code and both paths before renaming the file with git mv.");
}
