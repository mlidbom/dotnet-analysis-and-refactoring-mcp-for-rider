namespace Royder.Primary.Hosting;

/// <summary>One private Rider profile, its packaged launcher and pinned tools, and the two loopback services it owns.</summary>
internal sealed record SharedRiderSettings
{
   /// <summary>
   ///   Where the private Rider keeps its profile: its caches, indexes and downloaded packages, about 2 GB, which it builds
   ///   anew, with a cold start, when they are gone. Unless the settings name one, <see cref="InTheTemporaryFolder"/>.
   /// </summary>
   public string ProfileDirectory { get; init; } = InTheTemporaryFolder;

   public required string RiderHome { get; init; }
   public required string AssetsDirectory { get; init; }
   public required string ToolsBuild { get; init; }
   public required int RemoteDevPort { get; init; }
   public required int BackendMcpPort { get; init; }

   /// <summary>
   ///   The private Rider's JVM heap limit, in MiB: 2048, as Rider's own <c>rider64.exe.vmoptions</c> gives its frontend.
   ///   It was 768, measured with one solution open, until 2026-11-29: with seven open, the JVM ran out of heap at 23:25 on
   ///   2026-11-28, and every backend's call that needed it, such as a rename saving its files, waited on it for good.
   /// </summary>
   public int HeapMiB { get; init; } = 2048;

   /// <summary>
   ///   A folder of tools builds the private Rider serves the newest of, as the desktop Riders do, such as the one the
   ///   development tools deploy to. The pinned build, <see cref="ToolsBuild"/>, is served while it holds none for the
   ///   packaged host. Without it, the private Rider serves the pinned build only.
   /// </summary>
   public string? ToolsFolder { get; init; }

   /// <summary>
   ///   The private Rider's profile in this process's temporary folder, <c>Royder\private-rider\&lt;package&gt;</c>: a
   ///   profile for each package the primary runs from, named after the package's folder, so that a rollback to the
   ///   previous package finds its profile as it left it.
   /// </summary>
   /// <remarks>
   ///   The temporary folder, so that cleaning it out is safe, and Windows Defender may leave it unscanned. This process's
   ///   own, which the sign-in task gives the everyday primary: the user's. Not one the installing script chose: an agent's
   ///   is <c>C:\Dev\AgentTMP</c>. Until 2026-12-08 the profiles were in the installation's folder, and Defender scanned
   ///   every write to their caches.
   /// </remarks>
   static string InTheTemporaryFolder =>
      Path.Combine(Path.GetTempPath(), "Royder", "private-rider", Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)));
}
