using System.Diagnostics;
using Royder.Primary.Specifications.Harness;
using Xunit;

[assembly: AssemblyFixture(typeof(GitRepositories))]

namespace Royder.Primary.Specifications.Harness;

/// <summary>
///   Git repositories in a folder, for a primary to trust or not: <see cref="Named"/>, which its settings name, with a
///   linked worktree, <see cref="Linked"/>; <see cref="Cloned"/>, directly in <see cref="FolderOfRepositories"/>, which
///   they name too; <see cref="Nested"/>, a level deeper in that folder; and <see cref="Untrusted"/>, which they don't
///   name. Each checkout has a solution, <see cref="TheSolution"/>, and a file, <see cref="AFile"/>.
/// </summary>
sealed class GitRepositories : IDisposable
{
   public const string AFile = "Program.cs";
   public const string TheSolution = "Solution.sln";

   readonly DirectoryInfo _folder;
   public string Named => Path.Combine(_folder.FullName, "Named");
   public string Linked => Path.Combine(_folder.FullName, "Linked");
   public string FolderOfRepositories => Path.Combine(_folder.FullName, "Repositories");
   public string Cloned => Path.Combine(FolderOfRepositories, "Cloned");
   public string Nested => Path.Combine(FolderOfRepositories, "Group", "Nested");
   public string Untrusted => Path.Combine(_folder.FullName, "Untrusted");

   GitRepositories(DirectoryInfo folder) => _folder = folder;

   /// <summary>xUnit creates these repositories once for the assembly. Specifications that change them take a copy.</summary>
   public GitRepositories() : this(Directory.CreateTempSubdirectory("royder-repository-template-"))
   {
      try { InitializeWithGit(); }
      catch { Dispose(); throw; }
   }

   /// <summary>An independent copy, including the linked worktree's two-way registration.</summary>
   public GitRepositories CopyTo(string folder)
   {
      var copy = new GitRepositories(Directory.CreateDirectory(folder));
      try
      {
         Microsoft.VisualBasic.FileIO.FileSystem.CopyDirectory(_folder.FullName, folder);
         return copy;
      }
      catch { copy.Dispose(); throw; }
   }

   void InitializeWithGit()
   {
      foreach(var repository in new[] { Named, Cloned, Nested, Untrusted })
      {
         Directory.CreateDirectory(repository);
         File.WriteAllText(FileIn(repository), "");
         File.WriteAllText(SolutionOf(repository), "");
         Git(repository, "init", "--quiet", "--template=");
      }
      // A linked worktree checks out a commit.
      Git(Named, "add", AFile, TheSolution);
      Git(Named, "-c", "user.name=Specification", "-c", "user.email=specification@localhost", "commit", "--quiet", "-m", "A solution");
      AddTheLinkedWorktree();
   }

   public static string FileIn(string checkout) => Path.Combine(checkout, AFile);
   public static string SolutionOf(string checkout) => Path.Combine(checkout, TheSolution);

   /// <summary>Git writes relative registration paths so each copy's worktree points to its own main checkout and back.</summary>
   public void AddTheLinkedWorktree() => Git(Named, "worktree", "add", "--relative-paths", "--quiet", Linked);

   public void RemoveTheLinkedWorktree() => Git(Named, "worktree", "remove", Linked);

   /// <summary>A copy of <see cref="Linked"/>, whose <c>.git</c> file points at the folder Git keeps for the original, which points back at it.</summary>
   public string CopyOfTheLinkedWorktree()
   {
      var copy = Linked + " copy";
      Directory.CreateDirectory(copy);
      foreach(var file in Directory.EnumerateFiles(Linked)) File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
      return copy;
   }

   public void Dispose()
   {
      // Git writes its objects read-only, which a recursive delete refuses.
      foreach(var file in _folder.EnumerateFiles("*", SearchOption.AllDirectories))
         if(file.IsReadOnly) file.IsReadOnly = false;
      _folder.Delete(recursive: true);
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
