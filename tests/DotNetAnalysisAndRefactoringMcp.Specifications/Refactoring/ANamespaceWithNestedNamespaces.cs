namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A namespace of its own, <c>Shapes.Drawing.</c><see cref="Name"/>, which a specification writes into the fixture
///   solution's copy: declared in two files, of the abstract classes <c>Ink&lt;TSurface&gt;</c> and
///   <c>Wash&lt;TSurface&gt;</c>, with the namespaces <c>OnPaper</c> and <c>OnCanvas</c> nested in it, each in a file of
///   its own, of the classes <c>Ink</c> and <c>Wash</c> that derive from those.
/// </summary>
sealed class ANamespaceWithNestedNamespaces
{
   /// <summary>Writes the namespace <paramref name="name"/>, and waits until Rider's file watcher has seen it.</summary>
   public ANamespaceWithNestedNamespaces(TheSandboxWithTheFixtureSolution sandbox, string name)
   {
      Name = name;
      OwnFiles = [sandbox.PathOf($"Shapes.Drawing/{name}/Ink.cs"), sandbox.PathOf($"Shapes.Drawing/{name}/Wash.cs")];
      NestedNamespacesFiles = [sandbox.PathOf($"Shapes.Drawing/{name}/OnPaper/InksOnPaper.cs"), sandbox.PathOf($"Shapes.Drawing/{name}/OnCanvas/InksOnCanvas.cs")];
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(Write);
   }

   public string Name { get; }

   /// <summary>The files that declare the namespace itself: <c>Ink.cs</c> and <c>Wash.cs</c>.</summary>
   public IReadOnlyList<string> OwnFiles { get; }

   /// <summary>The files that declare the namespaces nested in it: <c>OnPaper</c>'s, then <c>OnCanvas</c>'s.</summary>
   public IReadOnlyList<string> NestedNamespacesFiles { get; }

   /// <summary>Every file of the namespace: <see cref="OwnFiles"/>, then <see cref="NestedNamespacesFiles"/>.</summary>
   public IEnumerable<string> Files => OwnFiles.Concat(NestedNamespacesFiles);

   /// <summary>
   ///   The lines of a rename's answer that list the <see cref="NestedNamespacesFiles"/>, by their paths in the solution,
   ///   as it sorts them.
   /// </summary>
   public string NestedNamespacesFilesListed => $"  Shapes.Drawing\\{Name}\\OnCanvas\\InksOnCanvas.cs\n  Shapes.Drawing\\{Name}\\OnPaper\\InksOnPaper.cs\n";

   void Write()
   {
      WriteFile(OwnFiles[0], $"namespace Shapes.Drawing.{Name};\n\npublic abstract class Ink<TSurface>;\n");
      WriteFile(OwnFiles[1], $"namespace Shapes.Drawing.{Name};\n\npublic abstract class Wash<TSurface>;\n");
      WriteFile(NestedNamespacesFiles[0], $"namespace Shapes.Drawing.{Name}.OnPaper;\n\npublic sealed class Ink : Ink<string>;\n\npublic sealed class Wash : Wash<string>;\n");
      WriteFile(NestedNamespacesFiles[1], $"namespace Shapes.Drawing.{Name}.OnCanvas;\n\npublic sealed class Ink : Ink<int>;\n\npublic sealed class Wash : Wash<int>;\n");
   }

   static void WriteFile(string path, string text)
   {
      Directory.CreateDirectory(Path.GetDirectoryName(path)!);
      File.WriteAllText(path, text);
   }
}
