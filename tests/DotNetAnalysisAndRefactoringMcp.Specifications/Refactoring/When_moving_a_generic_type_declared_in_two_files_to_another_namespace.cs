using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   <c>Shelf&lt;TItem&gt;</c>, a generic type declared in two parts, <c>Shelf.cs</c> and <c>Shelf.Slot.cs</c>, and used in
///   <c>ShelfUser.cs</c>: previewed with a dry run, then moved. Until 2026-12-08 both were refused, saying the refactoring
///   left the declaration in its old namespace: the check looked the moved type up by its name, not its CLR name,
///   <c>Shelf`1</c>.
/// </summary>
/// <remarks>
///   It changes files, so it moves the type once, for every fact: xUnit makes an instance per fact, and runs a class's
///   facts one at a time. The files are read as the answer comes, since an edit tool saves what it changed before it answers.
/// </remarks>
public class When_moving_a_generic_type_declared_in_two_files_to_another_namespace(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_dry_run_says_it_would_move_it() => _the.DryRun.Must().Contain("Would move Shelf from Shapes.Drawing.Moving to Shapes.Drawing.Storing");

   [XF] public void the_move_says_it_moved_it() => _the.Move.Must().Contain("Moved Shelf from Shapes.Drawing.Moving to Shapes.Drawing.Storing");

   [XF] public void both_files_of_its_declaration_move_to_the_folder_of_the_namespace() =>
      _the.FileNames.Must().Satisfy(it => it.Contains("Storing/Shelf.cs") && it.Contains("Storing/Shelf.Slot.cs") &&
                                          !it.Contains("Moving/Shelf.cs") && !it.Contains("Moving/Shelf.Slot.cs"));

   [XF] public void both_are_in_the_new_namespace() =>
      new { _the.Declaration, _the.Part }.Must().Satisfy(it => it.Declaration.ContainsOrdinal("namespace Shapes.Drawing.Storing") &&
                                                               it.Part.ContainsOrdinal("namespace Shapes.Drawing.Storing"));

   [XF] public void the_file_that_uses_it_has_no_errors() => _the.UserErrors.Must().Contain("0 diagnostics");

   sealed record Observed(string DryRun, string Move, string Declaration, string Part, string UserErrors, List<string> FileNames);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var dryRun = sandbox.McpServer.CallTool("move_type_to_namespace", new { symbolName = "Shapes.Drawing.Moving.Shelf", newNamespace = "Shapes.Drawing.Storing", dryRun = true });
      var move = sandbox.McpServer.CallTool("move_type_to_namespace", new { symbolName = "Shapes.Drawing.Moving.Shelf", newNamespace = "Shapes.Drawing.Storing" });
      var drawing = sandbox.PathOf("Shapes.Drawing");
      var declaration = sandbox.PathOf("Shapes.Drawing/Storing/Shelf.cs");
      // Read only once the move is known to have put it there: a missing file says nothing of what the move answered.
      if(!File.Exists(declaration))
         throw new InvalidOperationException($"After the move the declaration isn't at {declaration}. The dry run answered:\n{dryRun}\n---\nThe move answered:\n{move}");
      return new Observed(dryRun,
                          move,
                          File.ReadAllText(declaration),
                          File.ReadAllText(sandbox.PathOf("Shapes.Drawing/Storing/Shelf.Slot.cs")),
                          sandbox.McpServer.CallTool("get_file_errors", new { filePath = sandbox.PathOf("Shapes.Drawing/Moving/ShelfUser.cs") }),
                          [.. Directory.GetFiles(drawing, "*.cs", SearchOption.AllDirectories).Select(it => Path.GetRelativePath(drawing, it).Replace(Path.DirectorySeparatorChar, '/'))]);
   }
}
