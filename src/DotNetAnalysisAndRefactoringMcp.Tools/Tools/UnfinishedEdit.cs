using System;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   The end of an <see cref="EditCall"/> before its edit ended: one Rider hadn't begun, which was cancelled and never
///   begins (<see cref="EditCall.CancelledBeforeItBegan"/>), or one Rider was still applying, which may still land
///   (<see cref="EditCall.StillBeingApplied"/>). Its message is the answer, which says which.
/// </summary>
/// <remarks>
///   Answered as an error whose <c>_meta</c> says which, by <see cref="EditCall.UnfinishedKey"/>: the standalone primary
///   reads it, and ends its private Rider when the edit is still being applied.
/// </remarks>
sealed class UnfinishedEdit(string how, string answer) : Exception(answer)
{
   /// <summary>The <c>_meta</c> of the answer: <see cref="EditCall.UnfinishedKey"/>, and how the edit was left unfinished.</summary>
   public JObject Meta => new() { [EditCall.UnfinishedKey] = how };
}
