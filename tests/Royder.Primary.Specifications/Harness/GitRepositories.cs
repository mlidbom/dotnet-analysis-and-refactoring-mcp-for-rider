using System.Diagnostics;

namespace Royder.Primary.Specifications.Harness;

/// <summary>
///   Git repositories in a folder, for a primary to trust or not: <see cref="Named"/>, which its settings name, with a
///   linked worktree, <see cref="Linked"/>; <see cref="Cloned"/>, directly in <see cref="FolderOfRepositories"/>, which
///   they name too; <see cref="Nested"/>, a level deeper in that folder; and <see cref="Untrusted"/>, which they don't
///   name. Each checkout has a solution, <see cref="TheSolution"/>, and a file, <see cref="AFile"/>.
/// </summary>
sealed class GitRepositories
{
   public const string AFile = "Program.cs";
   public const string TheSolution = "Solution.sln";

   public GitRepositories(string folder)
   {
      Named = Path.Combine(folder, "Named");
      FolderOfRepositories = Path.Combine(folder, "Repositories");
      Cloned = Path.Combine(FolderOfRepositories, "Cloned");
      Nested = Path.Combine(FolderOfRepositories, "Group", "Nested");
      Untrusted = Path.Combine(folder, "Untrusted");
      Linked = Path.Combine(folder, "Linked");
      foreach(var repository in new[] { Named, Cloned, Nested, Untrusted })
      {
         Directory.CreateDirectory(repository);
         File.WriteAllText(FileIn(repository), "");
         File.WriteAllText(SolutionOf(repository), "");
         Git(repository, "init", "--quiet");
      }
      // A linked worktree checks out a commit.
      Git(Named, "add", AFile, TheSolution);
      Git(Named, "-c", "user.name=Specification", "-c", "user.email=specification@localhost", "commit", "--quiet", "-m", "A solution");
      AddTheLinkedWorktree();
   }

   public string Named { get; }
   public string Linked { get; }
   public string FolderOfRepositories { get; }
   public string Cloned { get; }
   public string Nested { get; }
   public string Untrusted { get; }

   public static string FileIn(string checkout) => Path.Combine(checkout, AFile);
   public static string SolutionOf(string checkout) => Path.Combine(checkout, TheSolution);

   public void AddTheLinkedWorktree() => Git(Named, "worktree", "add", "--quiet", Linked);

   public void RemoveTheLinkedWorktree() => Git(Named, "worktree", "remove", Linked);

   /// <summary>A copy of <see cref="Linked"/>, whose <c>.git</c> file points at the folder Git keeps for the original, which points back at it.</summary>
   public string CopyOfTheLinkedWorktree()
   {
      var copy = Linked + " copy";
      Directory.CreateDirectory(copy);
      foreach(var file in Directory.EnumerateFiles(Linked)) File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
      return copy;
   }

   static void Git(string workingDirectory, params string[] arguments)
   {
      var start = new ProcessStartInfo("git") { WorkingDirectory = workingDirectory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
      foreach(var argument in arguments) start.ArgumentList.Add(argument);
      using var git = Process.Start(start)!;
      var errors = git.StandardError.ReadToEnd();
      git.WaitForExit();
      if(git.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', arguments)} exited with {git.ExitCode}: {errors}");
   }
}
