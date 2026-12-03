namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>What a <see cref="FileSave.Look"/> at a file on disk found of Rider's save of an edit to it.</summary>
enum FileSaveState
{
   /// <summary>The file holds the edit's text, and Rider's frontend has let go of it.</summary>
   Done,

   /// <summary>
   ///   Rider's frontend is writing the file: its <see cref="SafeWrite"/> is under way, or the file is empty, as the
   ///   frontend leaves it until it has written the text.
   /// </summary>
   Writing,

   /// <summary>The file still holds the text it held when the save began: the frontend hasn't written the edit yet.</summary>
   NotBegun,

   /// <summary>The file holds another text than the edit's or the one before it.</summary>
   AnotherText
}
