using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentTools;

/// <summary>
///   The keeper of a <see cref="SandboxExperiment"/>: these development tools again, as a <see cref="DetachedProcess"/>
///   running the command <c>sandbox keep-the-turn</c>, which holds the sandbox turn for the experiment after the
///   <c>sandbox start</c> that began it has returned.
/// </summary>
/// <remarks>
///   It runs from a copy of this build under the temporary folder, not from the build output: running there for an
///   hour, it would hold the output's files open, and a build of the development tools, which each <c>dotnet run</c> of
///   them begins with, could not replace them. <c>sandbox stop</c>, which would end it, couldn't run either.<br/>
///   A copy for each build, named by its assemblies' module version ids, which the compiler gives every build of
///   different code: the next experiment with the same build runs from it again.
/// </remarks>
static class SandboxTurnKeeper
{
   /// <summary>
   ///   Starts a keeper that holds the turn until <paramref name="until"/> at the latest, from its copy of this build:
   ///   <c>sandbox keep-the-turn {until}</c>, which runs <see cref="Keep"/>.
   /// </summary>
   public static Process Start(DateTime until)
   {
      var copy = CopyOfThisBuild();
      var program = Path.Combine(copy, $"{Assembly.GetEntryAssembly()!.GetName().Name}.exe");
      return DetachedProcess.Start(program, ["sandbox", "keep-the-turn", until.ToString("O", CultureInfo.InvariantCulture)], workingFolder: copy);
   }

   /// <summary>
   ///   What the keeper's command does: <see cref="SandboxExperiment.Keep"/> until <paramref name="until"/>, as
   ///   <see cref="Start"/> wrote it in the command.
   /// </summary>
   public static void Keep(string until) => SandboxExperiment.Keep(DateTime.Parse(until, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

   /// <summary>
   ///   The folder of this build's copy, with each file of the build copied unless it is there already: from an earlier
   ///   experiment, of which the machine's cleaning of the temporary folder may have left only the files a keeper held open.
   /// </summary>
   static string CopyOfThisBuild()
   {
      var build = AppContext.BaseDirectory;
      var copy = Path.Combine(RoyderFolder.InTheTemporaryFolder, "sandbox-turn-keeper", BuildId());
      foreach(var file in Directory.EnumerateFiles(build, "*", SearchOption.AllDirectories))
      {
         var copied = Path.Combine(copy, Path.GetRelativePath(build, file));
         if(File.Exists(copied)) continue;
         Directory.CreateDirectory(Path.GetDirectoryName(copied)!);
         File.Copy(file, copied);
      }

      return copy;
   }

   static string BuildId() =>
      string.Join('-', new[] { Assembly.GetEntryAssembly()!, typeof(SandboxExperiment).Assembly }.Select(it => it.ManifestModule.ModuleVersionId.ToString("N")[..12]));
}
