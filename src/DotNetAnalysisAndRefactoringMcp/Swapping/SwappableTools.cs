using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Threading;
using JetBrains.Application;
using JetBrains.Application.Parts;
using JetBrains.Lifetimes;
using JetBrains.Util;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Swapping;

/// <summary>
///   The tools build the host serves calls with: the newest one built against this host, which it looks for at every
///   call and every <see cref="LookEvery"/>, so a new build is served from the next call on, with no Rider restart, and
///   <see cref="Swapped"/> tells the MCP clients about its tools even when no call comes.
/// </summary>
/// <remarks>
///   <para>
///     It looks in two <see cref="ToolsBuildFolder"/>s, and serves the newest build of the first that has one for this
///     host: <see cref="FirstFolder"/>, the folder <see cref="FolderVariable"/> names, or else
///     <see cref="DevelopmentFolder"/>, which the development tools deploy to; then the plugin's own <c>tools</c> folder,
///     which holds the build it was installed with.
///   </para>
///   <para>
///     A build that a newer one replaced is unloaded when its calls are done, and then checked until the garbage
///     collector frees it. One it doesn't free shows in <see cref="Status"/> and in a note on every answer, since
///     something keeps it, and its memory, until Rider restarts: see the rules in <c>dev_docs/swappable-tools.md</c>.
///   </para>
/// </remarks>
[ShellComponent(Instantiation.ContainerAsyncAnyThreadSafe)]
public sealed class SwappableTools
{
   /// <summary>The environment variable that names a folder of tools builds to use instead of <see cref="DevelopmentFolder"/>.</summary>
   public const string FolderVariable = "DOTNET_ANALYSIS_AND_REFACTORING_MCP_TOOLS";

   /// <summary>How long after unloading a build it's checked whether the garbage collector has freed it.</summary>
   static readonly TimeSpan[] FreedChecks = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)];

   /// <summary>How often it looks for a new build between calls: the folders' write times, unless one changed.</summary>
   static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(2);

   readonly ILogger _logger;
   readonly string _host;
   readonly IReadOnlyList<ToolsBuildFolder> _folders;
   readonly IThreadShared<Builds> _builds = ThreadShared.New(new Builds());

   public SwappableTools(Lifetime lifetime, ILogger logger)
   {
      _logger = logger;
      var hostAssembly = typeof(SwappableTools).Assembly.Location;
      _host = ToolsBuildFolder.HostIdentity(hostAssembly);
      _folders = [new ToolsBuildFolder(FirstFolder), new ToolsBuildFolder(PluginsOwnFolder(hostAssembly))];

#pragma warning disable CA2000 //review: OnTermination disposes the timer that checks for tools builds when Rider ends the shell lifetime.
      lifetime.OnTermination(new Timer(_ => LookForANewBuild(), null, LookEvery, LookEvery));
#pragma warning restore CA2000
   }

   /// <summary>
   ///   Raised on a thread of the pool after a new build is swapped in, or the first one loaded: its tools may differ
   ///   from the ones the clients were told of.
   /// </summary>
   public event Action Swapped;

   /// <summary>Where the development tools deploy the builds that Magnus's everyday Riders serve: <c>tools</c> in <see cref="RoyderFolder"/>.</summary>
   public static string DevelopmentFolder => Path.Combine(RoyderFolder.Path, "tools");

   /// <summary>
   ///   The folder of builds this host looks in first: the one <see cref="FolderVariable"/> names, such as the sandbox's
   ///   or the private Rider's, or else <see cref="DevelopmentFolder"/>. The tools keep the records of their calls beside it.
   /// </summary>
   public static string FirstFolder =>
      Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } named ? named : DevelopmentFolder;

   /// <summary>The host is <c>&lt;plugin&gt;\dotnet\&lt;host&gt;.dll</c>, and the plugin's builds are in <c>&lt;plugin&gt;\tools</c>.</summary>
   static string PluginsOwnFolder(string hostAssembly) => Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(hostAssembly)), "tools");

   /// <summary>
   ///   A call counted in on the newest build, which is loaded first if it's new. Dispose it when the call is done.
   /// </summary>
   public ToolsLease Lease()
   {
      while(true)
      {
         var build = CurrentBuild();
         if(build.TryEnter()) return new ToolsLease(build);
      }
   }

   /// <summary>The build served, the builds swapped out and not freed yet, and a build that failed to load.</summary>
   public JObject Status()
   {
      return _builds.Locked(it => new JObject
                                  {
                                     ["host"] = _host,
                                     ["build"] = it.Current?.Name,
                                     ["folder"] = Path.GetDirectoryName(it.Current?.Folder),
                                     ["beingFreed"] = new JArray(it.BeingFreed),
                                     ["notFreed"] = new JArray(it.NotFreed),
                                     ["failedToLoad"] = it.FailedBuild is null ? null : new JObject { ["build"] = Path.GetFileName(it.FailedBuild), ["error"] = it.Failure }
                                  });
   }

   /// <summary>What a caller should know about the builds: one that failed to load, and ones that weren't freed.</summary>
   public IReadOnlyList<string> Notes()
   {
      return _builds.Locked(it =>
      {
         var notes = new List<string>();
         if(it.FailedBuild is not null)
            notes.Add($"note: the newest tools build, {Path.GetFileName(it.FailedBuild)}, failed to load ({it.Failure}); answered by {it.Current?.Name}");
         if(it.NotFreed.Count > 0)
            notes.Add($"note: tools builds swapped out but never freed, whose memory Rider keeps until it restarts: {string.Join(", ", it.NotFreed)}");
         return (IReadOnlyList<string>)notes;
      });
   }

   /// <summary>Swaps in a new build if there is one. A failure to load is in <see cref="Status"/> and the notes already.</summary>
   void LookForANewBuild()
   {
      try
      {
         CurrentBuild();
      }
#pragma warning disable CA1031 //review: the timer callback logs why there is no build to serve. A failure escaping the callback ends Rider's backend.
      catch(Exception exception)
      {
         _logger.Verbose($"DotNetAnalysisAndRefactoringMcp: no tools build to serve: {exception.Message}");
      }
#pragma warning restore CA1031
   }

   LoadedToolsBuild CurrentBuild() =>
      _builds.Locked(it =>
      {
         var newest = _folders.Select(folder => folder.NewestBuildFor(_host)).FirstOrDefault(build => build is not null);
         if(newest is null && it.Current is null)
            throw new InvalidOperationException($"There is no tools build for this build of the host in {string.Join(" or ", _folders.Select(folder => folder.Path))}.");

         if(newest is null || newest == it.Current?.Folder || newest == it.FailedBuild)
            return it.Current ?? throw new InvalidOperationException($"The tools build {it.FailedBuild} failed to load: {it.Failure}");

         try
         {
            SwapTo(it, LoadedToolsBuild.Load(newest));
         }
         //review: a failed load goes to the log, health and call notes. The previous build keeps serving if there is one.
         catch(Exception exception)
         {
            it.FailedBuild = newest;
            it.Failure = $"{exception.GetType().Name}: {exception.Message}";
            _logger.Warn($"DotNetAnalysisAndRefactoringMcp: the tools build {newest} failed to load: {exception}");
            if(it.Current is null) throw new InvalidOperationException($"The tools build {newest} failed to load: {it.Failure}");
         }

         return it.Current;
      });

   void SwapTo(Builds builds, LoadedToolsBuild build)
   {
      var previous = builds.Current;
      builds.Current = build;
      builds.FailedBuild = null;
      builds.Failure = null;
      _logger.Info($"DotNetAnalysisAndRefactoringMcp: serving the tools build {build.Folder}");
      Task.Run(RaiseSwapped);
      if(previous is null) return;

      var name = previous.Name;
      builds.BeingFreed.Add(name);
      previous.Retire(context => WaitUntilFreed(name, context));
   }

   void RaiseSwapped()
   {
      try
      {
         Swapped?.Invoke();
      }
#pragma warning disable CA1031 //review: no caller awaits the notification task. Its log reports the failure to tell clients of a swap.
      catch(Exception exception)
      {
         _logger.Warn($"DotNetAnalysisAndRefactoringMcp: telling of a swapped tools build failed: {exception}");
      }
#pragma warning restore CA1031
   }

   /// <summary>
   ///   Collects garbage a few times, at growing intervals, until the unloaded build's load context is gone. A full
   ///   collection pauses Rider's backend briefly, and happens only after a swap.
   /// </summary>
   void WaitUntilFreed(string build, WeakReference context) =>
      Task.Run(async () =>
      {
         foreach(var wait in FreedChecks)
         {
            await Task.Delay(wait).ConfigureAwait(false);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if(context.IsAlive) continue;

            _builds.Locked(it => it.BeingFreed.Remove(build));
            _logger.Info($"DotNetAnalysisAndRefactoringMcp: the tools build {build} was freed");
            return;
         }

         _builds.Locked(it =>
         {
            it.BeingFreed.Remove(build);
            it.NotFreed.Add(build);
         });

         _logger.Warn($"DotNetAnalysisAndRefactoringMcp: the tools build {build} was not freed after it was swapped out: something keeps one of its objects or types");
      });

   /// <summary>The build served, the builds swapped out and not freed yet, and the newest build if it failed to load.</summary>
   sealed class Builds
   {
      public LoadedToolsBuild Current;
      public string FailedBuild;
      public string Failure;
      public readonly List<string> BeingFreed = [];
      public readonly List<string> NotFreed = [];
   }
}
