using System.Text.Json.Nodes;

namespace Royder.Primary.Specifications.Settings;

/// <summary>
///   A primary's settings file in a folder of its own under the temporary folder, valid as it starts out, with a main Git
///   checkout it trusts. A specification changes <see cref="Settings"/> before it reads them.
/// </summary>
public abstract class ASettingsFile : IDisposable
{
   readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("royder-primary-settings-");

   protected ASettingsFile()
   {
      Directory.CreateDirectory(InTheFolder(@"repository\.git"));
      Settings = new JsonObject
      {
         ["repositories"] = new JsonArray(InTheFolder("repository")),
         ["catalogFile"] = InTheFolder("catalog.json"),
         ["rider"] = new JsonObject
         {
            ["profileDirectory"] = InTheFolder("profile"), ["riderHome"] = InTheFolder("rider"), ["assetsDirectory"] = InTheFolder("assets"),
            ["toolsBuild"] = TheToolsBuild, ["remoteDevPort"] = 24931, ["backendMcpPort"] = 24941
         }
      };
   }

   /// <summary>The tools build the settings name, whose catalog the primary serves on a cold start.</summary>
   protected const string TheToolsBuild = "primary-0123456789abcdef";

   /// <summary>The settings as the file will hold them, which only name what they must at first.</summary>
   protected JsonObject Settings { get; }

   /// <summary>The absolute path of <paramref name="relativePath"/> in the folder the settings file is in.</summary>
   protected string InTheFolder(string relativePath) => Path.Combine(_folder.FullName, relativePath);

   /// <summary>Writes <see cref="Settings"/> to the file, and reads it as the primary does.</summary>
   private protected PrimarySettings Read()
   {
      var file = InTheFolder("settings.json");
      File.WriteAllText(file, Settings.ToJsonString());
      return PrimarySettings.Read(file);
   }

   public void Dispose() => _folder.Delete(recursive: true);
}
