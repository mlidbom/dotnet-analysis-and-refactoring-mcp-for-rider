using System.Text.Json;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Warnings;

/// <summary>
///   The file in which the last compile of a sproj left the warnings it reported, beside the assembly it compiled:
///   <c>obj\&lt;configuration&gt;\&lt;target framework&gt;\warnings-of-the-last-compile.sarif</c>, in SARIF 1.0, which
///   <c>Directory.Build.targets</c> has every compile write.
/// </summary>
/// <remarks>
///   MSBuild reports a sproj's warnings only in a build that compiles it: after a build that finds it up to date, its
///   "0 Warning(s)" says nothing of the code. This file tells them, whoever compiled it last, Rider included.
/// </remarks>
sealed class WarningsOfTheLastCompile
{
   const string FileName = "warnings-of-the-last-compile.sarif";

   readonly FileInfo _file;
   readonly string _projectFile;

   WarningsOfTheLastCompile(FileInfo file, string projectFile)
   {
      _file = file;
      _projectFile = projectFile;
   }

   /// <summary>
   ///   The file of the last compile of <paramref name="projectFile"/> in <paramref name="configuration"/>: the latest
   ///   under its <c>obj\&lt;configuration&gt;</c>, as a sproj once compiled for an earlier target framework has one
   ///   beside each assembly. Null when it has none.
   /// </summary>
   public static WarningsOfTheLastCompile? Of(string projectFile, string configuration)
   {
      var folder = Path.Combine(Path.GetDirectoryName(projectFile)!, "obj", configuration);
      if(!Directory.Exists(folder)) return null;
      return Directory.EnumerateFiles(folder, FileName, SearchOption.AllDirectories)
                      .Select(it => new FileInfo(it))
                      .MaxBy(it => it.LastWriteTimeUtc) is {} latest
                ? new WarningsOfTheLastCompile(latest, projectFile)
                : null;
   }

   /// <summary>Whether the compile that wrote it ran at or after <paramref name="timeUtc"/>.</summary>
   public bool WrittenSince(DateTime timeUtc) => _file.LastWriteTimeUtc >= timeUtc;

   /// <summary>
   ///   Its warnings, as MSBuild would have written them. Not those suppressed in the source, which the file holds with
   ///   their <c>suppressionStates</c>: they aren't warnings of the build.
   /// </summary>
   public IEnumerable<Warning> Warnings()
   {
      using var sarif = JsonDocument.Parse(File.ReadAllText(_file.FullName));
      var results = sarif.RootElement.GetProperty("runs")[0].GetProperty("results");
      return results.EnumerateArray()
                    .Where(it => it.TryGetProperty("level", out var level) && level.GetString() == "warning" && !it.TryGetProperty("suppressionStates", out _))
                    .Select(it => Warning.FromTheLine($"{WhereItIs(it)}: warning {it.GetProperty("ruleId").GetString()}: {it.GetProperty("message").GetString()} [{_projectFile}]"))
                    .ToList();
   }

   /// <summary>Where <paramref name="result"/> is, as MSBuild writes it: <c>File.cs(12,5)</c>, or <c>CSC</c> for no file.</summary>
   static string WhereItIs(JsonElement result)
   {
      if(!result.TryGetProperty("locations", out var locations) || locations.GetArrayLength() == 0) return "CSC ";
      var resultFile = locations[0].GetProperty("resultFile");
      var region = resultFile.GetProperty("region");
      return $"{new Uri(resultFile.GetProperty("uri").GetString()!).LocalPath}({region.GetProperty("startLine")},{region.GetProperty("startColumn")})";
   }
}
