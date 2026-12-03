using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.ToolList;

/// <summary>
///   Each Rider serves the newest tools build deployed, which can define a tool otherwise than the build the pinned
///   catalog was captured from, or have tools it lacks. The private Rider lists its tools while it has a worktree open.
/// </summary>
public class When_both_Riders_and_the_pinned_catalog_list_a_tool_of_one_name : APrimaryWithStandInRiders
{
   JArray _listed = null!;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      DesktopRiders.Tools = [ATool.WithASolutionSelector("find_usages", "As the desktop Riders define it."),
                             ATool.WithASolutionSelector("desktop_only", "Only the desktop Riders list it.")];
      PrivateRider.Tools = [ATool.WithASolutionSelector("find_usages", "As the private Rider defines it."),
                            ATool.WithASolutionSelector("private_only", "Only the private Rider lists it.")];
      await DesktopRiders.Listen();
      await CallNamingAFileIn(Repositories.Named);
      _listed = await ListedTools();
   }

   [XF] public void it_lists_each_tool_once_the_desktop_Riders_first_then_the_private_Rider_s_then_the_pinned_catalog_s() =>
      ATool.NamesOf(_listed).Must().SequenceEqual(["find_usages", "desktop_only", "private_only", "list_solutions", "describe_royder", "warm_worktree", "close_worktree"]);

   [XF] public void it_lists_that_tool_as_the_desktop_Riders_define_it() =>
      ((string)_listed.Named("find_usages")["description"]!).Must().Be("As the desktop Riders define it.");
}
