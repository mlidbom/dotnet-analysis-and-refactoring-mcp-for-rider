#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost;

namespace DotNetAnalysisAndRefactoringMcp.Disk.Restores;

/// <summary>
///   The inputs of all loaded sprojs, with one entry per path even for a props file shared by every sproj.
///   A load can change both which sprojs are present and where their restore outputs go. Reuse this list
///   only between loads. Rider accumulates the duration of every load for this solution.
/// </summary>
sealed class SolutionInputs
{
   readonly TimeSpan _reloads;
   readonly Dictionary<string, int> _indices;
   public ProjectInputs[] Projects { get; }
   public string[] Paths { get; }

   SolutionInputs(ProjectInputs[] projects, TimeSpan reloads)
   {
      _reloads = reloads;
      Projects = projects;
      Paths = projects.SelectMany(it => it.Build.Concat(it.Restore)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
      _indices = new Dictionary<string, int>(Paths.Length, StringComparer.OrdinalIgnoreCase);
      for(var index = 0; index < Paths.Length; index++) _indices.Add(Paths[index], index);
   }

   public bool StillCurrent(ISolutionHost host) => host.GetTotalReloadsTime() == _reloads;

   public static async Task<SolutionInputs> Of(ISolution solution, ISolutionHost host, McpToolExecution execution)
   {
      var reloads = host.GetTotalReloadsTime();
      var projects = await execution.Read(() => ProjectInputs.Of(solution)).ConfigureAwait(false);
      return new SolutionInputs(projects, reloads);
   }

   public int? IndexOf(string path) => _indices.TryGetValue(path, out var index) ? index : null;
}
