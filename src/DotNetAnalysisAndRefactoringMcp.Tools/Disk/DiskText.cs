using System;
using System.IO;
using System.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   A file's text on disk, read at one moment, as compared with Rider's copy of it, a document's text: line endings and
///   a byte order mark are representation, not content, and Rider may normalize either.
/// </summary>
sealed class DiskText
{
   /// <summary>The file's text, its line endings and byte order mark normalized; null when it couldn't be read.</summary>
   readonly string _text;

   readonly string _whyUnreadable;

   DiskText(string text, string whyUnreadable) => (_text, _whyUnreadable) = (text, whyUnreadable);

   /// <summary>What <paramref name="file"/> holds on disk now, or why it can't be read.</summary>
   public static DiskText Now(string file)
   {
      try
      {
         return new DiskText(Normalized(Of(file)), null);
      }
      catch(IOException exception)
      {
         return new DiskText(null, exception.Message);
      }
   }

   /// <summary>Whether <paramref name="file"/> holds <paramref name="text"/> on disk.</summary>
   /// <remarks>
   ///   A file that can't be read, such as one another process is writing, or one that isn't there, can't be shown to
   ///   hold it, so it doesn't: the disk sync then waits for it, and edit tools are refused while it stays unreadable.
   ///   Until 2026-11-15 an unreadable file counted as holding it, and an edit went ahead on what may have been Rider's
   ///   old copy.
   /// </remarks>
   public static bool Holds(string file, string text) => Now(file).Holds(text);

   /// <summary>Whether the file held <paramref name="text"/>: see <see cref="Holds(string, string)"/> for one that couldn't be read.</summary>
   public bool Holds(string text) => _text != null && _text == Normalized(text);

   /// <summary>
   ///   Whether the file was empty: as Rider's frontend leaves a file it saves until it has written the text
   ///   (<see cref="SafeWrite"/>).
   /// </summary>
   public bool IsEmpty => _text == "";

   /// <summary>Whether this read and <paramref name="other"/> found the same text.</summary>
   public bool IsSameAs(DiskText other) => _text != null && _text == other._text;

   /// <summary>
   ///   How <paramref name="file"/> on disk differs from <paramref name="text"/>, for a note: see
   ///   <see cref="DifferenceFrom"/>.
   /// </summary>
   public static string DifferenceOf(string file, string text) => Now(file).DifferenceFrom(text);

   /// <summary>
   ///   How the file differed from <paramref name="text"/>, for a note: the first line in which they differ, as each has
   ///   it, or why the file couldn't be read. Null when it held the text.
   /// </summary>
   public string DifferenceFrom(string text)
   {
      if(_text == null) return $"the file can't be read: {_whyUnreadable}";

      var onDisk = _text;
      var inRider = Normalized(text);
      if(onDisk == inRider) return null;

      var diskLines = onDisk.Split('\n');
      var riderLines = inRider.Split('\n');
      var line = Enumerable.Range(0, Math.Max(diskLines.Length, riderLines.Length)).First(it => LineOf(diskLines, it) != LineOf(riderLines, it));
      return $"from line {line + 1}: {Quoted(LineOf(diskLines, line))} on disk, {Quoted(LineOf(riderLines, line))} in Rider";

      static string LineOf(string[] lines, int index) => index < lines.Length ? lines[index] : null;
      static string Quoted(string line) => line == null ? "no line" : $"\"{(line.Length > 80 ? line.Substring(0, 80) + "\u2026" : line)}\"";
   }

   /// <summary>
   ///   The file's text, read without keeping anyone from writing or deleting it meanwhile, as Rider's frontend does when
   ///   it saves a document.
   /// </summary>
   /// <remarks>
   ///   <see cref="File.ReadAllText(string)"/> shares a file only for reading. While an edit's files were read every 50 ms
   ///   to see whether Rider had saved them (<see cref="UnsavedDocuments"/>), the frontend's save of one failed with "The
   ///   process cannot access the file because it is being used by another process", and a rename left that file's
   ///   declaration unchanged while its caller was renamed, with the file's <c>~</c> copy beside it (from usage-tracking,
   ///   2026-11-26).
   /// </remarks>
   public static string Of(string file)
   {
      using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
      using var reader = new StreamReader(stream);
      return reader.ReadToEnd();
   }

   static string Normalized(string text) => text.TrimStart('\uFEFF').Replace("\r\n", "\n");
}
