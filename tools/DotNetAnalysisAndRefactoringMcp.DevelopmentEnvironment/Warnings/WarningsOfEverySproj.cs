using System.Text.RegularExpressions;
using Compze.Internals.SystemCE;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Warnings;

/// <summary>
///   The warnings in every sproj of the repository's solution once a build of it has ended, whether that build compiled
///   the sproj or found it up to date. Royder builds at the strictest analysis level and makes no warning an error
///   (<c>Directory.Build.props</c>): work in progress builds and runs with warnings, and <c>everyday deploy</c> refuses
///   any, so that none reaches the everyday Riders.
/// </summary>
/// <remarks>
///   The warnings of a build are those it reported, which MSBuild's file logger wrote, and, for each sproj it didn't
///   compile, those its last compile reported (<see cref="WarningsOfTheLastCompile"/>). What MSBuild reports of a sproj
///   it didn't compile, such as NuGet's warnings of its packages, it reports in every build, so the file logger has
///   them either way. Taken from the tooling's <c>src/WarningsOfEverySproj.psm1</c>, as that from Compze's C-Build.
/// </remarks>
public sealed partial class WarningsOfEverySproj
{
   WarningsOfEverySproj(IReadOnlyList<Warning> warnings, int sprojs, int compiledByTheBuild)
   {
      Warnings = warnings;
      Sprojs = sprojs;
      CompiledByTheBuild = compiledByTheBuild;
   }

   /// <summary>Each warning, once.</summary>
   public IReadOnlyList<Warning> Warnings { get; }

   /// <summary>How many sprojs the solution has.</summary>
   public int Sprojs { get; }

   /// <summary>How many of them the build compiled: the others' warnings are those of their last compile.</summary>
   public int CompiledByTheBuild { get; }

   /// <summary>
   ///   Builds the repository's solution in <paramref name="configuration"/>, with at most 8 MSBuild nodes as the plugin's
   ///   build, and returns its warnings. Release by default, as <c>everyday deploy</c> builds the plugin: the deploy's
   ///   build then compiles nothing again. Throws when the build fails.
   /// </summary>
   public static WarningsOfEverySproj OfABuildOfTheSolution(string configuration = "Release")
   {
      var solution = Path.Combine(RepositoryRoot.Folder, RepositoryRoot.SolutionName + ".sln");
      Directory.CreateDirectory(RoyderFolder.InTheTemporaryFolder);
      var warningsTheBuildReported = Path.Combine(RoyderFolder.InTheTemporaryFolder, $"warnings-of-a-build-{Guid.NewGuid():N}.log");
      var buildStartedAtUtc = DateTime.UtcNow;
      try
      {
         ExternalCommand.Run("dotnet",
                             ["build", solution, "-c", configuration, "-maxCpuCount:8", "-v", "quiet", "-nologo", "-consoleLoggerParameters:ErrorsOnly;NoSummary",
                              "-fileLogger", $"-fileLoggerParameters:LogFile={warningsTheBuildReported};WarningsOnly;Verbosity=quiet"],
                             RepositoryRoot.Folder);
         return After(solution, configuration, buildStartedAtUtc, warningsTheBuildReported);
      }
      finally { File.Delete(warningsTheBuildReported); }
   }

   /// <summary>
   ///   How many warnings of each rule there are, most first, each with how many sprojs they are in; then, unless
   ///   <paramref name="countsOnly"/>, each warning.
   /// </summary>
   public static IEnumerable<string> Described(IReadOnlyCollection<Warning> warnings, bool countsOnly)
   {
      foreach(var rule in warnings.GroupBy(it => it.Rule).OrderByDescending(it => it.Count()).ThenBy(it => it.Key, StringComparer.Ordinal))
      {
         var inSprojs = rule.Select(it => it.Sproj).Distinct().Count();
         yield return $"{rule.Count(),6} {rule.Key} in {inSprojs} sproj{(inSprojs == 1 ? "" : "s")}";
      }

      if(countsOnly) yield break;
      foreach(var warning in warnings) yield return warning.Line;
   }

   /// <summary>The line that ends what is said of them: how many warnings in how many sprojs, and how many it compiled.</summary>
   public string Summary => $"Warnings in all {Sprojs} sprojs: {Warnings.Count}. The build compiled {CompiledByTheBuild} of them; the others' are those of their last compile.";

   /// <exception cref="InvalidOperationException">
   ///   A sproj the build didn't compile left no file of its last compile's warnings: its warnings would be unknown, which
   ///   can't be, as every compile writes it, and a change to <c>Directory.Build.targets</c> compiles every sproj again.
   /// </exception>
   static WarningsOfEverySproj After(string solution, string configuration, DateTime buildStartedAtUtc, string warningsTheBuildReported)
   {
      var warnings = new List<Warning>();
      var seen = new HashSet<string>(StringComparer.Ordinal);
      if(File.Exists(warningsTheBuildReported))
      {
         foreach(var line in File.ReadLines(warningsTheBuildReported).Where(it => it.ContainsOrdinal(": warning ")))
            Add(Warning.FromTheLine(line.Trim()));
      }

      var sprojs = SprojsOf(solution);
      var compiledByTheBuild = 0;
      var unknown = new List<string>();
      foreach(var sproj in sprojs)
      {
         switch(WarningsOfTheLastCompile.Of(sproj, configuration))
         {
            case null:
               unknown.Add(sproj);
               break;
            case {} lastCompile when lastCompile.WrittenSince(buildStartedAtUtc):
               compiledByTheBuild++;
               break;
            case {} lastCompile:
               foreach(var warning in lastCompile.Warnings()) Add(warning);
               break;
         }
      }

      if(unknown.Count > 0)
         throw new InvalidOperationException($"The warnings of {unknown.Count} sprojs are unknown: the build didn't compile them, and their last compiles left no "
                                           + $"warnings-of-the-last-compile.sarif under obj\\{configuration} (Directory.Build.targets):\n{string.Join('\n', unknown)}");

      return new WarningsOfEverySproj(warnings, sprojs.Count, compiledByTheBuild);

      void Add(Warning warning)
      {
         if(seen.Add(warning.Line)) warnings.Add(warning);
      }
   }

   /// <summary>The full path of each sproj's project file that <paramref name="solution"/> lists.</summary>
   static List<string> SprojsOf(string solution) =>
      File.ReadLines(solution)
          .Select(it => ProjectOfASolution().Match(it))
          .Where(it => it.Success)
          .Select(it => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(solution)!, it.Groups["path"].Value.Replace('\\', Path.DirectorySeparatorChar))))
          .ToList();

   [GeneratedRegex("""^Project\("\{[^}]+\}"\) = "[^"]*", "(?<path>[^"]+\.\w+proj)",""")]
   private static partial Regex ProjectOfASolution();
}
