using Compze.Must;
using Compze.xUnitBDD;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Settings;
using static Compze.Must.MustActions;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.PinnedCatalog;

/// <summary>
///   The pinned catalog: the tools and MCP handshake a package's catalog capture took from the package's own tools build,
///   which the primary serves on a cold start. The primary reads it as it is wired, before it takes over the public port,
///   and refuses one it can't serve.
/// </summary>
public class Wiring_the_primary_with_a_pinned_catalog : ASettingsFile
{
   /// <summary>The catalog as its file will hold it, which each context changes: at first, as a capture writes it.</summary>
   protected JObject Catalog { get; } = new()
   {
      ["build"] = TheToolsBuild, ["host"] = "the packaged host's hash",
      ["tools"] = new JArray(new JObject { ["name"] = "list_solutions" }, new JObject { ["name"] = "find_usages" }),
      ["initialize"] = new JObject { ["serverInfo"] = new JObject { ["name"] = "dotnet-analysis-and-refactoring" } }
   };

   protected Action Wiring => () =>
   {
      File.WriteAllText(InTheFolder("catalog.json"), Catalog.ToString());
      using var http = PrimaryServices.RiderClient();
      new ServiceCollection().AddPrimary(Read(), http);
   };

   public class captured_from_another_tools_build : Wiring_the_primary_with_a_pinned_catalog
   {
      public captured_from_another_tools_build() => Catalog["build"] = "primary-fedcba9876543210";

      [XF] public void is_refused_as_another_build_s() =>
         Invoking(Wiring).Must().Throw<InvalidDataException>().Which.Message.Must().Be("The tool catalog belongs to another build.");
   }

   public class without_list_solutions : Wiring_the_primary_with_a_pinned_catalog
   {
      public without_list_solutions() => Catalog["tools"] = new JArray(new JObject { ["name"] = "find_usages" }, new JObject { ["name"] = "rename_symbol" });

      [XF] public void is_refused_as_not_captured_from_a_Rider_serving_its_solution_tools() =>
         Invoking(Wiring).Must().Throw<InvalidDataException>().Which.Message.Must().Be("The cold catalog must come from a Rider serving its solution tools.");
   }

   public class without_the_identity_of_the_host_it_was_captured_from : Wiring_the_primary_with_a_pinned_catalog
   {
      public without_the_identity_of_the_host_it_was_captured_from() => Catalog.Remove("host");

      [XF] public void is_refused_as_missing_it() =>
         Invoking(Wiring).Must().Throw<InvalidDataException>().Which.Message.Must().Be("Missing catalog host identity.");
   }
}
