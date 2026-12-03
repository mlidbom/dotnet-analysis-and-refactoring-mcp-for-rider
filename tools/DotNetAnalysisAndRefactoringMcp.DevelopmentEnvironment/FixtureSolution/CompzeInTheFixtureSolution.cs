using System.Formats.Tar;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.FixtureSolution;

/// <summary>
///   The fixture solution's frozen copy of Compze, Magnus's own libraries: the source of one commit of it, in the folder
///   <c>Compze</c> of <c>tests/DotNetAnalysisAndRefactoringMcp.FixtureSolution</c>, with each of its sprojs listed in the
///   fixture's solution file. It gives the solution that every specification runs against a real codebase's size and
///   shape: about 2,100 files of C# in 129 sprojs, hundreds of files in one namespace, ASP.NET Core, source generators,
///   and 20 solution files side by side.
/// </summary>
/// <remarks>
///   The hand-written sprojs beside it are what the specifications' exact answers come from. This copy is there so that a
///   change that is slow or breaks at a real solution's size fails a specification: with 56 files, the fixture passed a
///   rename check that made each rename in a real solution take 116 s instead of 2 s (2026-12-02).
/// </remarks>
public static class CompzeInTheFixtureSolution
{
   const string FixtureSolutionName = "DotNetAnalysisAndRefactoringMcp.FixtureSolution";
   const string FolderName = "Compze";

   /// <summary>The solution folder of the fixture's solution file that lists the copy's sprojs.</summary>
   const string SolutionFolderName = "/Compze/";

   /// <summary>Compze's solution file that lists every sproj of it.</summary>
   const string AllSprojsSolution = "Compze.AllProjects.slnx";

   /// <summary>
   ///   Compze's folders that hold no source of its solutions: its aigents' configuration, its IDE settings, its CI's
   ///   workflows, and its documents.
   /// </summary>
   static readonly string[] FoldersLeftOut = [".claude/", ".idea/", ".vscode/", ".github/workflows/", ".github/actions/", "dev_docs/"];

   /// <summary>
   ///   Compze's root files that configure git or an aigent, not its solutions. Its root <c>.gitignore</c> would also
   ///   decide which of the copy's files this repository tracks.
   /// </summary>
   static readonly string[] RootFilesLeftOut = [".gitignore", ".gitattributes", ".mcp.json"];

   /// <summary>
   ///   Kinds of file that are neither C# nor what a sproj or a solution needs to load: documents, scripts, images, fonts,
   ///   a website's assets and NCrunch's settings. Some of Compze's sprojs list such files as <c>None</c> items, which then
   ///   find none.
   /// </summary>
   static readonly string[] ExtensionsLeftOut =
      [".md", ".ps1", ".psm1", ".psd1", ".py", ".yml", ".patch", ".png", ".ico", ".svg", ".ttf", ".eot", ".woff", ".woff2", ".js", ".css", ".map", ".ncrunchsolution", ".ncrunchproject"];

   static string FixtureSolutionFolder => Path.Combine(RepositoryRoot.Folder, "tests", FixtureSolutionName);

   /// <summary>The folder of the copy.</summary>
   public static string Folder => Path.Combine(FixtureSolutionFolder, FolderName);

   /// <summary>
   ///   Replaces the copy with the source of <paramref name="commitish"/>, from the clone of Compze in
   ///   <paramref name="clone"/>, writes the copy's README with the commit, and lists the copy's sprojs in the fixture's
   ///   solution file in place of those it listed.
   /// </summary>
   public static TakenCompze TakeFrom(string clone, string commitish)
   {
      var commit = Git(clone, "rev-parse", "--verify", commitish + "^{commit}");
      var date = Git(clone, "show", "--no-patch", "--format=%cs", commit);
      ReplaceTheFilesWithThoseOf(clone, commit);
      WriteTheReadme(commit, date);
      ListTheSprojsInTheFixturesSolutionFile();
      return new TakenCompze(commit, FilesThisRepositoryIgnores());
   }

   /// <summary>
   ///   The copy's files that this repository's <c>.gitignore</c> files leave out, by their path in the repository: a
   ///   folder of Compze's named <c>Packages</c> was, through the line <c>packages/</c> (2026-12-03). Committed without
   ///   them, the copy would lack files that its sprojs compile.
   /// </summary>
   static IReadOnlyList<string> FilesThisRepositoryIgnores() =>
      Git(RepositoryRoot.Folder, "ls-files", "--others", "--ignored", "--exclude-standard", "--", Folder)
         .Split('\n', StringSplitOptions.RemoveEmptyEntries);

   static void ReplaceTheFilesWithThoseOf(string clone, string commit)
   {
      var archive = Path.Combine(Path.GetTempPath(), $"compze-{commit}.tar");
      Git(clone, "archive", "--format=tar", $"--output={archive}", commit);
      try
      {
         if(Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
         using var reader = new TarReader(File.OpenRead(archive));
         while(reader.GetNextEntry() is {} entry)
         {
            if(entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || !IsTaken(entry.Name)) continue;
            var destination = Path.Combine(Folder, entry.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: false);
         }
      }
      finally
      {
         File.Delete(archive);
      }
   }

   static bool IsTaken(string pathInCompze) =>
      !FoldersLeftOut.Any(it => pathInCompze.StartsWith(it, StringComparison.Ordinal))
      && !RootFilesLeftOut.Contains(pathInCompze)
      && !ExtensionsLeftOut.Contains(Path.GetExtension(pathInCompze), StringComparer.OrdinalIgnoreCase);

   /// <summary>
   ///   Lists every sproj of the copy that <see cref="AllSprojsSolution"/> lists in the solution folder
   ///   <see cref="SolutionFolderName"/> of the fixture's solution file. Compze's FlexRef then makes each reference between
   ///   them a project reference, as in Compze's own solutions: it reads which sprojs the open solution lists, and makes a
   ///   reference to one it doesn't list a reference to its NuGet package.
   /// </summary>
   static void ListTheSprojsInTheFixturesSolutionFile()
   {
      var solutionFile = Path.Combine(FixtureSolutionFolder, FixtureSolutionName + ".slnx");
      var solution = XDocument.Load(solutionFile);
      solution.Root!.Elements("Folder").Where(it => (string?)it.Attribute("Name") == SolutionFolderName).Remove();
      solution.Root.Add(new XElement("Folder",
                                     new XAttribute("Name", SolutionFolderName),
                                     SprojsOfCompzesSolution().Select(it => new XElement("Project", new XAttribute("Path", $"{FolderName}/{it}")))));
      var text = new StringBuilder();
      using(var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true, IndentChars = "  ", NewLineChars = "\n" }))
         solution.Save(writer);
      File.WriteAllText(solutionFile, text.Append('\n').ToString());
   }

   static IEnumerable<string> SprojsOfCompzesSolution() =>
      XDocument.Load(Path.Combine(Folder, AllSprojsSolution))
               .Descendants("Project")
               .Select(it => (string)it.Attribute("Path")!)
               .Where(it => it.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(Folder, it)))
               .Order(StringComparer.Ordinal);

   static void WriteTheReadme(string commit, string date) =>
      File.WriteAllText(Path.Combine(Folder, "README.md"),
                        $"""
                         # Compze, frozen at one commit

                         The source of [Compze](https://github.com/mlidbom/Compze), Magnus's own libraries, at one commit: it gives the
                         fixture solution, which every specification opens in the sandbox Rider, the size and shape of a real codebase.

                         - **The commit:** `{commit}`, of {date}, on Compze's `main`.
                         - **Its sprojs:** each one that `{AllSprojsSolution}` lists, in the solution folder `{SolutionFolderName}` of
                           `{FixtureSolutionName}.slnx`. Compze's FlexRef makes each reference between them a project reference, as in
                           Compze's own solutions, since that solution lists them all.
                         - **Its own solution files** are here too: the 20 solutions side by side that Royder's choice of a solution
                           for a file (`Serving/Routing/SolutionFit`) exists for.
                         - **Left out:** the folders {string.Join(", ", FoldersLeftOut.Select(it => $"`{it}`"))}; the root files
                           {string.Join(", ", RootFilesLeftOut.Select(it => $"`{it}`"))}; and the files of the kinds
                           {string.Join(", ", ExtensionsLeftOut.Select(it => $"`{it}`"))}. Neither C# nor what a sproj or a solution
                           needs to load.

                         Text searches of this repository pass over this folder: see `.ignore` at its root.

                         Don't change it by hand. To take another commit of Compze, from a clone of it:

                             dotnet run --project tools/DotNetAnalysisAndRefactoringMcp.DevelopmentTools -- fixture take-compze <clone> [<commit>]

                         That replaces this folder, this file included, and the sprojs listed in the fixture's solution file. The
                         specifications that time calls on Compze's code name its types and namespaces: run the specifications, and
                         fix those that the new commit broke.

                         """.ReplaceLineEndings("\n"));

   static string Git(string folder, params string[] arguments) => ExternalCommand.Output("git", arguments, folder).Trim();
}

/// <summary>What <see cref="CompzeInTheFixtureSolution.TakeFrom"/> took: the commit, and the files that this repository's git would leave out.</summary>
public sealed record TakenCompze(string Commit, IReadOnlyList<string> FilesThisRepositoryIgnores);
