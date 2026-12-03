namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

/// <summary>
///   The file of <see cref="ToolCallRecord"/>s that every Rider process of one Royder appends to, one JSON line per
///   call, as the tools' <c>ToolCallRecordFile</c> writes it: the everyday Riders' and the standalone primary's private
///   Rider's, or the sandbox Riders'.
/// </summary>
/// <remarks>
///   When it grows past 10 MB, the tools rename it <see cref="PreviousFileName"/>, replacing the one before, and start
///   it anew: the records go back about 30,000 to 60,000 calls.
/// </remarks>
public sealed class ToolCallRecordFile
{
   /// <summary>The records being appended to: the tools' <c>ToolCallRecordFile.CurrentFileName</c>.</summary>
   const string CurrentFileName = "calls.jsonl";

   /// <summary>The records before the current file's: the tools' <c>ToolCallRecordFile.PreviousFileName</c>.</summary>
   const string PreviousFileName = "calls.1.jsonl";

   public ToolCallRecordFile(string folder) => Folder = folder;

   /// <summary>The folder it's in, beside the folder of tools builds its Riders serve.</summary>
   public string Folder { get; }

   /// <summary>Every record, the oldest first. A record still being written is left out.</summary>
   public IReadOnlyList<ToolCallRecord> Records() => [.. RecordsIn(PreviousFileName), .. RecordsIn(CurrentFileName)];

   /// <remarks>Opened so that the tools can go on appending to it, and rename it, while it's read.</remarks>
   IReadOnlyList<ToolCallRecord> RecordsIn(string fileName)
   {
      var path = Path.Combine(Folder, fileName);
      if(!File.Exists(path)) return [];

      using var file = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
      // A record is complete with its line feed: what follows the last one is a record being written.
      return [.. file.ReadToEnd().Split('\n').SkipLast(1).Select(ToolCallRecord.Parse)];
   }
}
