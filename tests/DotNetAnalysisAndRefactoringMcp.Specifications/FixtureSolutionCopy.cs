using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

namespace DotNetAnalysisAndRefactoringMcp.Specifications;

/// <summary>
///   A copy of the fixture solution (<c>tests/DotNetAnalysisAndRefactoringMcp.FixtureSolution</c>), which a sandbox Rider
///   opens: the specifications change their copy, never the original. It is a git repository whose one commit is the
///   copy: what a specification changes there is then changed since <c>HEAD</c>, as the tools that take
///   <c>changedSince</c> see it.
/// </summary>
/// <remarks>
///   The copy outlives the run, and the next run restores it with git rather than copying it again, as Magnus proposed
///   (2026-12-03): what git ignores in it, Rider's builds and NuGet restores, stays, and so do Rider's caches of the files
///   that didn't change. A fresh copy of the 2,400 files of the fixture's Compze costs every run a restore of its 129
///   sprojs and an indexing of all its files.
/// </remarks>
static class FixtureSolutionCopy
{
   /// <summary>
   ///   Makes the copy in <paramref name="folder"/>, as the original is now, with nothing that an earlier run changed: it
   ///   restores the copy there to its commit, and brings in what changed in the original since, or makes the copy afresh
   ///   if there is none.
   /// </summary>
   public static void MakeIn(string folder)
   {
      if(Directory.Exists(Path.Combine(folder, ".git")))
      {
         RestoreItsCommit(folder);
         if(TakeInTheFilesThatDiffer(folder)) Commit(folder, "--amend");
      }
      else
      {
         StartAnEmptyCopyIn(folder);
         TakeInTheFilesThatDiffer(folder);
         Commit(folder);
      }
   }

   /// <summary>
   ///   Undoes what the last run changed: its changes to the committed files, and the files it made. Not the files git
   ///   ignores, which the fixture solution's <c>.gitignore</c> names.
   /// </summary>
   static void RestoreItsCommit(string folder)
   {
      Git(folder, "reset", "--hard", "--quiet");
      Git(folder, "clean", "-d", "--force", "--quiet");
   }

   /// <summary>
   ///   A git repository in <paramref name="folder"/> with no files, in place of whatever was there. Git keeps the bytes
   ///   of its files as they are, with no conversion of line endings, so that a restored file is the original's, byte for
   ///   byte, and <see cref="TakeInTheFilesThatDiffer"/> leaves it be.
   /// </summary>
   static void StartAnEmptyCopyIn(string folder)
   {
      if(Directory.Exists(folder)) DeleteWithItsRepository(folder);
      Directory.CreateDirectory(folder);
      Git(folder, "init", "--quiet");
      Git(folder, "config", "core.autocrlf", "false");
   }

   /// <summary>
   ///   Copies in each file of <see cref="TheFilesOfACopy"/> whose copy differs from it or is missing, and deletes the
   ///   copy's committed files that it doesn't have. Returns whether it changed anything.
   /// </summary>
   static bool TakeInTheFilesThatDiffer(string folder)
   {
      var files = TheFilesOfACopy();
      var differing = files.Where(it => !HoldsTheSameBytes(Path.Combine(folder, it.Key), it.Value)).ToList();
      foreach(var (pathInTheCopy, original) in differing)
      {
         var copy = Path.Combine(folder, pathInTheCopy);
         Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
         File.Copy(original, copy, overwrite: true);
      }

      var gone = CommittedFiles(folder).Where(it => !files.ContainsKey(it)).ToList();
      foreach(var pathInTheCopy in gone) File.Delete(Path.Combine(folder, pathInTheCopy));
      return differing.Count > 0 || gone.Count > 0;
   }

   /// <summary>
   ///   What a copy holds, by its path in the copy, and the file it copies: the original's files but Rider's builds,
   ///   restores and settings, and in its <c>Analyzers</c> folder <see cref="TheFixtureSourceGenerator"/> and
   ///   <see cref="TheFixtureAnalyzer"/>, built with the specifications, which reference them for this:
   ///   <c>Shapes.csproj</c> names the one and <c>Shapes.Drawing.csproj</c> the other, where a copy has them.
   ///   <c>Shapes.Web.csproj</c> references the compiled extension block in <c>Libraries/Glazes.dll</c>.
   /// </summary>
   /// <remarks>
   ///   Neither is a sproj of the fixture solution's: Rider runs a source generator or an analyzer only once it is
   ///   built, and a sproj of its own would show in the tools' answers about the solution.
   /// </remarks>
   static Dictionary<string, string> TheFilesOfACopy()
   {
      var original = Path.Combine(RepositoryRoot.Folder, "tests", TheSandboxWithTheFixtureSolution.SolutionName);
      var files = Directory.GetFiles(original, "*", SearchOption.AllDirectories)
                           .Where(it => !IsRidersOwn(Path.GetRelativePath(original, it)))
                           .ToDictionary(it => Path.GetRelativePath(original, it), it => it, StringComparer.OrdinalIgnoreCase);
      foreach(var analyzer in (string[])[TheFixtureSourceGenerator.AssemblyFileName, TheFixtureAnalyzer.AssemblyFileName, TheFixtureAnalyzer.CodeFixesAssemblyFileName])
         files[Path.Combine("Analyzers", analyzer)] = Path.Combine(AppContext.BaseDirectory, analyzer);
      files[Path.Combine("Libraries", "Glazes.dll")] = Path.Combine(AppContext.BaseDirectory, "Glazes.dll");
      return files;
   }

   /// <summary>Whether a path is in a folder that the fixture solution's <c>.gitignore</c> names: Rider's builds, restores and settings.</summary>
   static bool IsRidersOwn(string pathInTheSolution) =>
      pathInTheSolution.Split(Path.DirectorySeparatorChar).Any(it => it is "bin" or "obj" or ".idea");

   static bool HoldsTheSameBytes(string copy, string original) =>
      File.Exists(copy) && new FileInfo(copy).Length == new FileInfo(original).Length && File.ReadAllBytes(copy).AsSpan().SequenceEqual(File.ReadAllBytes(original));

   /// <summary>The files of the copy's commit, by their path in the copy.</summary>
   static IEnumerable<string> CommittedFiles(string folder) =>
      ExternalCommand.Output("git", ["ls-files", "-z"], folder)
                     .Split('\0', StringSplitOptions.RemoveEmptyEntries)
                     .Select(it => it.Replace('/', Path.DirectorySeparatorChar));

   static void Commit(string folder, params string[] options)
   {
      Git(folder, "add", "--all");
      Git(folder, ["-c", "user.name=Specifications", "-c", "user.email=specifications@localhost", "commit", "--quiet", .. options, "--message", "The fixture solution as copied"]);
   }

   static void Git(string folder, params string[] arguments) => ExternalCommand.Run("git", arguments, folder);

   /// <summary>Git makes the files of its object store read-only, which <see cref="Directory.Delete(string, bool)"/> refuses to delete.</summary>
   static void DeleteWithItsRepository(string folder)
   {
      foreach(var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
         File.SetAttributes(file, FileAttributes.Normal);
      Directory.Delete(folder, recursive: true);
   }
}
