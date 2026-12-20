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
sealed class LateEditOutcomes(PrimarySettings settings)
{
   const int InlineLength = 1500;
   readonly IThreadShared<Dictionary<string, List<string>>> _untold = IThreadShared.New(new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase));

   /// <summary>
   ///   A single edit can list hundreds of files. A batch can have another rename after that list, including
   ///   the arguments to retry it. Keep a long batch whole where the caller can read it without crowding out
   ///   the next answer.
   /// </summary>
   public string ForNextAnswer(ReceivedToolCall call, string text)
   {
      if(text.Length <= InlineLength) return text;
      if(call.Tool != "rename_symbol" || call.Arguments["renames"] is not JArray) return text[..InlineLength] + " …";

      try
      {
         var folder = Directory.CreateDirectory(settings.LateRenamesFolder);
         var file = Path.Combine(folder.FullName, $"{Guid.NewGuid():N}.txt");
         File.WriteAllText(file, text);
         return $"Read the full batch answer, including any items to send again, in\n{file}";
      }
      catch(Exception error) when(error is IOException or UnauthorizedAccessException)
      {
         return $"Royder could not save the batch answer ({error.Message}). Here it is in full.\n{text}";
      }
   }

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
