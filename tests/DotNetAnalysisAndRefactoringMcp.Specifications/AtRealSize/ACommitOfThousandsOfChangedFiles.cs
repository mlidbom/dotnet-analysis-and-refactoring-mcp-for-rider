using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   A commit beside the fixture copy's own, made from it, that changes each C# file of its Compze, 2,108 of them,
///   changes 5 of its sprojs and adds 300 C# files: about as large a change as the fast-forward of 2,519 files after which
///   an agent's renames went wrong on 2026-12-03. A git checkout of it, and back, changes them all on disk at once.
/// </summary>
/// <remarks>
///   Made in a git worktree of the copy's repository outside the copy, so that Rider sees none of it until the checkout.
/// </remarks>
static class ACommitOfThousandsOfChangedFiles
{
   const int AddedFiles = 300;
   const int ChangedSprojs = 5;

   /// <summary>Makes the commit in the repository of the copy in <paramref name="copy"/>, and returns its id.</summary>
   public static string MakeIn(string copy)
   {
      var worktree = Path.Combine(Path.GetTempPath(), $"fixture-large-change-{Guid.NewGuid():N}");
      Git(copy, "worktree", "add", "--quiet", "--detach", worktree, "HEAD");
      try
      {
         var compze = Path.Combine(worktree, "Compze");
         var number = 0;
         foreach(var file in Directory.GetFiles(compze, "*.cs", SearchOption.AllDirectories))
            File.AppendAllText(file, $"\n// Changed by a large change, {number++}.\n");
         foreach(var sproj in Directory.GetFiles(compze, "*.csproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Take(ChangedSprojs))
            File.AppendAllText(sproj, "\n<!-- Changed by a large change. -->\n");

         var added = Directory.CreateDirectory(Path.Combine(compze, "src", "Compze.Abstractions", "LargeChange")).FullName;
         for(var index = 0; index < AddedFiles; index++)
            File.WriteAllText(Path.Combine(added, $"Added{index}.cs"),
                              $"namespace Compze.LargeChange;\n\npublic static class Added{index}\n{{\n   public static int Value => {index};\n}}\n");

         Git(worktree, "add", "--all");
         Git(worktree, "-c", "user.name=Specifications", "-c", "user.email=specifications@localhost", "commit", "--quiet", "--message", "A large change");
         return ExternalCommand.Output("git", ["rev-parse", "HEAD"], worktree).Trim();
      }
      finally
      {
         Git(copy, "worktree", "remove", "--force", worktree);
      }
   }

   static void Git(string folder, params string[] arguments) => ExternalCommand.Run("git", arguments, folder);
}
