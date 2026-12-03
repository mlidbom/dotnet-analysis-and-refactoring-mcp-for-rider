using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.ToolList;

/// <summary>A cold start: no desktop Rider listens and the private Rider has nothing open, so the pinned catalog's tools are listed.</summary>
public class When_no_Rider_lists_tools
{
   static readonly JObject TheToolWithoutASolutionSelector = new()
   {
      ["name"] = "describe_royder", ["description"] = "A tool of no solution.",
      ["inputSchema"] = new JObject { ["type"] = "object", ["properties"] = new JObject { ["topic"] = new JObject { ["type"] = "string" } } }
   };

   readonly JArray _listed = PrimaryToolCatalog.Listed(desktopRiders: null, privateRider: null, pinnedTools: new JArray(
      ATool.WithASolutionSelector("list_solutions", "The Rider's own description of list_solutions."),
      ATool.WithASolutionSelector("find_usages", "Find usages."),
      TheToolWithoutASolutionSelector));

   [XF] public void it_lists_the_pinned_catalog_s_tools_then_warm_worktree_and_close_worktree() =>
      ATool.NamesOf(_listed).Must().SequenceEqual(["list_solutions", "find_usages", "describe_royder", "warm_worktree", "close_worktree"]);

   [XF] public void list_solutions_says_an_absolute_file_path_or_solution_path_opens_its_checkout_even_with_desktop_Rider_closed() =>
      ((string)_listed.Named("list_solutions")["description"]!).Must().Be("List currently open solutions. " + PrimaryToolCatalog.OpenOnDemand);

   [XF] public void a_solution_selector_says_a_full_solution_path_opens_a_trusted_checkout_on_demand() =>
      ((string)_listed.Named("find_usages").SelectToken("inputSchema.properties.solutionName.description")!)
        .Must().StartWith("Full .sln/.slnx path to open a trusted checkout on demand");

   [XF] public void a_tool_without_a_solution_selector_is_listed_as_the_pinned_catalog_has_it() =>
      _listed.Named("describe_royder").ToString().Must().Be(TheToolWithoutASolutionSelector.ToString());
}
