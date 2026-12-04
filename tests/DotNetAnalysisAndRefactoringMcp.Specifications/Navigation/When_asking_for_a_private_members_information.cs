using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Navigation;

/// <summary>
///   Until 2026-12-04 get_symbol_info and go_to_definition headed a member with its signature alone, without its access.
///   A compiled method's overloads include its non-public ones, and an agent wrote a call to one of those.
/// </summary>
public class When_asking_for_a_private_members_information(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly string _information = sandbox.McpServer.CallTool("get_symbol_info", new { symbolName = "Shapes.Drawing.Drawing._shapes" });
   readonly string _definition = sandbox.McpServer.CallTool("go_to_definition", new { symbolName = "Shapes.Drawing.Drawing._shapes" });

   [XF] public void its_information_says_it_is_private() => _information.Must().StartWith("private field _shapes : ");

   [XF] public void and_so_does_its_definition() => _definition.Must().StartWith("private field _shapes : ");
}
