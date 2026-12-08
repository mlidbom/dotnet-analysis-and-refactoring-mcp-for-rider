namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment;

/// <summary>
///   Where Royder's files are on this machine: what it keeps, in <see cref="Path"/>, as the host's <c>RoyderFolder</c>
///   names it, and what it builds again when it is gone, in <see cref="InTheTemporaryFolder"/>, so that cleaning that out
///   is safe.
/// </summary>
public static class RoyderFolder
{
   /// <summary>
   ///   <c>%LOCALAPPDATA%\Royder</c>: the tools builds the everyday Riders serve, the records of their calls, the
   ///   standalone primary's installation, and the sandbox's history.
   /// </summary>
   public static string Path { get; } = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Royder");

   /// <summary>
   ///   <c>Royder</c> in this process's temporary folder: an agent's is <c>C:\Dev\AgentTMP</c>, which Windows Defender
   ///   doesn't scan. The sandbox Riders' folders, gigabytes of caches written all the time.
   /// </summary>
   public static string InTheTemporaryFolder { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Royder");

   /// <summary>
   ///   Where all of Royder's files were until 2026-12-08, caches included: <c>%LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp</c>.
   ///   The update of the standalone primary moves them (<c>tools\Move-RoyderOutOfItsOldFolder.ps1</c>), and leaves a
   ///   junction to <see cref="Path"/> in its place.
   /// </summary>
   static string Before20261208 { get; } = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DotNetAnalysisAndRefactoringMcp");

   /// <summary>
   ///   Whether the standalone primary installed on this machine still has its settings in <see cref="Before20261208"/>,
   ///   where hosts from before 2026-12-08 read the desktop Riders' port, and later ones don't.
   /// </summary>
   public static bool ThePrimaryIsStillInTheFolderBefore20261208 =>
      File.Exists(System.IO.Path.Combine(Before20261208, "primary", "settings.json"))
      && !new DirectoryInfo(Before20261208).Attributes.HasFlag(FileAttributes.ReparsePoint);
}
