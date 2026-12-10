using System.Xml.Linq;
using Compze.SystemCE;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>
///   The few settings the <see cref="SandboxRider"/> needs so that nothing waits for a human: it exits without asking
///   for confirmation, it trusts the solutions it's given without the "Trust and open?" dialog, and it has no Git
///   integration, which asks whether to add a file to Git.
/// </summary>
/// <remarks>
///   Rider writes its settings files when it exits, over whatever was written meanwhile, so these are written only
///   while the sandbox isn't running.<br/>
///   Rider's Git integration asks whether to add each file Rider creates in a Git repository to Git, such as the file
///   a Roslyn quick-fix adds, in a modal dialog. On the sandbox's hidden desktop nobody answers it, and until it is
///   answered Rider's frontend makes no file writable: every edit after it hung (2026-12-10). The standalone primary's
///   private Rider has no Git integration either.
/// </remarks>
sealed class SandboxRiderSettings
{
   readonly string _configurationFolder;
   readonly string _optionsFolder;

   public SandboxRiderSettings(string configurationFolder)
   {
      _configurationFolder = configurationFolder;
      _optionsFolder = Path.Combine(configurationFolder, "options");
   }

   public void Write(IReadOnlyList<string> trustedFolders)
   {
      Directory.CreateDirectory(_optionsFolder);
      Update("ide.general.xml", "GeneralSettings", component => SetOption(component, "confirmExit", "false"));
      Update(TrustedPathsFile, "Trusted.Paths.Settings", component => TrustEverythingUnder(component, trustedFolders));
      Disable(GitIntegration);
   }

   /// <summary>The id of Rider's Git integration, the plugin that asks whether to add a file to Git.</summary>
   const string GitIntegration = "Git4Idea";

   /// <summary>Adds <paramref name="pluginId"/> to the plugins Rider leaves out at its start, keeping the others listed there.</summary>
   void Disable(string pluginId)
   {
      var file = Path.Combine(_configurationFolder, "disabled_plugins.txt");
      var disabled = File.Exists(file) ? File.ReadAllLines(file).ToList() : [];
      if(disabled.Contains(pluginId)) return;
      File.WriteAllLines(file, [..disabled, pluginId]);
   }

   /// <summary>Whether the settings written last trust <paramref name="path"/>: one of the folders they trust holds it.</summary>
   public bool Trust(string path)
   {
      var file = Path.Combine(_optionsFolder, TrustedPathsFile);
      if(!File.Exists(file)) return false;
      var fullPath = Path.GetFullPath(path);
      return XDocument.Load(file).Descendants("option")
                      .Where(it => (string?)it.Attribute("name") == TrustedPathsOption)
                      .Descendants("option")
                      .Select(it => (string?)it.Attribute("value"))
                      .OfType<string>()
                      .Any(folder => fullPath.StartsWithOrdinalIgnoreCase(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar));
   }

   const string TrustedPathsFile = "trusted-paths.xml";
   const string TrustedPathsOption = "TRUSTED_PATHS";

   void Update(string fileName, string componentName, Action<XElement> change)
   {
      var file = Path.Combine(_optionsFolder, fileName);
      var settings = File.Exists(file) ? XDocument.Load(file) : new XDocument(new XElement("application"));
      var application = settings.Root ?? throw new InvalidOperationException($"{file} has no root element.");
      var component = application.Elements("component").FirstOrDefault(it => (string?)it.Attribute("name") == componentName);
      if(component is null) application.Add(component = new XElement("component", new XAttribute("name", componentName)));
      change(component);
      settings.Save(file);
   }

   static void SetOption(XElement component, string name, string value)
   {
      component.Elements("option").Where(it => (string?)it.Attribute("name") == name).Remove();
      component.Add(new XElement("option", new XAttribute("name", name), new XAttribute("value", value)));
   }

   static void TrustEverythingUnder(XElement component, IReadOnlyList<string> folders)
   {
      component.Elements("option").Where(it => (string?)it.Attribute("name") == TrustedPathsOption).Remove();
      component.Add(new XElement("option",
                                 new XAttribute("name", TrustedPathsOption),
                                 new XElement("list", folders.Select(folder => new XElement("option", new XAttribute("value", folder))))));
   }
}
