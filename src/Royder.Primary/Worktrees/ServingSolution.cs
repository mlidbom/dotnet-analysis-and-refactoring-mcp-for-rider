using DotNetAnalysisAndRefactoringMcp.Serving.Routing;
using Royder.Primary.Transport;

namespace Royder.Primary.Worktrees;

/// <summary>
///   A solution a call can be routed to: one a desktop Rider has open, which answers for it at its endpoint, or one the
///   private Rider has open, or is to open, whose calls reach its backend through its <see cref="ManagedWorktree"/>.
/// </summary>
sealed class ServingSolution(string name, string path, int toolCount, RiderEndpoint? desktopRiders) : SolutionLocation(name, path)
{
   /// <summary>The desktop Riders' endpoint, which answers for it: null for a solution of the private Rider.</summary>
   public RiderEndpoint? DesktopRiders { get; } = desktopRiders;

   /// <summary>Whether the private Rider has it open, or is to open it.</summary>
   public bool Managed => DesktopRiders == null;
   public override int ToolCount { get; } = toolCount;
   public override string WorkTree { get; } = RequestedPath.WorkTreeOf(Path.GetDirectoryName(path)) ?? Path.GetDirectoryName(path)!;

   public override string Absolute(string path)
   {
      var inSolution = Path.GetFullPath(path, Folder);
      if(File.Exists(inSolution) || Directory.Exists(inSolution)) return inSolution;
      var inWorktree = Path.GetFullPath(path, WorkTree);
      return File.Exists(inWorktree) || Directory.Exists(inWorktree) ? inWorktree : inSolution;
   }
}
