using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>A stand-in's next call of a tool. Its arrival and the release of its answer can happen in either order.</summary>
sealed class HeldToolCall
{
   readonly TaskCompletionSource _received = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource<JObject?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

   public Task Received => _received.Task;

   public bool TryReceive() => _received.TrySetResult();

   /// <summary>Its answer, once released: null when its connection is to be cut instead.</summary>
   public Task<JObject?> ReleasedAnswer => _answer.Task;

   public void Answer(JObject answer) => _answer.SetResult(answer);
   public void Cut() => _answer.SetResult(null);
   public void AnswerIfStillHeld(JObject answer) => _answer.TrySetResult(answer);
}
