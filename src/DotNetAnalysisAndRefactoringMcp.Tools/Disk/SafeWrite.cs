using System.IO;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   IntelliJ's safe write, by which Rider's frontend writes a file it saves: it copies the file to <c>name~</c> beside
///   it, opens the file, which empties it, writes the new text, closes the file, and deletes the copy.
/// </summary>
/// <remarks>
///   <para>
///     Until the new text is written, a read of the file finds it empty, and until the file is closed, a read that shares
///     it only with readers, as <see cref="File.ReadAllText(string)"/> does, fails with "being used by another process".
///     IntelliJ's <c>SafeFileOutputStream</c> opens the file to write through to the disk (<c>SYNC</c>), so under load
///     that took more than half a second: in full runs of the specifications on 2026-12-03, Royder read files a batch of
///     renames had just saved as empty, and warned that they didn't hold the edit's result, and a specification's read of
///     one right after the answer failed. <c>tests/live_save_window.py</c> watches a file while Rider saves renames in it.
///   </para>
///   <para>
///     A save that fails can leave the copy behind, until the next save of the file replaces it and deletes it. With
///     safe write off, a setting of Rider's, the frontend writes the file in place, with no copy and no write-through.
///   </para>
/// </remarks>
static class SafeWrite
{
   /// <summary>Whether Rider's frontend is in the middle of writing <paramref name="file"/>: its copy is beside it.</summary>
   public static bool IsUnderWay(string file) => File.Exists(file + "~");
}
