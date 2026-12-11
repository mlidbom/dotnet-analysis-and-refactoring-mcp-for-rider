using Microsoft.CodeAnalysis;

namespace DotNetAnalysisAndRefactoringMcp.FixtureSourceGenerator;

/// <summary>
///   The fixture solution's Shapes project's source generator, for the specifications of how the tools name a member
///   that no file of the solution declares: types wholly generated, <c>Shapes.Ruler</c> and <c>Shapes.RulerUnit</c> in one
///   file, and a member generated into a
///   type whose other part the solution declares, <c>Shapes.Swatch.Shade</c>, beside <c>Shapes/Swatch.cs</c>.
/// </summary>
/// <remarks>
///   Its output is the same whatever the project holds, so Rider has it as soon as it runs the generator, and the
///   specifications don't depend on how soon it runs it again after a change.
/// </remarks>
[Generator]
public sealed class ShapesSourceGenerator : IIncrementalGenerator
{
   public void Initialize(IncrementalGeneratorInitializationContext context) =>
      context.RegisterPostInitializationOutput(it =>
      {
         it.AddSource("Ruler.g.cs", """
                                    namespace Shapes;

                                    /// <summary>A type no file of the solution declares: the source generator writes all of it.</summary>
                                    public static class Ruler
                                    {
                                       public static int Doubled(int length) => length * 2;
                                    }

                                    /// <summary>A second type the source generator writes in the same file, whose name holds Ruler's.</summary>
                                    public enum RulerUnit { Inch, Centimetre }
                                    """);
         it.AddSource("Swatch.g.cs", """
                                     namespace Shapes;

                                     public sealed partial class Swatch
                                     {
                                        /// <summary>A member the source generator writes into a type whose other part Swatch.cs declares.</summary>
                                        public int Shade() => Ruler.Doubled(25);
                                     }
                                     """);
         it.AddSource("Swatch.Tint.g.cs", """
                                          namespace Shapes;

                                          public sealed partial class Swatch
                                          {
                                             public sealed partial class Tint
                                             {
                                                /// <summary>A member the source generator writes into a nested type whose other part Swatch.Tint.cs declares.</summary>
                                                public int Depth() => 3;
                                             }
                                          }
                                          """);
      });
}
