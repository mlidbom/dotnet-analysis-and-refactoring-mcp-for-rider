#nullable enable

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   The text before the first change in a refactoring and after the last.
///   Only a file that still holds <see cref="Before"/> can safely be given <see cref="After"/> again.
/// </summary>
sealed class DocumentEdit(string before, string after, bool hadBackup)
{
   public string Before { get; } = before;
   public string After { get; } = after;
   public bool HadBackup { get; } = hadBackup;

   /// <summary>The edit in the original file's line endings, only while the whole original still matches.</summary>
   public string? InTheLineEndingsOf(string original)
   {
      var before = Before.Replace("\r\n", "\n");
      var after = After.Replace("\r\n", "\n");
      if(original == before) return after;
      return original == before.Replace("\n", "\r\n") ? after.Replace("\n", "\r\n") : null;
   }
}
