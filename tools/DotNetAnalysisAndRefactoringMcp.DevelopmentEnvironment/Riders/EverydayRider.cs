using System.Diagnostics;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Plugin;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>
///   The Riders Magnus works in, whose MCP server every Claude session on the machine uses. A build reaches them only
///   after passing in the <see cref="SandboxRider"/>. Its tools take effect at every one of them from its next call on;
///   a change to the host takes effect when Magnus restarts them.
/// </summary>
public sealed class EverydayRider
{
   readonly RiderInstallation _rider;

   public EverydayRider(RiderInstallation rider) => _rider = rider;

   /// <summary>
   ///   The plugin as installed in the everyday Rider's own plugins folder, under its settings folder. The builds it
   ///   replaced are kept in <see cref="RoyderFolder"/>, for a rollback.
   /// </summary>
   public InstalledPlugin Plugin =>
      new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JetBrains", _rider.SettingsFolderName, "plugins"),
          Path.Combine(RoyderFolder.Path, "everyday-rider", "replaced-builds"));

   /// <summary>
   ///   Installs <paramref name="build"/>'s plugin, unless the standalone primary is still installed in Royder's folder
   ///   from before 2026-12-08: its host would read the desktop Riders' port from the primary's settings in
   ///   <see cref="RoyderFolder"/>, find none, and take the primary's port, after Magnus's restart.
   /// </summary>
   /// <remarks>
   ///   todo: (Magnus, 2026-12-08) remove the check once the standalone primary on this machine has moved: the next
   ///   update of it moves it (<c>tools\Move-RoyderOutOfItsOldFolder.ps1</c>).
   /// </remarks>
   public void InstallThePluginOf(PluginBuild build)
   {
      if(RoyderFolder.ThePrimaryIsStillInTheFolderBefore20261208)
         throw new InvalidOperationException("The standalone primary is still installed in %LOCALAPPDATA%\\DotNetAnalysisAndRefactoringMcp, and this plugin's host " +
                                             "reads its settings in %LOCALAPPDATA%\\Royder: install the primary first (tools/New-RoyderPrimaryPackage.ps1 -Install), " +
                                             "which moves it, then deploy.");
      Plugin.Install(build);
   }

   /// <summary>
   ///   How many everyday Riders still run the host the installed one replaced: they were started before it was
   ///   installed. They serve the tools built for the installed host only after their restart.
   /// </summary>
   /// <param name="sandbox">The sandbox's process, which runs the same executable and isn't counted.</param>
   public int RunningTheHostBeforeTheInstalledOne(int? sandbox) =>
      Plugin.HostInstalledAt is not {} installedAt
         ? 0
         : Process.GetProcessesByName(Path.GetFileNameWithoutExtension(_rider.Launcher))
                  .Count(it => it.Id != sandbox && it.StartTime.ToUniversalTime() < installedAt);

   /// <summary>
   ///   The tools builds the everyday Riders' hosts serve, the newest built against each: the host's
   ///   <c>SwappableTools.DevelopmentFolder</c>.
   /// </summary>
   public ToolsBuilds Tools => new(Path.Combine(RoyderFolder.Path, "tools"));

   /// <summary>
   ///   The records of the calls the everyday Riders' tools answered, beside their <see cref="Tools"/>, and the standalone
   ///   primary's private Rider's, which serves the same tools builds.
   /// </summary>
   public ToolCallRecordFile ToolCallRecords => new(Path.Combine(RoyderFolder.Path, "calls"));
}
