using System.Text.Json;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Navigation;

/// <summary>
///   Like two versions of a NuGet package that keep the same assembly version. First one sproj
///   references the old DLL. Another references the new DLL, then both use the new one.
/// </summary>
public class When_two_DLLs_share_an_assembly_identity(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Type = "Lettering.TextLink";
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_first_reference_is_to_the_old_DLL() => _the.Before.Must().Contain("Background");
   [XF] public void the_new_reference_resolves_by_position() => _the.ByPosition.Must().Contain("Foreground");
   [XF] public void a_lookup_by_fname_is_ambiguous_while_both_are_referenced() => _the.Both.Must().Contain("Ambiguous symbol");
   [XF] public void the_ambiguity_lists_both_paths() =>
      Paths(_the.Both).Must().Satisfy(it => it.Length == 2 && it.Contains(_the.Old) && it.Contains(_the.New));
   [XF] public void after_the_upgrade_the_fname_finds_the_new_DLL() => _the.After.Must().Contain("Foreground");
   [XF] public void the_kind_filter_also_finds_the_new_DLL() => _the.WithKind.Must().Contain("Foreground");

   sealed record Observed(string Old, string New, string Before, string ByPosition, string Both, string After, string WithKind);

   static string[] Paths(string answer)
   {
      using var json = JsonDocument.Parse(answer);
      return [.. json.RootElement.GetProperty("candidates").EnumerateArray().Select(it => it.GetProperty("file").GetString()!)];
   }

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var old = Build("1.0.0", "Background");
      var latest = Build("2.0.0", "Foreground");
      var pigments = sandbox.PathOf("Pigments/Pigments.csproj");
      var web = sandbox.PathOf("Shapes.Web/Shapes.Web.csproj");
      var caller = sandbox.PathOf("Shapes.Web/Link.cs");
      var originals = new[] { pigments, web }.ToDictionary(it => it, File.ReadAllText);
      var server = sandbox.McpServer;
      try
      {
         Reference(pigments, old);
         var before = Source();
         Reference(web, latest);
         server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(caller, "class Link : Lettering.TextLink {}"));
         var position = server.CallTool("get_symbol_source", new { filePath = caller, line = 1, column = 24 });
         var both = Source();
         Reference(pigments, latest);
         var after = Source();
         var withKind = server.CallTool("get_symbol_source", new { symbolName = Type, kind = "type" });
         return new Observed(old, latest, before, position, both, after, withKind);
      }
      finally
      {
         File.Delete(caller);
         foreach(var (file, original) in originals) File.WriteAllText(file, original);
         server.CallTool("get_solution_structure", new {});
      }

      string Source() => server.CallTool("get_symbol_source", new { symbolName = Type });

      void Reference(string project, string path) =>
         File.WriteAllText(project, originals[project].Replace("</Project>", $"""
            <ItemGroup><Reference Include="Lettering"><HintPath>{path}</HintPath></Reference></ItemGroup>
            </Project>
            """, StringComparison.Ordinal));

      string Build(string version, string property)
      {
         var folder = Directory.CreateDirectory(sandbox.PathOf($"obj/Lettering/{version}")).FullName;
         File.WriteAllText(Path.Combine(folder, "Lettering.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <AssemblyVersion>0.0.0.0</AssemblyVersion>
                <FileVersion>{version}.0</FileVersion>
              </PropertyGroup>
            </Project>
            """);
         File.WriteAllText(Path.Combine(folder, "TextLink.cs"), $"namespace Lettering; public class TextLink {{ public int {property} => 0; }}");
         ExternalCommand.Run("dotnet", ["build", "-maxCpuCount:8", "-lowPriority", "Lettering.csproj"], folder);
         return Path.Combine(folder, "bin", "Debug", "net10.0", "Lettering.dll");
      }
   }
}
