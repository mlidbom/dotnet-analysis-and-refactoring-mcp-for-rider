#nullable enable
using System;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   An edit whose refactoring, ReSharper's own code, threw partway, and whose <see cref="EditTransaction"/> was rolled
///   back: nothing was changed. Its message says so, after what the refactoring threw, which it holds as its inner
///   exception for the log, and then what the tool knows of such a failure, if anything.
/// </summary>
sealed class RolledBackEdit(Exception thrown, string? note)
   : Exception($"{thrown.GetType().Name} in ReSharper's refactoring: {FirstLineOf(thrown.Message)} The edit was rolled back: nothing was changed."
             + (note == null ? "" : " " + note),
               thrown)
{
   static string FirstLineOf(string message)
   {
      var end = message.IndexOfAny(['\r', '\n']);
      return end < 0 ? message : message.Substring(0, end);
   }
}
