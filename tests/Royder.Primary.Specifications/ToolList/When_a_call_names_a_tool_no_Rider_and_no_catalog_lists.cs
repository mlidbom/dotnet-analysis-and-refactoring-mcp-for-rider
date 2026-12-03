using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.ToolList;

public class When_a_call_names_a_tool_no_Rider_and_no_catalog_lists : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      _answer = await Call("rename_everything", new JObject { ["filePath"] = GitRepositories.FileIn(Repositories.Named) });
   }

   [XF] public void it_is_answered_that_no_tools_build_provides_it() =>
      _answer.Must().Be(new ToolAnswer("No tools build Royder serves provides 'rename_everything'.", IsError: true));

   [XF] public void the_private_Rider_opens_nothing_for_it() => PrivateRider.Opened.Must().BeEmpty();
}
