using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;
using static Compze.Must.MustActions;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.PinnedCatalog;

/// <summary>
///   The pinned catalog, the tools and MCP handshake a package's catalog capture took from the package's own tools build,
///   which the primary serves on a cold start. It starts only with one captured from the build its settings name.
/// </summary>
public class Reading_the_pinned_catalog : IDisposable
{
   const string TheSettingsBuild = "primary-0123456789abcdef";

   readonly string _file = Path.Combine(Path.GetTempPath(), $"royder-pinned-catalog-{Guid.NewGuid():N}.json");

   /// <summary>The catalog as the file will hold it, which each context changes: at first, as a capture writes it.</summary>
   protected JObject Catalog { get; } = new()
   {
      ["build"] = TheSettingsBuild, ["host"] = "the packaged host's hash",
      ["tools"] = new JArray(new JObject { ["name"] = "list_solutions" }, new JObject { ["name"] = "find_usages" }),
      ["initialize"] = new JObject { ["serverInfo"] = new JObject { ["name"] = "dotnet-analysis-and-refactoring" } }
   };

   private protected Func<ToolCatalog> Reading => () =>
   {
      File.WriteAllText(_file, Catalog.ToString());
      return new ToolCatalog(_file, TheSettingsBuild);
   };

   [XF] public void it_provides_a_tool_it_lists() => Reading().Provides("find_usages").Must().BeTrue();

   [XF] public void it_does_not_provide_a_tool_it_does_not_list() => Reading().Provides("rename_symbol").Must().BeFalse();

   public void Dispose() => File.Delete(_file);

   public class captured_from_another_tools_build : Reading_the_pinned_catalog
   {
      public captured_from_another_tools_build() => Catalog["build"] = "primary-fedcba9876543210";

      [XF] public void is_refused_as_another_build_s() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Be("The tool catalog belongs to another build.");
   }

   public class without_list_solutions : Reading_the_pinned_catalog
   {
      public without_list_solutions() => Catalog["tools"] = new JArray(new JObject { ["name"] = "find_usages" }, new JObject { ["name"] = "rename_symbol" });

      [XF] public void is_refused_as_not_captured_from_a_Rider_serving_its_solution_tools() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Be("The cold catalog must come from a Rider serving its solution tools.");
   }

   public class without_the_identity_of_the_host_it_was_captured_from : Reading_the_pinned_catalog
   {
      public without_the_identity_of_the_host_it_was_captured_from() => Catalog.Remove("host");

      [XF] public void is_refused_as_missing_it() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Be("Missing catalog host identity.");
   }
}
