using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving;

public partial class When_routing_files_with_only_one_solution_open
{
   /// <summary>
   ///   A detached copy of the fixture's Git work tree, removed once the calls against it have finished. Of its files it
   ///   checks out only <see cref="Circle"/>, which the calls name.
   /// </summary>
   /// <remarks>
   ///   A checkout of the whole fixture, Compze's 2,400 files with it, took each fact 10 to 25 s (2026-12-03), and the
   ///   open solution's file watcher saw every one of its files.
   /// </remarks>
   sealed class TemporaryWorkTree : IDisposable
   {
      readonly string _openWorkTree;
      public string Folder { get; }

      public TemporaryWorkTree(string openWorkTree, string parent)
      {
         _openWorkTree = openWorkTree;
         Folder = Path.GetFullPath(Path.Combine(openWorkTree, parent, $"Routing-{Guid.NewGuid():N}"));
         ExternalCommand.Run("git", ["worktree", "add", "--quiet", "--no-checkout", "--detach", Folder, "HEAD"], _openWorkTree);
         ExternalCommand.Run("git", ["sparse-checkout", "set", "--no-cone", $"/{Circle}"], Folder);
         ExternalCommand.Run("git", ["reset", "--quiet", "--hard", "HEAD"], Folder);
      }

      public void Dispose() => ExternalCommand.Run("git", ["worktree", "remove", Folder], _openWorkTree);
   }
}
