using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using DotNetAnalysisAndRefactoringMcp.Swapping;

namespace DotNetAnalysisAndRefactoringMcp.ToolCallRecords;

/// <summary>
///   The file of <see cref="ToolCallRecord"/>s, one JSON line each, which every Rider process of one Royder appends to:
///   the everyday Riders and the standalone primary's private Rider share one, the sandbox Riders another. The
///   development tools' <c>calls</c> command reads it.
/// </summary>
/// <remarks>
///   <para>
///     It is <see cref="CurrentFileName"/> in a folder beside the folder of tools builds the Riders serve:
///     <c>%LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp\calls</c> for the everyday Riders, and
///     <c>%LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcpSandbox\calls</c> for the sandbox, whose Riders are started
///     with <see cref="SwappableTools.FolderVariable"/> naming its own folder of builds. The private Rider has a
///     <c>LOCALAPPDATA</c> of its own, and the everyday folder of builds, so it writes to the everyday file.
///   </para>
///   <para>
///     A writer holds the file alone while it appends a line: another writer's open fails with a sharing violation, and
///     it tries again until <see cref="HowLongAnotherWriterMayHoldIt"/>. A reader may read it meanwhile. Once the
///     file passes <see cref="MostBytes"/>, the writer holding it renames it <see cref="PreviousFileName"/>, replacing
///     the one before, so the records take at most twice that.
///   </para>
/// </remarks>
static class ToolCallRecordFile
{
   /// <summary>The records being appended to. The development tools' <c>ToolCallRecordFile</c> reads it by this name.</summary>
   const string CurrentFileName = "calls.jsonl";

   /// <summary>The records before <see cref="CurrentFileName"/>'s, by the name the development tools read them by.</summary>
   const string PreviousFileName = "calls.1.jsonl";

   /// <summary>How large the file may grow before it becomes <see cref="PreviousFileName"/>: about 30,000 records.</summary>
   const long MostBytes = 10 * 1024 * 1024;

   /// <summary>How long a writer waits for others to append their lines: each holds the file for a line's write.</summary>
   static readonly TimeSpan HowLongAnotherWriterMayHoldIt = TimeSpan.FromSeconds(1);

   /// <summary>The HResult of the <see cref="IOException"/> for Windows' <c>ERROR_SHARING_VIOLATION</c>.</summary>
   const int SharingViolation = unchecked((int)0x80070020);

   static readonly string Folder = Path.Combine(new DirectoryInfo(FolderOfToolsBuilds).Parent.FullName, "calls");

   static string Current => Path.Combine(Folder, CurrentFileName);
   static string Previous => Path.Combine(Folder, PreviousFileName);

   /// <remarks>
   ///   refactor: the host's <see cref="SwappableTools"/> constructor makes the same choice of the first folder it looks
   ///   in. A property of the host's, such as <c>SwappableTools.FirstFolder</c>, should make it once for both, at the
   ///   next change to the host, which needs a Rider restart.
   /// </remarks>
   static string FolderOfToolsBuilds =>
      Environment.GetEnvironmentVariable(SwappableTools.FolderVariable) is { Length: > 0 } named ? named : SwappableTools.DevelopmentFolder;

   /// <summary>Appends <paramref name="record"/>, a line of JSON, as a line of its own.</summary>
   public static void Append(string record)
   {
      Directory.CreateDirectory(Folder);
      var line = Encoding.UTF8.GetBytes(record + "\n");
      using var file = HeldAlone();
      file.Seek(0, SeekOrigin.End);
      file.Write(line, 0, line.Length);
      if(file.Length > MostBytes)
         MakeItThePrevious();
   }

   /// <summary>
   ///   The file, open for writing, which no other writer can open until it is closed. Readers can, and renaming it is
   ///   allowed, which only a writer holding it does.
   /// </summary>
   static FileStream HeldAlone()
   {
      var waiting = Stopwatch.StartNew();
      while(true)
      {
         try
         {
            return new FileStream(Current, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read | FileShare.Delete);
         }
         catch(IOException exception) when(exception.HResult == SharingViolation && waiting.Elapsed < HowLongAnotherWriterMayHoldIt)
         {
            Thread.Sleep(1);
         }
      }
   }

   /// <summary>Renames the current file, which the caller holds, to <see cref="PreviousFileName"/>: the next line starts a new one.</summary>
   static void MakeItThePrevious()
   {
      File.Delete(Previous);
      File.Move(Current, Previous);
   }
}
