#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.NuGet.Common.FileTracking;
using JetBrains.ProjectModel.NuGet.FileTracking;
using JetBrains.ProjectModel.ProjectsHost;

namespace DotNetAnalysisAndRefactoringMcp.Disk.Restores;

/// <summary>The paths to rescan and the sprojs that need to take them in.</summary>
sealed class ChangedInputs
{
   public HashSet<string> Paths { get; } = new(StringComparer.OrdinalIgnoreCase);
   public HashSet<IProjectMark> Projects { get; } = [];
   public bool IncludesRestore { get; private set; }

   public static ChangedInputs Since(InputTimes? before, InputTimes now, ISolution solution, TrackedFileContent? trackedFiles)
   {
      var changes = new ChangedInputs();
      var loaded = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
      foreach(var project in now.Inputs.Projects)
      {
         foreach(var file in project.Build.Where(Changed))
            if(!AlreadyLoaded(file)) changes.Add(project, file);

         if(!project.Restore.Any(Changed) || AlreadyRestored(project)) continue;
         changes.IncludesRestore = true;
         foreach(var file in project.Restore.Where(Changed)) changes.Add(project, file);
      }
      return changes;

      bool Changed(string path) => now.Changed(path, before);

      bool AlreadyLoaded(string path)
      {
         if(before != null || trackedFiles == null) return false;
         if(loaded.TryGetValue(path, out var current)) return current;
         return loaded[path] = trackedFiles.MatchesDisk(solution, path);
      }

      bool AlreadyRestored(ProjectInputs inputs)
      {
         // A tracker without an earlier mark can write its first one without scheduling a reload.
         // If Rider hasn't loaded anything since our last check, even a current mark isn't enough.
         if(now.Inputs == before?.Inputs || !now.RestoreAdvanced(inputs.Restore, before)) return false;
         if(solution.GetProjectByMark(inputs.Mark) is not {} project) return false;
         return Current(solution.GetComponent<NuGetOperationsRestoreMarkService>(), project)
             || Current(solution.GetComponent<NuGetFileTrackingRestoreMarkService>(), project);
      }

      static bool Current(NuGetRestoreMarksServiceBase marks, IProject project) =>
         !marks.ProjectMarkMissing(project) && !marks.IsProjectDirty(project);
   }

   void Add(ProjectInputs project, string path)
   {
      Projects.Add(project.Mark);
      Paths.Add(path);
   }
}
