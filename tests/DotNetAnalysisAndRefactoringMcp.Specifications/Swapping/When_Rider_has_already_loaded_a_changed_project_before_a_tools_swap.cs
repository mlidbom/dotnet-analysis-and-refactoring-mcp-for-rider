using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Swapping;

/// <summary>
///   Rider took in the changes with the previous tools build. Hold all rescan answers past a read's
///   deadline on the first call after the swap. Asking Rider to reload again would leave a note.
/// </summary>
public class When_Rider_has_already_loaded_a_changed_project_before_a_tools_swap(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_first_build_sees_the_new_reference() => _the.Before.Must().Contain("references: Pigments, Shapes");
   [XF] public void the_new_build_keeps_the_reference() => _the.After.Must().Contain("references: Pigments, Shapes");
   [XF] public void the_first_call_after_the_swap_asks_for_no_reload() => _the.After.Must().NotContain("still loading the project model");
   [XF] public void without_the_tracker_comparison_it_rescans_instead() => _the.WithoutComparison.Must().Contain("still loading the project model");
   [XF] public void a_change_the_previous_build_never_saw_is_taken_in() => _the.Reverted.Must().NotContain("references: Pigments, Shapes");

   sealed record Observed(string Before, string After, string WithoutComparison, string Reverted);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var project = sandbox.PathOf("Shapes.Web/Shapes.Web.csproj");
      var build = sandbox.PathOf("Directory.Build.props");
      var packages = sandbox.PathOf("Directory.Packages.props");
      var originals = new[] { project, build, packages }.ToDictionary(it => it, File.ReadAllText);
      var server = sandbox.McpServer;
      string before;
      string after;
      string withoutComparison;
      try
      {
         File.WriteAllText(project, originals[project].Replace("</Project>", """
            <ItemGroup><ProjectReference Include="../Pigments/Pigments.csproj" /></ItemGroup>
            </Project>
            """, StringComparison.Ordinal));
         File.WriteAllText(build, "<Project><PropertyGroup><Palette>Ochre</Palette></PropertyGroup></Project>");
         File.WriteAllText(packages, "<Project><PropertyGroup><PaletteVersion>1</PaletteVersion></PropertyGroup></Project>");
         before = Structure();
         after = FirstCallWithRescansHeld(missingTrackerMethod: false);
         withoutComparison = FirstCallWithRescansHeld(missingTrackerMethod: true);
         // Let this build finish its delayed rescan before making a change only the next build should see.
         Structure();
      }
      finally
      {
         foreach(var (file, original) in originals) File.WriteAllText(file, original);
      }

      sandbox.DeployTheToolsAgain();
      return new Observed(before, after, withoutComparison, Structure());

      string Structure() => server.CallTool("get_solution_structure", new {});

      string FirstCallWithRescansHeld(bool missingTrackerMethod)
      {
         sandbox.DeployTheToolsAgain();
         return server.CallWithMeta("get_solution_structure", new {}, new JsonObject
         {
            ["dev.magnus.royder/holdRescanAnswersSeconds"] = 10,
            ["dev.magnus.royder/missingTrackerMethod"] = missingTrackerMethod
         }).Text;
      }
   }
}
