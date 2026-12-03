using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Harness;

/// <summary>A tool as a Rider or the pinned catalog lists it in answer to <c>tools/list</c>, made up by a specification.</summary>
static class ATool
{
   /// <summary>A tool that takes a solution selector, <c>solutionName</c>, as each of Royder's solution tools does.</summary>
   public static JObject WithASolutionSelector(string name, string description) => new()
   {
      ["name"] = name, ["description"] = description,
      ["inputSchema"] = new JObject { ["type"] = "object", ["properties"] = new JObject
         { ["solutionName"] = new JObject { ["type"] = "string", ["description"] = "The Rider's own description of its selector." } } }
   };

   /// <summary>
   ///   A tool that edits files, as its definition's <c>_meta</c> says (<see cref="DotNetAnalysisAndRefactoringMcp.Tools.EditCall.EditsFilesKey"/>),
   ///   such as <c>rename_symbol</c>.
   /// </summary>
   public static JObject ThatEditsFiles(string name)
   {
      var tool = WithASolutionSelector(name, $"As the pinned catalog defines {name}.");
      tool["_meta"] = new JObject { [DotNetAnalysisAndRefactoringMcp.Tools.EditCall.EditsFilesKey] = true };
      return tool;
   }

   /// <summary>The names of <paramref name="tools"/>, in order.</summary>
   public static string[] NamesOf(JArray tools) => [..tools.Select(it => (string)it["name"]!)];

   /// <summary>The tool of <paramref name="tools"/> named <paramref name="name"/>.</summary>
   public static JObject Named(this JArray tools, string name) => tools.OfType<JObject>().Single(it => (string?)it["name"] == name);
}
