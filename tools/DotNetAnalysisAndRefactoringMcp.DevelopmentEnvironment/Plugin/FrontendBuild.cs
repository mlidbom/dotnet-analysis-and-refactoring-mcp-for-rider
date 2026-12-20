using System.Security.Cryptography;
using System.Text;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Plugin;

/// <summary>
///   Worktrees with identical frontend inputs share the jar Gradle composed. A shared jar can carry another
///   checkout's change notes, which <see cref="FrontendJar.IdentityOf"/> ignores when deciding whether Rider
///   needs a restart, and which only a release build, from <c>rider-plugin</c>'s Gradle, renders for publishing.
/// </summary>
sealed class FrontendBuild(string repository, RiderInstallation rider)
{
   readonly string _repository = repository;
   readonly string _plugin = Path.Combine(repository, "rider-plugin");
   readonly RiderInstallation _rider = rider;

   public string Jar()
   {
      var temporary = Environment.GetEnvironmentVariable("CLOYT_AIGENTS_TEMP") ?? Path.GetTempPath();
      var inputs = Inputs();
      var folder = Path.Combine(temporary, "Royder", "frontend", inputs);
      var jar = Path.Combine(folder, "DotNetAnalysisAndRefactoringMcp.jar");
      if(File.Exists(jar)) return jar;

      Build();
      if(inputs != Inputs())
         throw new InvalidOperationException("The frontend inputs changed during the build. Build again.");

      Remember(Directory.GetFiles(Path.Combine(_plugin, "build", "developmentJar"), "*.jar").Single(), folder, jar);
      return jar;
   }

   /// <summary>Publish only a complete jar. Concurrent builds of the same inputs can use the first one.</summary>
   static void Remember(string built, string folder, string jar)
   {
      Directory.CreateDirectory(folder);
      var staged = Path.Combine(folder, Path.GetRandomFileName());
      try
      {
         File.Copy(built, staged);
         File.Move(staged, jar);
      }
      catch(IOException collision) when(collision.HResult == unchecked((int)0x800700B7) && File.Exists(jar))
      {
         // Another checkout finished the same build first.
      }
      finally { File.Delete(staged); }
   }

   /// <remarks>A Gradle daemon would keep the caller's output stream open after the build ends.</remarks>
   void Build() =>
      ExternalCommand.Run(Path.Combine(_plugin, "gradlew.bat"),
                          ["developmentJar", "--quiet", "--no-daemon", $"-PlocalIdePath={_rider.Home}"],
                          _plugin,
                          new Dictionary<string, string> { ["JAVA_HOME"] = _rider.BundledJavaRuntime });

   string Inputs()
   {
      using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
      hash.AppendData(Encoding.UTF8.GetBytes(_rider.Build + "\0"));
      var gradleHome = Environment.GetEnvironmentVariable("GRADLE_USER_HOME")
                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gradle");
      var properties = Path.Combine(gradleHome, "gradle.properties");
      if(File.Exists(properties)) hash.AppendData(SHA256.HashData(File.ReadAllBytes(properties)));
      foreach(var key in Environment.GetEnvironmentVariables().Keys.Cast<string>()
                                    .Where(it => it.StartsWith("ORG_GRADLE_PROJECT_", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
         hash.AppendData(Encoding.UTF8.GetBytes(key + "=" + Environment.GetEnvironmentVariable(key) + "\0"));
      foreach(var file in Sources().Order(StringComparer.Ordinal))
      {
         hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(_repository, file) + "\0"));
         hash.AppendData(SHA256.HashData(File.ReadAllBytes(file)));
      }
      return Convert.ToHexStringLower(hash.GetHashAndReset());
   }

   /// <summary>
   ///   What the jar is built from. Not <c>CHANGELOG.md</c>, whose change notes only a release needs: a new entry under
   ///   Unreleased alone cost a 249 s plugin build on 2026-12-20, and every branch adds one.
   /// </summary>
   IEnumerable<string> Sources() =>
   [
      .. Directory.EnumerateFiles(_plugin),
      .. Directory.EnumerateFiles(Path.Combine(_plugin, "gradle"), "*", SearchOption.AllDirectories),
      .. Directory.EnumerateFiles(Path.Combine(_plugin, "src"), "*", SearchOption.AllDirectories)
   ];
}
