#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.Lifetimes;
using JetBrains.Application.Threading;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.Impl;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost;
using JetBrains.ProjectModel.Properties;
using JetBrains.ReSharper.Feature.Services.Protocol;
using JetBrains.Rider.Model;

namespace DotNetAnalysisAndRefactoringMcp.Serving;

/// <summary>Reports when Rider's Roslyn worker has synchronized its project model and ReSharper has applied
/// its source-generator results, including a result with no generated documents.</summary>
static class SourceGeneratorReadiness
{
   /// <returns>True when synchronized, false while readiness is unconfirmed, or null when the loaded
   /// <paramref name="solution"/> has no analyzer references in projects that support source generators.</returns>
   public static bool? Of(ISolution solution)
   {
      bool? ready = false;
      solution.Locks.TryExecuteWithReadLock(() => ready = ReadUnderLock(solution));
      return ready;
   }

   /// <summary>
   ///   Whether Rider's source generators are up to date with <paramref name="solution"/>, or it has none, within
   ///   <paramref name="howLong"/>: until then a read may find code they generate for a new file missing, such as an
   ///   Avalonia view's <c>InitializeComponent</c>.
   /// </summary>
   /// <remarks>
   ///   On 2026-12-17 <c>get_diagnostics</c> of an Avalonia view just added, in the standalone primary's private Rider, gave
   ///   "Cannot resolve symbol 'InitializeComponent'" before and right after a <c>reload_projects</c>, and nothing 25
   ///   seconds later: the build had them.
   /// </remarks>
   public static async Task<bool> CaughtUpWithin(ISolution solution, TimeSpan howLong, Lifetime lifetime)
   {
      var deadline = DateTime.UtcNow + howLong;
      while(Of(solution) == false)
      {
         if(DateTime.UtcNow >= deadline) return false;
         await Task.Delay(BetweenChecks, lifetime).ConfigureAwait(false);
      }
      return true;
   }

   static readonly TimeSpan BetweenChecks = TimeSpan.FromMilliseconds(50);

   static bool? ReadUnderLock(ISolution solution)
   {
      var model = solution.TryGetComponent<IProjectModelMonitor>();
      if(model?.Loaded.Value != true || !model.Ready.Value) return false;
      if(!solution.GetAllProjects().Any(HasApplicableAnalyzerReferences)) return null;

      var generators = solution.TryGetComponent<ISourceGeneratorMonitor>();
      if(generators?.Initialized.Value != true) return false;

      // Rider also initializes the generator monitor when Roslyn is disabled. Its presenter publishes
      // RoslynReady after worker synchronization. Read the existing model without creating a protocol extension.
      var worker = solution.GetProtocolSolution().GetExtension<RoslynFrontendModel>("roslynFrontendModel");
      return generators.IsUpToDate.Value && worker?.RoslynReady.Maybe.ValueOrDefault == true;
   }

   static bool HasApplicableAnalyzerReferences(IProject project)
   {
      if(!project.IsProjectFromUserView() || project.IsSolutionFolder() || project.IsSharedProject()) return false;
      var language = project.ProjectProperties.DefaultLanguage;
      if(language != ProjectLanguage.CSHARP && language != ProjectLanguage.VBASIC) return false;
      return project.TargetFrameworkIds.Any(framework => project.GetModuleReferences(framework).OfType<IRoslynAnalyzerReference>().Any());
   }
}
