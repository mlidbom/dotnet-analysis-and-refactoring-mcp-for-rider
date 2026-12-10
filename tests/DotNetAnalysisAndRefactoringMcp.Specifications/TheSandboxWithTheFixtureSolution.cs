using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Compze.Internals.SystemCE;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Plugin;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

namespace DotNetAnalysisAndRefactoringMcp.Specifications;

/// <summary>
///   The sandbox Rider running this working tree's build of the plugin, with a fresh copy of the fixture solution
///   (<c>tests/DotNetAnalysisAndRefactoringMcp.FixtureSolution</c>) open and indexed. Every specification calls the
///   plugin's tools there, through <see cref="McpServer"/>.
/// </summary>
/// <remarks>
///   Set up once for the whole run: it builds the plugin, puts it in the sandbox, and restarts the sandbox, which takes
///   a minute or two. The sandbox is stopped after the run, and after a setup that failed: a sandbox left running holds
///   gigabytes of Magnus's memory (2026-11-17). <c>sandbox start</c> opens the copy again, to look at its state.<br/>
///   The run holds the <see cref="SandboxTurn"/> throughout, so it waits for any other run of sandbox Riders on the
///   machine, this repository's or the symbol linker's, and for another checkout's <see cref="SandboxExperiment"/>, to
///   end first. This checkout's experiment it ends: it would otherwise wait for its own checkout's experiment for up to
///   an hour, and stop its sandbox anyway.
/// </remarks>
public sealed class TheSandboxWithTheFixtureSolution : IDisposable
{
   /// <summary>
   ///   The fixture solution's name, its folder's and its solution file's, prefixed with the plugin's, so that a Rider
   ///   with it open, and the solution's name in the tools' answers, don't read as another project's fixture solution.
   /// </summary>
   public const string SolutionName = "DotNetAnalysisAndRefactoringMcp.FixtureSolution";

   /// <summary>The fixture solution's solution file, at the root of its folder.</summary>
   public const string SolutionFile = SolutionName + ".slnx";

   /// <summary>
   ///   How long, in seconds, a batch of edits goes on starting edits in the sandbox, instead of the 40 everywhere else:
   ///   a specification's batch runs out of time in seconds, not in most of a minute.
   /// </summary>
   /// <remarks>
   ///   Set by the environment variable <c>DOTNET_ANALYSIS_AND_REFACTORING_MCP_BATCH_SECONDS</c>, which the sandbox Rider
   ///   inherits from this process. Ten seconds is several times what the other specifications' batches take.
   /// </remarks>
   public const int BatchSeconds = 10;

   readonly SpecificationRunTimes _times = new();
   readonly SandboxTurn _turn;
   readonly bool _setUp;
   readonly string _solutionFolder;
   readonly SandboxRider _sandbox;
   readonly PluginBuild _build;

   public TheSandboxWithTheFixtureSolution()
   {
      if(SandboxExperiment.OfThisCheckout() is {} experiment)
      {
         Console.Error.WriteLine($"Ending {experiment}, to run the specifications.");
         experiment.End();
      }

      _turn = SandboxTurn.Take($"the specifications in {RepositoryRoot.Folder}");
      _times.Took("waiting for the sandbox turn");
      var rider = RiderInstallation.OfThisUser();
      var sandbox = _sandbox = new SandboxRider(rider);
      try
      {
         _build = PluginBuild.FromTheWorkingTree(rider);
         _times.Took("building the plugin");
         sandbox.Stop();
         sandbox.Install(_build);
         _times.Took("installing it");
         _solutionFolder = Path.Combine(sandbox.SolutionsFolder, SolutionName);
         FixtureSolutionCopy.MakeIn(_solutionFolder);
         _times.Took("making the fixture solution's copy");
         Environment.SetEnvironmentVariable("DOTNET_ANALYSIS_AND_REFACTORING_MCP_BATCH_SECONDS", BatchSeconds.ToString(CultureInfo.InvariantCulture));
         // A specification's call may hold Rider's main thread, and have a shorter timeout, by its _meta.
         Environment.SetEnvironmentVariable("DOTNET_ANALYSIS_AND_REFACTORING_MCP_FAULTS_FOR_SPECIFICATIONS", "allowed");
         sandbox.Start(PathOf(SolutionFile));
         _times.Took("opening it");
         WaitUntilTheSolutionResolves();
         _times.Took("waiting until it resolves");
         WaitUntilTheSourceGeneratorsRan();
         _times.Took("waiting for its source generators");
         CallEveryToolThatChangesNothingOnce();
         _times.Took("calling each tool once");
         _setUp = true;
      }
      catch
      {
         // A fixture whose constructor throws is never disposed.
         Dispose();
         throw;
      }
   }

   /// <summary>
   ///   Stops the sandbox Rider once the run is over, notes the run's <see cref="SpecificationRunTimes"/>, and ends the
   ///   run's <see cref="SandboxTurn"/>, even if stopping failed.
   /// </summary>
   public void Dispose()
   {
      try
      {
         _times.Took(_setUp ? "running the specifications" : "failing to set up");
         _sandbox.Stop();
         _times.Took("stopping the sandbox");
         _times.AppendTo(_sandbox.SpecificationRunsLog, RepositoryRoot.Folder);
      }
      finally
      {
         _turn.Dispose();
      }
   }

   /// <summary>This run's build of the plugin, from the working tree.</summary>
   public PluginBuild Build => _build;

   /// <summary>The plugin's MCP server in the sandbox.</summary>
   public SandboxMcpServer McpServer { get; } = new(SandboxRider.McpPort);

   /// <summary>
   ///   Deploys this run's tools build to the sandbox again, as a new build, which the sandbox swaps in at its next
   ///   call. Returns the new build's name.
   /// </summary>
   public string DeployTheToolsAgain() => _sandbox.Tools.Deploy(_build);

   /// <summary>
   ///   The sandbox's tools build and collection results once Rider has finished trying to free all previous builds.
   ///   Swapping a build triggers a full garbage collection in the backend.
   /// </summary>
   public JsonElement ToolsAfterCollection()
   {
      var timeout = TimeSpan.FromSeconds(40);
      var deadline = DateTime.UtcNow + timeout;
      while(true)
      {
         var status = McpServer.ToolsOf(PathOf(SolutionFile));
         if(status.GetProperty("beingFreed").GetArrayLength() == 0) return status;
         if(DateTime.UtcNow > deadline) throw new TimeoutException($"Builds were still being freed after {timeout}: {status}");
         Thread.Sleep(500);
      }
   }

   /// <summary>
   ///   The records of the tool calls that <paramref name="calls"/> makes, as the sandbox's tools appended them: those of
   ///   calls that began after it began. Specifications run one at a time, so no other call's are among them.
   /// </summary>
   public IReadOnlyList<ToolCallRecord> RecordsOfTheCallsMadeBy(Action calls)
   {
      var before = DateTimeOffset.UtcNow;
      calls();
      return [.. _sandbox.ToolCallRecords.Records().Where(it => it.Time >= before)];
   }

   /// <summary>The full path of a file of the fixture solution's copy, given its path within the solution.</summary>
   public string PathOf(string pathInTheSolution) => Path.GetFullPath(Path.Combine(_solutionFolder, pathInTheSolution));

   /// <summary>
   ///   The text of a file of the fixture solution's copy, given its path within the solution, once it holds
   ///   <paramref name="text"/>, or as it is after 30 seconds: for an edit that Rider writes after the call has answered,
   ///   such as one still being applied at the call's timeout, or one whose save the call didn't wait for.
   /// </summary>
   public string TextOnceItHolds(string pathInTheSolution, string text)
   {
      var waiting = Stopwatch.StartNew();
      string held;
      while(!(held = TextAsRiderLeftIt()).ContainsOrdinal(text) && waiting.Elapsed < TimeSpan.FromSeconds(30))
         Thread.Sleep(200);
      return held;

      // Rider writes it as the edit lands, and holds it against reading meanwhile.
      string TextAsRiderLeftIt()
      {
         try { return File.ReadAllText(PathOf(pathInTheSolution)); }
         catch(IOException sharingViolation) when(sharingViolation.HResult == unchecked((int)0x80070020)) { return ""; }
      }
   }

   /// <summary>
   ///   Waits until a file that uses the other sproj and the framework has no errors: only then are the sprojs loaded and
   ///   restored.
   /// </summary>
   /// <remarks>
   ///   The sandbox reports the solution indexed before Rider's NuGet restore of a fresh copy has finished. The first run
   ///   on 2026-11-14 failed there: <c>System.Object</c> didn't resolve yet.
   /// </remarks>
   void WaitUntilTheSolutionResolves()
   {
      var deadline = DateTime.UtcNow.AddMinutes(2);
      var drawing = PathOf("Shapes.Drawing/Drawing.cs");
      string answer;
      while(!(answer = McpServer.CallTool("get_file_errors", new { filePath = drawing })).ContainsOrdinal("0 diagnostics"))
      {
         if(DateTime.UtcNow > deadline) throw new TimeoutException($"The fixture solution still doesn't resolve after two minutes. get_file_errors answers: {answer}");
         Thread.Sleep(500);
      }
   }

   /// <summary>
   ///   Waits until <c>/health</c> says Rider has the output of the Shapes project's source generator, as an agent waits:
   ///   the specifications of generated members need it.
   /// </summary>
   void WaitUntilTheSourceGeneratorsRan()
   {
      var deadline = DateTime.UtcNow.AddMinutes(2);
      JsonElement ready;
      while((ready = TheFixtureSolutionsHealth().GetProperty("sourceGeneratorsReady")).ValueKind != JsonValueKind.True)
      {
         if(DateTime.UtcNow > deadline) throw new TimeoutException($"/health still says sourceGeneratorsReady: {ready} of the fixture solution after two minutes.");
         Thread.Sleep(500);
      }

      JsonElement TheFixtureSolutionsHealth() =>
         McpServer.Health().GetProperty("solutions").EnumerateArray().Single(it => it.GetProperty("name").GetString() == SolutionName);
   }

   /// <summary>
   ///   Calls each tool that changes nothing, or in a dry run, on the first tools build of the sandbox's new process,
   ///   whatever order the specifications run in. That build is the first in the process to run each of them, and is
   ///   later swapped out, so what ReSharper keeps from the first run of a feature, which would keep the build loaded,
   ///   shows when <c>When_the_tools_are_swapped_twice</c> checks that every swapped-out build was freed. The daemon's
   ///   first run did keep it (2026-11-14), while every later run let its build go.
   /// </summary>
   /// <remarks>What they answer is the other specifications' business: a call that fails doesn't stop the run.</remarks>
   void CallEveryToolThatChangesNothingOnce()
   {
      var circle = PathOf("Shapes/Circle.cs");
      var exporting = PathOf("Shapes.Drawing/Exporting.cs");
      (string Tool, object Arguments)[] calls =
      [
         ("search_symbol", new { query = "Circle" }),
         ("get_symbol_info", new { symbolName = "Circle" }),
         ("go_to_definition", new { symbolName = "Circle" }),
         ("get_symbol_source", new { symbolName = "Circle" }),
         ("find_usages", new { symbolName = "IShape.Area" }),
         ("find_implementations", new { symbolName = "IShape" }),
         ("get_call_hierarchy", new { symbolName = "Circle.Area", direction = "incoming" }),
         ("get_type_hierarchy", new { symbolName = "Circle", direction = "supertypes" }),
         ("flow", new { symbolName = "Exporting.ExportedLength" }),
         ("list_symbols_in_file", new { filePath = circle }),
         ("browse_namespace", new { namespaceName = "Shapes" }),
         ("get_solution_structure", new {}),
         ("get_file_errors", new { filePath = circle }),
         ("get_diagnostics", new { filePath = exporting, minSeverity = "hint" }),
         ("list_quick_fixes", new { filePath = exporting, line = 9, column = 9 }),
         ("apply_suggestions", new { filePath = exporting, all = true, dryRun = true }),
         ("rename_symbol", new { symbolName = "Circle", newName = "Disk", dryRun = true }),
         ("reload_projects", new { filePath = circle }),
         ("inspect_code", new { filePath = exporting, minSeverity = "hint" })
      ];
      foreach(var (tool, arguments) in calls)
      {
         try { McpServer.CallTool(tool, arguments); }
         catch(InvalidOperationException) {}
      }

      // The usage guide comes from the tools build too.
      McpServer.Initialize();
   }
}
