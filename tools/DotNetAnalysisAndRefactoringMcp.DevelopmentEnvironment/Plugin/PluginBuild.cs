using System.Security.Cryptography;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Plugin;

/// <summary>
///   The plugin as built from this repository's working tree. The host, which Rider loads when it starts: its assembly
///   and the frontend jar whose descriptor makes Rider load it. And the tools, which the host loads from a
///   <see cref="ToolsBuilds"/> folder and swaps for a newer build between calls.
/// </summary>
public sealed class PluginBuild
{
   const string Host = "DotNetAnalysisAndRefactoringMcp";
   const string Tools = "DotNetAnalysisAndRefactoringMcp.Tools";

   readonly string _frontendJar;

   PluginBuild(string frontendJar) => _frontendJar = frontendJar;

   /// <summary>Builds the host and the tools in Release and the frontend jar, and returns the result.</summary>
   public static PluginBuild FromTheWorkingTree(RiderInstallation rider)
   {
      BuildTheBackend();
      return new PluginBuild(new FrontendBuild(RepositoryRoot.Folder, rider).Jar());
   }

   /// <summary>
   ///   The host's files, each with the subfolder of the plugin folder it goes in. No symbols file: the host is built
   ///   without one, so that a comment doesn't change its identity.
   /// </summary>
   public IEnumerable<(string Subfolder, string File)> HostFiles =>
   [
      ("dotnet", HostAssembly),
      ("lib", _frontendJar)
   ];

   /// <summary>The tools assembly and its symbols.</summary>
   public IEnumerable<string> ToolsFiles => [ToolsAssembly, Path.ChangeExtension(ToolsAssembly, ".pdb")];

   /// <summary>What tells this build's host from others, as the host computes it: the SHA-256 of its assembly.</summary>
   public string HostIdentity => IdentityOf(HostAssembly);

   /// <summary>What tells this build's frontend jar from others: <see cref="FrontendJar.IdentityOf"/>.</summary>
   public string FrontendIdentity => FrontendJar.IdentityOf(_frontendJar);

   /// <summary>The SHA-256 of a host assembly, in lowercase hexadecimal: <c>ToolsBuildFolder.HostIdentity</c> in the host.</summary>
   public static string IdentityOf(string hostAssembly) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(hostAssembly)));

   static string HostAssembly => Path.Combine(RepositoryRoot.Folder, "src", Host, "bin", "Release", "net472", Host + ".dll");
   static string ToolsAssembly => Path.Combine(RepositoryRoot.Folder, "src", Tools, "bin", "Release", "net472", Tools + ".dll");

   /// <remarks>
   ///   The tools project references the host's, so building it builds both. With at most 8 MSBuild nodes, as the builds
   ///   hook gives agents' own builds: with 32, MSBuild's default on this machine, a build took longer (2026-11-29).
   /// </remarks>
   static void BuildTheBackend() =>
      ExternalCommand.Run("dotnet", ["build", "-maxCpuCount:8", "-lowPriority", Path.Combine("src", Tools, Tools + ".csproj"), "-c", "Release", "-v", "quiet", "-nologo"], RepositoryRoot.Folder);
}
