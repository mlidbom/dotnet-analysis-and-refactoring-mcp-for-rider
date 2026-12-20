#nullable enable
using System;
using System.IO;
using System.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   Completes a write Rider counted as saved before its asynchronous writer failed.
///   Replaces the file only if it still holds the text from before the edit.
/// </summary>
/// <remarks>
///   On Windows a mapping can prevent Rider from truncating the file. The frontend removes
///   the document from its unsaved set when it queues the write, so another save request
///   can do nothing even after the mapping has gone.
/// </remarks>
static class FailedWrite
{
   /// <summary>
   ///   Returns why the write couldn't be completed, or null on success. Never truncate the original
   ///   or edit Rider's document. The caller verifies the file again and reconciles Rider with disk.
   /// </summary>
   public static string? Complete(string file, DocumentEdit edit)
   {
      try
      {
         if((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return "the file is a link";
         using var reader = new StreamReader(OpenForReplacement(file));
         var text = reader.ReadToEnd();
         if(edit.InTheLineEndingsOf(text) is not {} replacement)
            return "the file no longer holds the original text or its line endings cannot be preserved";

         var encoding = reader.CurrentEncoding;
         var body = encoding.GetBytes(text);
         var preamble = body.Length == reader.BaseStream.Length ? [] : encoding.GetPreamble();
         return Replace(file, edit, [.. preamble, .. body], [.. preamble, .. encoding.GetBytes(replacement)]);
      }
      catch(IOException exception) { return exception.Message; }
      catch(UnauthorizedAccessException exception) { return exception.Message; }
   }

   /// <summary>
   ///   Keep writers out while allowing the replacement.
   /// </summary>
   static FileStream OpenForReplacement(string file) =>
      File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

   /// <summary>
   ///   Check the path again after staging the new file. Comparing bytes also rules out lossy decoding
   ///   and verifies the byte order mark. Leave a pre-existing or different backup alone.
   /// </summary>
   static string? Replace(string file, DocumentEdit edit, byte[] original, byte[] replacement)
   {
      var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Royder"));
      var staged = Path.Combine(folder.FullName, Path.GetRandomFileName());
      var output = File.Open(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None);
      try
      {
         using(output) output.Write(replacement, 0, replacement.Length);

         using var current = OpenForReplacement(file);
         if(!Holds(current, original)) return "the file changed or its encoding could not be preserved";

         var backup = file + "~";
         using var copy = SafeWrite.IsUnderWay(file) ? OpenForReplacement(backup) : null;
         if(copy != null && (edit.HadBackup || !Holds(copy, original))) return "a different backup is beside the file";

         File.Replace(staged, file, null);
         if(copy != null) File.Delete(backup);
         return null;
      }
      finally { File.Delete(staged); }
   }

   static bool Holds(FileStream file, byte[] bytes)
   {
      if(file.Length != bytes.Length) return false;
      using var contents = new MemoryStream(bytes.Length);
      file.CopyTo(contents);
      return contents.ToArray().SequenceEqual(bytes);
   }
}
