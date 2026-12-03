using Compze.Threading.ResourceAccess;
using Newtonsoft.Json.Linq;

namespace Royder.Primary.Transport;

/// <summary>
///   How the edits ended whose calls the primary answered by its deadline while Rider was still applying them: each told
///   once, in the next answer for its worktree, whatever tool that answer is of.
/// </summary>
/// <remarks>
///   The deadline's answer to such an edit says it may still land, and where. What became of it, landed, cancelled with
///   the private Rider, or still being applied in an ordinary Rider, Rider says later, when no call waits for it.
/// </remarks>
sealed class LateEditOutcomes
{
   readonly IThreadShared<Dictionary<string, List<string>>> _untold = IThreadShared.New(new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase));

   /// <summary>Keeps <paramref name="outcome"/>, of an edit in the worktree at <paramref name="workTree"/>, for its next answer.</summary>
   public void Record(string workTree, string outcome) =>
      _untold.Locked(it =>
      {
         if(!it.TryGetValue(workTree, out var outcomes)) it[workTree] = outcomes = [];
         outcomes.Add(outcome);
      });

   /// <summary>
   ///   <paramref name="answer"/>, a <c>tools/call</c>'s, with the outcomes not yet told of edits in the worktree at
   ///   <paramref name="workTree"/>, each as a text block of its own after the answer's: an answer in the JSON form stays
   ///   one JSON text.
   /// </summary>
   public JObject AddedTo(JObject answer, string workTree)
   {
      if(answer.SelectToken("result.content") is not JArray content) return answer;
      foreach(var outcome in _untold.Locked(it => it.Remove(workTree, out var untold) ? untold : []))
         content.Add(new JObject { ["type"] = "text", ["text"] = outcome });
      return answer;
   }
}
