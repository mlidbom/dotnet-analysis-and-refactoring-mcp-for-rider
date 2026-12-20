#nullable enable
using System.IO;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>A file an edit moves on disk, once Rider has saved the edit: from where, to where.</summary>
public sealed class FileMove(string from, string to)
{
   public string From { get; } = from;

   public string To { get; } = to;

   internal string? MovedText { get; private set; }
   internal bool Made => MovedText != null;
   internal string? Refusal { get; private set; }

   internal void Make(SavedEdit saved)
   {
      if(File.Exists(To) || Directory.Exists(To))
      {
         Refusal = "the destination already exists";
         return;
      }
      if(saved.VerifiedTextOf(From) is not {} text)
      {
         Refusal = "Royder couldn't verify the saved edit on disk";
         return;
      }

      Directory.CreateDirectory(Path.GetDirectoryName(To)!);
      File.Move(From, To);
      MovedText = text;
   }
}
