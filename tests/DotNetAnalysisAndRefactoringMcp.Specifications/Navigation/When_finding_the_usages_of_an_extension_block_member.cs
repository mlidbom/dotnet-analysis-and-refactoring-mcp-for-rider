using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Navigation;

/// <summary>
///   The members of ShapeExtensions' C# 14 extension block: Shapes.Drawing.Growing.Enlargements calls Grown and reads
///   Diameter, and Grown reads Diameter too. A call of a method refers to the static method the method compiles to,
///   and until 2026-12-04 find_usages and the incoming call tree, asked by its name or at its declaration, found none
///   of its calls. A read of a property refers to the property as the block declares it, and was always found.
/// </summary>
public class When_finding_the_usages_of_an_extension_block_member(TheSandboxWithTheFixtureSolution sandbox)
{
   const string TheCallOfGrown = "\nShapes.Drawing\\Growing\\Enlargements.cs\n  6: public static Circle WithAMargin(Circle circle) => circle.Grown(1);";

   readonly string _methodByItsName = sandbox.McpServer.CallTool("find_usages", new { symbolName = "Shapes.ShapeExtensions.Grown" });
   readonly string _methodAtItsDeclaration = sandbox.McpServer.CallTool("find_usages", new { filePath = sandbox.PathOf("Shapes/ShapeExtensions.cs"), line = 17, column = 19 });
   readonly string _property = sandbox.McpServer.CallTool("find_usages", new { symbolName = "Shapes.ShapeExtensions.Diameter" });
   readonly string _callersOfTheMethod = sandbox.McpServer.CallTool("get_call_hierarchy", new { symbolName = "Shapes.ShapeExtensions.Grown", direction = "incoming" });

   [XF] public void a_method_asked_by_its_name_has_its_call() => _methodByItsName.Must().Contain(TheCallOfGrown);

   [XF] public void a_method_asked_at_its_declaration_has_its_call() => _methodAtItsDeclaration.Must().Contain(TheCallOfGrown);

   [XF] public void a_property_has_its_reads_inside_the_block_and_outside_it() =>
      _property.Must().Satisfy(it => it.ContainsOrdinal("\n  17: public Circle Grown(double by) => new(circle.Diameter / 2 + by);")
                                  && it.ContainsOrdinal("\n  8: public static double WidthOf(Circle circle) => circle.Diameter;"));

   [XF] public void a_methods_incoming_call_tree_lists_the_method_that_calls_it() =>
      _callersOfTheMethod.Must().Contain("\n  Shapes.Drawing.Growing.Enlargements.WithAMargin  Shapes.Drawing\\Growing\\Enlargements.cs:6\n    6: public static Circle WithAMargin(Circle circle) => circle.Grown(1);");
}
