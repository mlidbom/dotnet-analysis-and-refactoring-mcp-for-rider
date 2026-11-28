namespace Royder.Primary.Hosting;

/// <summary>One private Rider profile, its packaged launcher and pinned tools, and the two loopback services it owns.</summary>
/// <param name="HeapMiB">
///   The private Rider's JVM heap limit, in MiB: 2048, as Rider's own <c>rider64.exe.vmoptions</c> gives its frontend.
///   It was 768, measured with one solution open, until 2026-11-29: with seven open, the JVM ran out of heap at 23:25 on
///   2026-11-28, and every backend's call that needed it, such as a rename saving its files, waited on it for good.
/// </param>
/// <param name="ToolsFolder">
///   A folder of tools builds the private Rider serves the newest of, as the desktop Riders do, such as the one the
///   development tools deploy to. The pinned build, <paramref name="ToolsBuild"/>, is served while it holds none for the
///   packaged host. Without it, the private Rider serves the pinned build only.
/// </param>
internal sealed record SharedRiderSettings(string ProfileDirectory, string RiderHome, string AssetsDirectory, string ToolsBuild,
                                          int RemoteDevPort, int BackendMcpPort, int HeapMiB = 2048, string? ToolsFolder = null);
