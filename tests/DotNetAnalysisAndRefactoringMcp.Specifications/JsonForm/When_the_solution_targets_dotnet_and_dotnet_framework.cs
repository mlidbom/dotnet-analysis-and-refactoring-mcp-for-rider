using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.JsonForm;

/// <summary>
///   Both <c>mscorlib.dll</c> and <c>System.Runtime.dll</c> declare <see cref="string"/>.
///   The symbol linker should still get just one declaration.
/// </summary>
public class When_the_solution_targets_dotnet_and_dotnet_framework(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void Rider_has_loaded_the_framework_sproj() => _the.Structure.Must().Contain(".NETFramework,Version=v4.7.2");
   [XF] public void Rider_has_loaded_the_dotnet_sprojs() => _the.Structure.Must().Contain("net10.0");
   [XF] public void System_String_has_one_declaration() => _the.Declarations.Must().Be(1);
   [XF] public void the_type_lookup_also_picks_one_assembly() => _the.Source.Must().Contain("System.String — [assembly ");

   sealed record Observed(string Structure, int Declarations, string Source);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var file = sandbox.PathOf("Pigments/Pigments.csproj");
      var original = File.ReadAllText(file);
      var server = sandbox.McpServer;
      try
      {
         var structure = Load(original.Replace("net10.0</TargetFramework>", "net472</TargetFramework><LangVersion>latest</LangVersion>", StringComparison.Ordinal));
         var declarations = server.Json("go_to_definition", new { symbolName = "System.String", format = "json" });
         var source = server.CallTool("get_symbol_source", new { symbolName = "System.String", kind = "type" });
         return new Observed(structure, declarations["declarations"]!.AsArray().Count, source);
      }
      finally
      {
         Load(original);
      }

      string Load(string contents)
      {
         File.WriteAllText(file, contents);
         ExternalCommand.Run("dotnet", ["restore", "Pigments.csproj"], sandbox.PathOf("Pigments"));
         return server.CallTool("get_solution_structure", new {});
      }
   }
}
