using Compze.Internals.SystemCE;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A static class of its own, which a specification writes into the fixture solution's copy, with one method,
///   <c>Sum</c>, of many parameters on one line: <c>p000</c>, <c>p001</c> and on. Renaming each to its
///   <see cref="NewNames"/>, <c>coordinate000</c> and on, moves every parameter after it along the line.<br/>
///   Any other members the specification needs follow the method, a line each.
/// </summary>
sealed class AMethodOfManyParameters
{
   /// <summary>The line of the file that declares the parameters, and uses them.</summary>
   public const int Line = 5;

   readonly TheSandboxWithTheFixtureSolution _sandbox;
   readonly string[] _membersAfterTheMethod;

   /// <summary>
   ///   Writes the class <paramref name="type"/>, in its own file, with <paramref name="count"/> parameters, and
   ///   <paramref name="membersAfterTheMethod"/> after the method.
   /// </summary>
   public AMethodOfManyParameters(TheSandboxWithTheFixtureSolution sandbox, string type, int count, params string[] membersAfterTheMethod)
   {
      _sandbox = sandbox;
      _membersAfterTheMethod = membersAfterTheMethod;
      Type = type;
      OldNames = Enumerable.Range(0, count).Select(it => $"p{it:000}").ToArray();
      NewNames = Enumerable.Range(0, count).Select(it => $"coordinate{it:000}").ToArray();
      File = FileOf(type);
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(() => System.IO.File.WriteAllText(File, Source(type, renamed: 0)));
   }

   public string Type { get; }
   public string File { get; }
   public string[] OldNames { get; }
   public string[] NewNames { get; }
   public string Namespace => "Shapes.Drawing.Renaming";

   /// <summary>The file the class <paramref name="type"/> is in, by the name of the type, as Rider renames it with the type.</summary>
   public string FileOf(string type) => _sandbox.PathOf($"Shapes.Drawing/Renaming/{type}.cs");

   /// <summary>The file's text with the class named <paramref name="type"/> and its first <paramref name="renamed"/> parameters renamed.</summary>
   public string Source(string type, int renamed)
   {
      var names = NewNames.Take(renamed).Concat(OldNames.Skip(renamed)).ToArray();
      string[] lines =
      [
         $"namespace {Namespace};",
         "",
         $"public static class {type}",
         "{",
         $"  public static int Sum({string.Join(", ", names.Select(it => $"int {it}"))}) => {string.Join(" + ", names)};",
         .. _membersAfterTheMethod.Select(it => $"  {it}"),
         "}",
         ""
      ];
      return string.Join("\n", lines);
   }

   /// <summary>A batch item that renames every parameter to its new name, at its position in the file as written.</summary>
   public object[] Renames()
   {
      var line = Source(Type, renamed: 0).Split('\n')[Line - 1];
      return OldNames.Zip(NewNames, (old, @new) => (object)new { filePath = File, line = Line, column = ColumnOf(line, old), newName = @new }).ToArray();
   }

   /// <summary>The 1-based column of the first <paramref name="name"/> in <paramref name="line"/>: where the parameter is declared.</summary>
   public static int ColumnOf(string line, string name) => line.IndexOfOrdinal($"int {name}") + "int ".Length + 1;
}
