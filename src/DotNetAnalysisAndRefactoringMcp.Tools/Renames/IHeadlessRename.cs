#nullable enable
namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   One of Rider's renames, run with no dialog, in the steps <c>rename_symbol</c> takes it through: find what to
///   rename, rename the code in a PSI transaction, read the conflicts inside it, and, once it is committed, rename the
///   files named after what was renamed. Rider renames a namespace by a workflow of its own
///   (<see cref="HeadlessNamespaceRename"/>), and everything else by its Rename (<see cref="HeadlessRenameWorkflow"/>).
/// </summary>
interface IHeadlessRename
{
   /// <summary>Finds what the rename renames and the usages it rewrites, before <see cref="RenameTheCode"/>.</summary>
   void FindTheRenames();

   /// <summary>Whether <see cref="FindTheRenames"/> found nothing to rename.</summary>
   bool FoundNothingToRename { get; }

   /// <summary>
   ///   Rewrites the declarations and the usages, in the PSI transaction the caller opened. Whether ReSharper's
   ///   refactoring reports that it succeeded.
   /// </summary>
   bool RenameTheCode();

   /// <summary>The conflicts <see cref="RenameTheCode"/> found, read now: inside its transaction, before a rollback.</summary>
   RenameConflicts ReadTheConflicts();

   /// <summary>Renames the files named after what was renamed, once the transaction is committed. What became of them.</summary>
   FilesNamedAfterTheRenamedTypes RenameTheFiles();
}
