#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.NuGet.Common;
using JetBrains.ProjectModel.NuGet.FileTracking;
using JetBrains.ProjectModel.ProjectsHost;

namespace DotNetAnalysisAndRefactoringMcp.Disk.Restores;

/// <summary>
///   A loaded sproj's MSBuild files and NuGet restore outputs. Rider supplies the same output folder and
///   filenames its own tracker subscribes to, even when the sproj puts them somewhere other than <c>obj</c>.
/// </summary>
sealed class ProjectInputs(IProjectMark mark, string[] build, string[] restore)
{
   public IProjectMark Mark { get; } = mark;
   public string[] Build { get; } = build;
   public string[] Restore { get; } = restore;

   public static ProjectInputs[] Of(ISolution solution)
   {
      var resolver = solution.GetComponent<NuGetRestoreOutputPathResolver>();
      var props = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
      List<ProjectInputs> projects = [];
      foreach(var project in solution.GetAllProjects())
      {
         if(project.ProjectFileLocation.IsEmpty || project.GetProjectMark() is not {} mark || mark.IsSolutionFolder) continue;
         var file = project.ProjectFileLocation;
         var output = resolver.GetRestoreOutputSystemPath(project);
         string[] restore = output.IsEmpty ? [] : [.. NuGetRestoreMarksServiceBase.GetNuGetGeneratedFileNamesForProject(project)
                                                                                 .Select(it => Path.Combine(output.FullPath, it))];
         projects.Add(new ProjectInputs(mark, [file.FullPath, .. DirectoryProps(file.Directory.FullPath)], restore));
      }
      return [.. projects];

      string[] DirectoryProps(string? folder)
      {
         if(folder is null or "") return [];
         if(props.TryGetValue(folder, out var paths)) return paths;
         return props[folder] = [Path.Combine(folder, "Directory.Build.props"), Path.Combine(folder, "Directory.Packages.props"),
                                 .. DirectoryProps(Path.GetDirectoryName(folder))];
      }
   }
}
