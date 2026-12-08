using System;
using System.IO;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   The folder that holds what Royder keeps on this machine for this user, <c>%LOCALAPPDATA%\Royder</c>: the tools
///   builds the everyday Riders serve, the records of their calls, and the standalone primary's installation, with the
///   settings the desktop Riders take their port from.
/// </summary>
/// <remarks>
///   What Royder builds again when it is gone, such as the private Rider's profile and the sandbox Riders' folders, goes
///   in the temporary folder of the process that writes it instead, so that cleaning that out is safe. Until 2026-12-08
///   all of it was under <c>%LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp</c>, and Windows Defender scanned every write
///   to the caches there.
/// </remarks>
public static class RoyderFolder
{
   /// <summary>The folder itself.</summary>
   public static string Path { get; } = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Royder");

   /// <summary>
   ///   The settings file of the standalone primary installed on this machine, whose <c>desktopPort</c> is the port the
   ///   desktop Riders serve on while the primary serves the usual one.
   /// </summary>
   public static string InstalledPrimarysSettings => System.IO.Path.Combine(Path, "primary", "settings.json");
}
