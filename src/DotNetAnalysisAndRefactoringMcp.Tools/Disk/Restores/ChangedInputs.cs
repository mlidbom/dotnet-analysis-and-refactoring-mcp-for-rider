#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Application.Components;
using JetBrains.DocumentManagers.LiveTracking;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.NuGet.Common.FileTracking;
using JetBrains.ProjectModel.NuGet.FileTracking;
using JetBrains.ProjectModel.ProjectsHost;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost;
using JetBrains.Util;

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
      var build = new Dictionary<string, HashSet<IProjectMark>>(StringComparer.OrdinalIgnoreCase);
      foreach(var project in now.Inputs.Projects)
      {
         foreach(var file in project.Build.Where(Changed))
         {
            if(!build.TryGetValue(file, out var suspects)) build[file] = suspects = [];
            suspects.Add(project.Mark);
         }

         if(!project.Restore.Any(Changed) || AlreadyRestored(project)) continue;
         changes.IncludesRestore = true;
         changes.Projects.Add(project.Mark);
         changes.Paths.UnionWith(project.Restore.Where(Changed));
      }

      foreach(var input in build)
      {
         if(now.Inputs != before?.Inputs && trackedFiles?.MatchesDisk(solution, input.Key) == true) continue;
         changes.Paths.Add(input.Key);
         changes.Projects.UnionWith(AffectedBy(input.Key, input.Value));
      }
      return changes;

      bool Changed(string path) => now.Changed(path, before);

      IEnumerable<IProjectMark> AffectedBy(string path, HashSet<IProjectMark> suspects)
      {
         // Rider tracks the sprojs that import the props file. A new file can shadow another import
         // and have no subscribers yet. In that case keep every sproj beneath it as a suspect.
         var file = VirtualFileSystemPath.Parse(path, InteractionContext.SolutionContext);
         var providers = solution.ProjectsHostContainer().GetComponents<IProjectMarkChangeProvider>();
         var tracked = providers.SelectMany(it => it.GetProjectChanges(file)).Where(suspects.Contains).ToArray();
         return tracked.Length > 0 ? tracked : suspects;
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
}
