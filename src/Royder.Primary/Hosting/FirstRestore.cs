using System.Diagnostics;
using DotNetAnalysisAndRefactoringMcp.Serving.Routing;
using Compze.Threading.Tasks;

namespace Royder.Primary.Hosting;

/// <summary>
///   The NuGet restore of a solution the private Rider is to open, which the primary runs when no build of the checkout
///   has restored some of the solution's projects yet. Without it, Rider would resolve none of the packages they use.
/// </summary>
/// <remarks>
///   <para>
///     The private Rider restores nothing itself: <c>HostProfile.ps1</c> turns its automatic restore off. Its restores
///     rewrote a checkout's <c>project.assets.json</c>, <c>*.nuget.g.props</c> and <c>*.nuget.g.targets</c> as it opened
///     the solution, and again whenever a build's restore changed them, while that build read them. On 2026-12-08 a
///     gate's build failed so with "xUnit.net v3 test projects must build an app host": it had read a
///     <c>nuget.g.targets</c> that imported xunit's targets, and a <c>nuget.g.props</c> without the props that set
///     <c>UseAppHost</c>, as the private Rider wrote them.
///   </para>
///   <para>
///     So the checkout's own builds write those files, and the primary only the first time, before Rider opens the
///     solution. The private Rider takes in each restore as it watches those files.
///   </para>
/// </remarks>
sealed class FirstRestore(string solutionPath)
{
   /// <summary>The projects of the solution with no <c>obj\project.assets.json</c>: those no restore has written to.</summary>
   /// <remarks>A project that keeps its restore's files elsewhere, as with <c>UseArtifactsOutput</c>, is always among them.</remarks>
   public IReadOnlyList<string> ProjectsNeverRestored =>
      [.. SolutionFile.Read(solutionPath).ProjectFiles.Where(it => File.Exists(it) && !File.Exists(Path.Combine(Path.GetDirectoryName(it)!, "obj", "project.assets.json")))];

   /// <summary>
   ///   Restores the solution's packages when <see cref="ProjectsNeverRestored"/> has any, telling
   ///   <paramref name="waitsFor"/> so. Throws, with dotnet's last lines, when the restore fails.
   /// </summary>
   public async Task RunIfNeeded(Action<string> waitsFor, CancellationToken cancel)
   {
      var neverRestored = ProjectsNeverRestored;
      if(neverRestored.Count == 0) return;
      waitsFor($"a NuGet restore of the solution, as no build has restored {neverRestored.Count} of its projects");
      await Run(cancel).caf();
   }

   async Task Run(CancellationToken cancel)
   {
      var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Path.GetDirectoryName(solutionPath)!, UseShellExecute = false, CreateNoWindow = true,
                                                  RedirectStandardOutput = true, RedirectStandardError = true };
      foreach(var arg in new[] { "restore", solutionPath, "-maxCpuCount:8", "-nodeReuse:false", "-nologo", "-verbosity:quiet" }) start.ArgumentList.Add(arg);
      using var dotnet = Process.Start(start) ?? throw new IOException("Could not start dotnet.");
      var output = dotnet.StandardOutput.ReadToEndAsync(CancellationToken.None);
      var errors = dotnet.StandardError.ReadToEndAsync(CancellationToken.None);
      try { await dotnet.WaitForExitAsync(cancel).caf(); }
      catch(OperationCanceledException)
      {
         dotnet.Kill(entireProcessTree: true);
         throw;
      }
      if(dotnet.ExitCode != 0)
         throw new InvalidOperationException($"Restoring the NuGet packages of '{solutionPath}', which no build had restored, failed: {LastLines(await output.caf() + await errors.caf())}");
   }

   static string LastLines(string text) => string.Join('\n', text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(10));
}
