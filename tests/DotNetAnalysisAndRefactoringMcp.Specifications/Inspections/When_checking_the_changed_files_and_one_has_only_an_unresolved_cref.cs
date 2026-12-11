using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Inspections;

/// <summary>
///   <c>RopeKnots.cs</c>, a new file whose one finding is a cref to a member of its class's extension block, which
///   ReSharper 2026.3 doesn't resolve and the compiler does, checked by <c>get_file_errors</c> alone and with the other
///   files changed since HEAD. ReSharper reports no cref that qualifies such a member by its class. Until 2026-12-11 the check of the changed files listed every cref ReSharper doesn't resolve as an error,
///   such as crefs of Cloyt's that its build resolves.
/// </summary>
/// <remarks>It adds a file, so it adds it once, for every fact.</remarks>
public class When_checking_the_changed_files_and_one_has_only_an_unresolved_cref(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_file_alone_has_the_cref_as_a_warning() => _the.FileErrors.Must().Contain("warning: Cannot resolve symbol 'extension' in a doc comment");

   [XF] public void the_check_of_the_changed_files_leaves_the_file_out() => _the.ChangedFilesErrors.Must().NotContain("RopeKnots.cs");

   sealed record Observed(string FileErrors, string ChangedFilesErrors);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var file = sandbox.PathOf("Shapes/RopeKnots.cs");
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(file,
                                                                                     """
                                                                                     namespace Shapes;

                                                                                     /// <summary>Knots tied in a rope.</summary>
                                                                                     public static class RopeKnots
                                                                                     {
                                                                                       /// <summary>How much of a rope a knot takes up, which <see cref="extension(Rope).Knotted(int)"/> subtracts.</summary>
                                                                                       public const double CentimetresPerKnot = 3;

                                                                                       extension(Rope rope)
                                                                                       {
                                                                                         /// <summary><paramref name="rope"/> with <paramref name="knots"/> knots tied in it.</summary>
                                                                                         public Rope Knotted(int knots) => new(rope.Centimetres - knots * CentimetresPerKnot);
                                                                                       }
                                                                                     }

                                                                                     """));
      // Alone first: a call that names a new file waits until Rider has it.
      return new Observed(sandbox.McpServer.CallTool("get_file_errors", new { filePath = file }),
                          sandbox.McpServer.CallTool("get_file_errors", new { changed = true }));
   }
}
