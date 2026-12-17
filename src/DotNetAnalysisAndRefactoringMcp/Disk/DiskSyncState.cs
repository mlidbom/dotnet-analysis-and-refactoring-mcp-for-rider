using System;
using System.Collections.Generic;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   What the disk sync shares between calls, including paths still being checked by another call.
/// </summary>
/// <remarks>
///   In the host, so that it outlives a tools build: a file still stale after the wait isn't waited on again until its
///   disk time changes, and that must hold across a swap too. Shared by the calls in progress, through an
///   <see cref="Threading.IThreadShared{TShared}"/>.
/// </remarks>
public sealed class DiskSyncState
{
   /// <summary>Paths a call took from the watcher or was asked to check, until a call reports what it found.</summary>
   public HashSet<string> AwaitingFirstCheck { get; } = new(StringComparer.Ordinal);

   /// <summary>Files whose Rider copy still differed from disk after the wait, and their disk times then.</summary>
   public Dictionary<string, DateTime> Stale { get; } = new(StringComparer.Ordinal);

   /// <summary>Files on disk that Rider had no document for, and their disk times then.</summary>
   public Dictionary<string, DateTime> Absent { get; } = new(StringComparer.Ordinal);

   /// <summary>
   ///   Files Rider still lists after deletion. Their disk time is <see cref="DateTime.MinValue"/> until restored.
   /// </summary>
   public Dictionary<string, DateTime> Deleted { get; } = new(StringComparer.Ordinal);

   /// <summary>Whether the projects' directories are watched already: that's done once.</summary>
   public bool WatchesProjects { get; set; }
}
