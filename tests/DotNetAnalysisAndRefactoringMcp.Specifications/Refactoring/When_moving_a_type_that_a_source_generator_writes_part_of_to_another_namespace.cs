using System.Text.Json.Nodes;
using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   <c>OpenedProcess</c>, a partial class with <c>[LibraryImport]</c> methods, whose bodies .NET's LibraryImport source
///   generator writes in a part of the class of its own, moved to another namespace; <c>OpenedProcessUser.cs</c> uses it.
///   ReSharper's Move throws partway on such a type at times, and in the sandbox did in a dozen tries in a row
///   (2026-12-08): until then the edit it had made so far was committed and saved, the type's namespace changed and the
///   file that uses it left without the using it needs.
/// </summary>
/// <remarks>
///   Whether the Move throws isn't in Royder's hands, so the specification holds either outcome to what Royder promises:
///   the type moved whole, or nothing changed and the answer says how to move it by hand. It changes files, so it moves
///   the type once, for every fact.
/// </remarks>
public class When_moving_a_type_that_a_source_generator_writes_part_of_to_another_namespace(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void either_the_type_moves_whole_or_nothing_is_changed() =>
      _the.Must().Satisfy(it => it.MovedWhole || it.NothingChanged);

   [XF] public void a_move_that_failed_says_that_nothing_was_changed_and_how_to_move_the_type_by_hand() =>
      _the.Must().Satisfy(it => it.MovedWhole
                             || it.Answer.ContainsOrdinal("nothing was changed") && it.Answer.ContainsOrdinal("change its namespace by hand"));

   sealed record Observed(string Answer, string DeclarationBefore, string UserBefore, string? DeclarationAtItsOldPlace, string? DeclarationAtItsNewPlace, string User)
   {
      public bool MovedWhole => Answer.StartsWithOrdinal("Moved OpenedProcess")
                             && DeclarationAtItsOldPlace == null
                             && DeclarationAtItsNewPlace?.ContainsOrdinal("namespace Shapes.Drawing.Moving.Natives.Moved;") == true
                             && User.ContainsOrdinal("using Shapes.Drawing.Moving.Natives.Moved;");

      public bool NothingChanged => DeclarationAtItsOldPlace == DeclarationBefore && DeclarationAtItsNewPlace == null && User == UserBefore;
   }

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var declaration = sandbox.PathOf("Shapes.Drawing/Moving/Natives/OpenedProcess.cs");
      var movedDeclaration = sandbox.PathOf("Shapes.Drawing/Moving/Natives/Moved/OpenedProcess.cs");
      var user = sandbox.PathOf("Shapes.Drawing/Moving/OpenedProcessUser.cs");
      var declarationBefore = File.ReadAllText(declaration);
      var userBefore = File.ReadAllText(user);

      // An answer with isError too: a Move that threw.
      var answer = sandbox.McpServer.CallWithMeta("move_type_to_namespace",
                                                  new { symbolName = "Shapes.Drawing.Moving.Natives.OpenedProcess", newNamespace = "Shapes.Drawing.Moving.Natives.Moved" },
                                                  new JsonObject());

      return new Observed(answer.Text,
                          declarationBefore,
                          userBefore,
                          File.Exists(declaration) ? File.ReadAllText(declaration) : null,
                          File.Exists(movedDeclaration) ? File.ReadAllText(movedDeclaration) : null,
                          File.ReadAllText(user));
   }
}
