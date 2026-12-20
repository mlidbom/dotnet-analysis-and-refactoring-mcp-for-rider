namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   A file still missing the edit after recovery, and why the write failed or how the file differs.
/// </summary>
sealed class DocumentNotSaved(string file, string reason)
{
   public string File { get; } = file;

   public string Reason { get; } = reason;
}
