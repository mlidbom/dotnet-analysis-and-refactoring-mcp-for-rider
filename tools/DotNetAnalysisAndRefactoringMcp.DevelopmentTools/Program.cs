using System.Text.Json.Nodes;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.FixtureSolution;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Plugin;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentTools;

/// <summary>
///   The command line of the plugin's development tools: the <see cref="SandboxRider"/> that builds are tested in, and
///   deploying a build to the <see cref="EverydayRider"/>s.
/// </summary>
static class Program
{
   const string Usage = """
                        Usage: dotnet run --project tools/DotNetAnalysisAndRefactoringMcp.DevelopmentTools -- <command>

                          sandbox start [<solution>] [--for <time>]
                                                      Starts the sandbox Rider, opens the solution, waits until its MCP server
                                                      answers on port 23841 with the solution indexed. Begins an experiment
                                                      from this checkout, unless one runs: a process that holds the sandbox
                                                      turn for it until `sandbox stop`, or for <time> (1h unless given, such
                                                      as 30m or 2h), at the end of which it stops the sandbox Riders
                          sandbox stop                Closes the sandbox Rider; and ends this checkout's experiment, if one
                                                      runs, closing the peer too
                          sandbox keep-the-turn <until>
                                                      What `sandbox start` runs in a process of its own, from a copy of the
                                                      tools under %TEMP%, to hold the sandbox turn for an experiment: not for
                                                      use by hand
                          sandbox run [--without-caches] <solution> <program> [arguments...]
                                                      Installs the working tree's build, opens the solution, runs the
                                                      program and closes Rider, holding the sandbox turn throughout;
                                                      --without-caches deletes ReSharper's caches before the start, as a
                                                      new profile, such as each update of the standalone primary's, has none
                          sandbox status              Whether it runs, its windows on the desktop nobody sees, what its MCP
                                                      server answers, and who holds the sandbox turn
                          sandbox install             Builds the working tree and puts it in the sandbox: only the tools,
                                                      served from the next call, unless the plugin changed (its host or its
                                                      frontend jar); then the plugin, restarting the sandbox if it runs
                          sandbox call <tool> [<json>]
                                                      Calls a tool on the sandbox's MCP server, with its arguments as a JSON
                                                      object, and prints the answer as an agent reads it, and its size
                          peer start [<solution>]     Starts the second sandbox Rider, the first one's peer, opens the
                                                      solution, waits until the first's MCP server lists it indexed
                          peer stop                   Closes the peer
                          peer status                 Whether the peer runs, its windows on the desktop nobody sees
                          everyday deploy             Builds the working tree and deploys it to the everyday Riders: the
                                                      tools, which every one of them serves from its next call, and the
                                                      plugin if it changed, which takes effect when they restart
                          everyday rollback           Removes the newest tools build, so the everyday Riders go back to the
                                                      one before it at their next call
                          everyday rollback-plugin    Puts back the plugin build that the last deploy installing the plugin
                                                      replaced; it takes effect when the everyday Riders restart
                          calls [--since <time>] [--tool <tool>] [--sandbox]
                                                      How long the tool calls Royder recorded took, per tool: how many, how
                                                      many answered with an error, the median and 90th percentile of their
                                                      total time, and the median of each step's. The everyday Riders' calls,
                                                      or the sandbox's; <time> such as 10:00, 2026-12-03T10:00, or a while
                                                      ago: 30m, 2h, 1d
                          fixture take-compze <clone> [<commit>]
                                                      Replaces the fixture solution's frozen copy of Compze with Compze's
                                                      source at the commit, main if none is given, from a clone of it, and
                                                      lists its sprojs in the fixture's solution file

                        The commands that start, stop or install a sandbox wait for the sandbox turn, which a run of the
                        specifications, this repository's or the symbol linker's, holds while it runs, and another
                        checkout's experiment until it ends. Within this checkout's experiment they don't wait; a run of
                        this checkout's specifications ends it.
                        """;

   static int Main(string[] arguments)
   {
      var rider = RiderInstallation.OfThisUser();
      var sandbox = new SandboxRider(rider);
      var peer = SandboxRider.ThePeer(rider);
      var everyday = new EverydayRider(rider);

      switch(arguments)
      {
         case ["sandbox", "start", .. var options]:
            if(SandboxStartCommand.Run(sandbox, rider, options)) break;
            Console.Error.WriteLine(Usage);
            return 1;
         case ["sandbox", "stop"]:
            StopTheSandbox(sandbox);
            break;
         case ["sandbox", "keep-the-turn", var until]:
            SandboxTurnKeeper.Keep(until);
            break;
         case ["sandbox", "run", "--without-caches", var solution, var program, .. var commandArguments]:
            RunInTheSandbox(sandbox, rider, solution, program, commandArguments, withoutCaches: true);
            break;
         case ["sandbox", "run", var solution, var program, .. var commandArguments]:
            RunInTheSandbox(sandbox, rider, solution, program, commandArguments, withoutCaches: false);
            break;
         case ["sandbox", "status"]:
            foreach(var line in sandbox.Status()) Console.WriteLine(line);
            Console.WriteLine(SandboxTurn.WhoHoldsIt() is {} holder ? $"The sandbox turn is held by {holder}." : "Nobody holds the sandbox turn.");
            break;
         case ["sandbox", "install"]:
            InTheSandboxTurn("sandbox install",
                             () => Console.WriteLine(sandbox.Install(PluginBuild.FromTheWorkingTree(rider))
                                                        ? "Installed the plugin in the sandbox: its host or its frontend jar changed."
                                                        : "Deployed the tools to the sandbox: it serves them from its next call."));
            break;
         case ["sandbox", "call", var tool]:
            CallTheSandbox(tool, "{}");
            break;
         case ["sandbox", "call", var tool, var toolArguments]:
            CallTheSandbox(tool, toolArguments);
            break;
         case ["peer", "start"]:
            InTheSandboxTurn("peer start", () => peer.Start());
            break;
         case ["peer", "start", var peersSolution]:
            InTheSandboxTurn("peer start", () => peer.Start(Path.GetFullPath(peersSolution)));
            break;
         case ["peer", "stop"]:
            InTheSandboxTurn("peer stop", peer.Stop);
            break;
         case ["peer", "status"]:
            foreach(var line in peer.Status()) Console.WriteLine(line);
            break;
         case ["everyday", "deploy"]:
            Deploy(everyday, sandbox, PluginBuild.FromTheWorkingTree(rider));
            break;
         case ["everyday", "rollback"]:
            Console.WriteLine($"Removed the tools build {everyday.Tools.RemoveTheNewest()}: the everyday Riders serve the one before it from their next call.");
            break;
         case ["everyday", "rollback-plugin"]:
            everyday.Plugin.PutBackTheBuildItReplaced();
            Console.WriteLine("Put back the replaced plugin build in the everyday Riders. It takes effect when they restart.");
            break;
         case ["calls", .. var options]:
            if(CallsCommand.Run(everyday, sandbox, options)) break;
            Console.Error.WriteLine(Usage);
            return 1;
         case ["fixture", "take-compze", var clone]:
            TakeCompze(clone, "main");
            break;
         case ["fixture", "take-compze", var clone, var commit]:
            TakeCompze(clone, commit);
            break;
         default:
            Console.Error.WriteLine(Usage);
            return 1;
      }

      return 0;
   }

   /// <summary>
   ///   Runs <paramref name="command"/>'s change to a sandbox in the <see cref="SandboxTurn"/>: within this checkout's
   ///   <see cref="SandboxExperiment"/> if one holds it, and otherwise holding it while the change runs. It waits for a run
   ///   of the specifications, or another checkout's experiment, to end, instead of starting, stopping or reinstalling the
   ///   sandbox under it.
   /// </summary>
   static void InTheSandboxTurn(string command, Action change)
   {
      if(SandboxExperiment.OfThisCheckout() is not null)
      {
         change();
         return;
      }

      using var turn = SandboxTurn.Take($"the development tools' {command} in {RepositoryRoot.Folder}");
      change();
   }

   /// <summary>Ends this checkout's <see cref="SandboxExperiment"/>, if one runs, and otherwise stops the sandbox.</summary>
   static void StopTheSandbox(SandboxRider sandbox)
   {
      if(SandboxExperiment.OfThisCheckout() is not {} experiment)
      {
         InTheSandboxTurn("sandbox stop", sandbox.Stop);
         return;
      }

      experiment.End();
      Console.WriteLine("Ended the experiment from this checkout: stopped the sandbox Riders, and let go of the sandbox turn.");
   }

   /// <summary>
   ///   Installs the working tree's build in the sandbox, opens <paramref name="solution"/> there, runs
   ///   <paramref name="program"/> and stops the sandbox, holding the sandbox turn throughout. With
   ///   <paramref name="withoutCaches"/>, ReSharper's caches are deleted before the start, as a new profile has none.
   /// </summary>
   static void RunInTheSandbox(SandboxRider sandbox, RiderInstallation rider, string solution, string program, string[] commandArguments, bool withoutCaches) =>
      InTheSandboxTurn("sandbox run", () =>
      {
         try
         {
            sandbox.Stop();
            sandbox.Install(PluginBuild.FromTheWorkingTree(rider));
            if(withoutCaches) sandbox.DeleteReSharpersCaches();
            sandbox.Start(Path.GetFullPath(solution));
            ExternalCommand.Run(program, commandArguments, Environment.CurrentDirectory);
         }
         finally { sandbox.Stop(); }
      });

   /// <summary>
   ///   Calls <paramref name="tool"/> on the sandbox's MCP server, as an agent's client does, and prints its answer, and
   ///   on the error stream the answer's size: to see and measure what an agent reads, without a script of one's own.
   /// </summary>
   static void CallTheSandbox(string tool, string toolArguments)
   {
      Console.OutputEncoding = System.Text.Encoding.UTF8;
      var answer = new SandboxMcpServer(SandboxRider.McpPort).CallTool(tool, JsonNode.Parse(toolArguments)!);
      Console.WriteLine(answer);
      Console.Error.WriteLine($"--- {answer.Split('\n').Length} lines, {answer.Length} characters");
   }

   static void TakeCompze(string clone, string commit)
   {
      var taken = CompzeInTheFixtureSolution.TakeFrom(Path.GetFullPath(clone), commit);
      Console.WriteLine($"Took Compze's {taken.Commit} into {CompzeInTheFixtureSolution.Folder}, and listed its sprojs in the fixture's solution file. " +
                        "Run the specifications: those that time calls on Compze's code name its types and namespaces.");
      if(taken.FilesThisRepositoryIgnores.Count > 0)
         Console.WriteLine($"WARNING: this repository's .gitignore leaves out {taken.FilesThisRepositoryIgnores.Count} of its files, which a commit would lack. " +
                           $"Add exceptions for them to .gitignore:\n  {string.Join("\n  ", taken.FilesThisRepositoryIgnores)}");
   }

   /// <remarks>
   ///   The tools are deployed even when the plugin changed: running Riders keep serving the newest build for the host
   ///   they run, and after the restart they serve this one.
   /// </remarks>
   static void Deploy(EverydayRider everyday, SandboxRider sandbox, PluginBuild build)
   {
      var pluginChanged = !everyday.Plugin.HasThePluginOf(build);
      if(pluginChanged) everyday.InstallThePluginOf(build);
      var name = everyday.Tools.Deploy(build);
      var waiting = everyday.RunningTheHostBeforeTheInstalledOne(sandbox.ProcessId);
      Console.WriteLine(pluginChanged
                           ? $"The plugin changed, its host or its frontend jar: installed it, and deployed the tools build {name}. Both take effect when the everyday Riders restart."
                           : waiting > 0
                              ? $"Deployed the tools build {name}, for the host installed at {everyday.Plugin.HostInstalledAt!.Value.ToLocalTime():HH:mm}: " +
                                (waiting == 1
                                    ? "an everyday Rider started before then still runs the host before it, and serves this build after its restart."
                                    : $"{waiting} everyday Riders started before then still run the host before it, and serve this build after their restart.")
                              : $"Deployed the tools build {name}: every everyday Rider serves it from its next call, with no restart.");
   }
}
