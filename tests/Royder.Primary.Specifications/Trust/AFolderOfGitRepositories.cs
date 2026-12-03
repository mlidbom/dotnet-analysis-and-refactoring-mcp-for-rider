using System.Diagnostics;
using System.Text.Json;

namespace Royder.Primary.Specifications.Trust;

/// <summary>
///   Git repositories in a folder of their own under the temporary folder, and a primary's settings file that trusts some
///   of them: <see cref="Named"/>, which the settings name, with a linked worktree, <see cref="Linked"/>;
///   <see cref="Cloned"/>, directly in <see cref="FolderOfRepositories"/>, which the settings name; <see cref="Nested"/>,
///   a level deeper in it; and <see cref="Untrusted"/>, which they don't name. Each checkout has <see cref="AFile"/>.
/// </summary>
public abstract class AFolderOfGitRepositories : IDisposable
{
   protected const string AFile = "Program.cs";

   readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("royder-primary-trust-");

   protected AFolderOfGitRepositories()
   {
      Named = InTheFolder("Named");
      FolderOfRepositories = InTheFolder("Repositories");
      Cloned = Path.Combine(FolderOfRepositories, "Cloned");
      Nested = Path.Combine(FolderOfRepositories, "Group", "Nested");
      Untrusted = InTheFolder("Untrusted");
      Linked = InTheFolder("Linked");
      foreach(var repository in new[] { Named, Cloned, Nested, Untrusted })
      {
         Directory.CreateDirectory(repository);
         File.WriteAllText(Path.Combine(repository, AFile), "");
         Git(repository, "init", "--quiet");
      }
      // A linked worktree checks out a commit.
      Git(Named, "add", AFile);
      Git(Named, "-c", "user.name=Specification", "-c", "user.email=specification@localhost", "commit", "--quiet", "-m", "A file");
      Git(Named, "worktree", "add", "--quiet", Linked);
      TrustInTheSettings(repositories: [Named], folders: [FolderOfRepositories]);
   }

   protected string Named { get; }
   protected string Linked { get; }
   protected string FolderOfRepositories { get; }
   protected string Cloned { get; }
   protected string Nested { get; }
   protected string Untrusted { get; }

   protected string SettingsFile => InTheFolder("settings.json");

   /// <summary>Writes the settings file, trusting <paramref name="repositories"/> and the main checkouts directly in <paramref name="folders"/>.</summary>
   protected void TrustInTheSettings(string[] repositories, string[] folders) =>
      File.WriteAllText(SettingsFile, JsonSerializer.Serialize(new { repositories, repositoryFolders = folders }));

   protected static string GitDirectoryOf(string checkout) => Path.Combine(checkout, ".git");

   protected static void Git(string workingDirectory, params string[] arguments)
   {
      var start = new ProcessStartInfo("git") { WorkingDirectory = workingDirectory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
      foreach(var argument in arguments) start.ArgumentList.Add(argument);
      using var git = Process.Start(start)!;
      var errors = git.StandardError.ReadToEnd();
      git.WaitForExit();
      if(git.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', arguments)} exited with {git.ExitCode}: {errors}");
   }

   string InTheFolder(string relativePath) => Path.Combine(_folder.FullName, relativePath);

   public void Dispose()
   {
      // Git writes its objects read-only, which a recursive delete refuses.
      foreach(var file in _folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.Attributes = FileAttributes.Normal;
      _folder.Delete(recursive: true);
   }
}
