#nullable enable
using System.Collections.Generic;
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   The files a rename would change, predicted from what its search found, without running it: what a preview of a
///   namespace's rename lists (<see cref="HeadlessNamespaceRename"/>), where running it and rolling it back would harm
///   ReSharper's caches.
/// </summary>
sealed class PredictedFiles
{
   public PredictedFiles(IReadOnlyList<IPsiSourceFile> files, string whatTheyArePredictedFrom)
   {
      Files = files;
      WhatTheyArePredictedFrom = whatTheyArePredictedFrom;
   }

   public IReadOnlyList<IPsiSourceFile> Files { get; }

   /// <summary>The line of the answer that says what the files are predicted from, and that the rename didn't run.</summary>
   public string WhatTheyArePredictedFrom { get; }
}
