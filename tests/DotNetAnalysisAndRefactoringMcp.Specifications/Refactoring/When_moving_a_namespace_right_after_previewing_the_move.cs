using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   Each of six namespaces with namespaces nested in it in files of their own (<see cref="ANamespaceWithNestedNamespaces"/>)
///   previewed moved under <c>Shapes.Drawing.Supplies</c> by a dry run, then moved, as an agent does.
/// </summary>
/// <remarks>
///   <para>
///     Until 2026-12-10 the preview ran ReSharper's refactoring and rolled it back, and the rollback could split the
///     namespace in ReSharper's symbol cache: the move that followed then changed only some of its files, and left the
///     nested namespaces' declarations, or more, as they were (specifications-no-longer-named-contracts, 2026-12-09, in
///     a worktree of <c>~/.claude</c>). Whether it did hangs on the order in which ReSharper rolls the files back and on
///     which of them had syntax trees before. A quarter of the moves went wrong in the sandbox, with the trees of one
///     of each namespace's own files and of one nested namespace's file read first, as here: so six namespaces.
///   </para>
///   <para>
///     It changes files, so it previews and moves once, for every fact: xUnit makes an instance per fact, and runs a
///     class's facts one at a time.
///   </para>
/// </remarks>
public class When_moving_a_namespace_right_after_previewing_the_move(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<List<Observed>> Once = new();

   readonly List<Observed> _moves = Once.Result(() => [.. Enumerable.Range(1, 6).Select(it => Observe(sandbox, $"Inks{it}"))]);

   [XF] public void each_preview_lists_the_files_of_the_nested_namespaces() => _moves.Must().Satisfy(it => it.All(move => move.Preview.ContainsOrdinal(move.NestedNamespacesFilesListed)));
   [XF] public void each_move_lists_them_too() => _moves.Must().Satisfy(it => it.All(move => move.Answer.ContainsOrdinal(move.NestedNamespacesFilesListed)));
   [XF] public void each_namespace_s_own_declarations_are_moved() => _moves.Must().Satisfy(it => it.All(move => move.OwnDeclarationsMoved));
   [XF] public void and_those_of_the_namespaces_nested_in_it() => _moves.Must().Satisfy(it => it.All(move => move.NestedDeclarationsMoved));
   [XF] public void and_no_file_has_errors() => _moves.Must().Satisfy(it => it.All(move => move.Errors.All(answer => answer.ContainsOrdinal("0 diagnostics"))));

   sealed record Observed(string Preview, string Answer, string NestedNamespacesFilesListed, List<string> Files, string MovedTo, List<string> Errors)
   {
      public bool OwnDeclarationsMoved => Files.Take(2).All(it => it.StartsWithOrdinal($"namespace {MovedTo};"));
      public bool NestedDeclarationsMoved => Files[2].StartsWithOrdinal($"namespace {MovedTo}.OnPaper;") && Files[3].StartsWithOrdinal($"namespace {MovedTo}.OnCanvas;");
   }

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox, string name)
   {
      var @namespace = new ANamespaceWithNestedNamespaces(sandbox, name);
      sandbox.McpServer.CallTool("get_file_errors", new { filePaths = new[] { @namespace.OwnFiles[0], @namespace.NestedNamespacesFiles[0] } });
      var movedTo = $"Shapes.Drawing.Supplies.{name}";
      var preview = sandbox.McpServer.CallTool("rename_symbol", new { filePath = @namespace.OwnFiles[0], line = 1, column = 26, newName = movedTo, dryRun = true });
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { filePath = @namespace.OwnFiles[0], line = 1, column = 26, newName = movedTo });
      List<string> files = [.. @namespace.Files];
      return new Observed(preview,
                          answer,
                          @namespace.NestedNamespacesFilesListed,
                          [.. files.Select(File.ReadAllText)],
                          movedTo,
                          [.. files.Select(it => sandbox.McpServer.CallTool("get_file_errors", new { filePath = it }))]);
   }
}
