using System;
using System.Threading;
using System.Threading.Tasks;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>A wait for a task to end that gives up after a time, and leaves no timer running once it has its answer.</summary>
static class TaskEnding
{
   /// <summary>
   ///   Whether <paramref name="task"/> ends within <paramref name="within"/>, waited for no longer, and not at all when it
   ///   has ended already or no time is left. The task goes on either way, and what it throws is the caller's to observe.
   /// </summary>
   /// <remarks>
   ///   The timer of the wait is cancelled as soon as it has its answer: a <see cref="Task.Delay(TimeSpan)"/> left to run
   ///   holds a timer until it fires (code analysis rule CA2027).
   /// </remarks>
   public static async Task<bool> EndsWithin(this Task task, TimeSpan within)
   {
      if(task.IsCompleted || within <= TimeSpan.Zero)
         return task.IsCompleted;

      using var timer = new CancellationTokenSource();
      var ended = await Task.WhenAny(task, Task.Delay(within, timer.Token)).ConfigureAwait(false) == task;
      timer.Cancel();
      return ended;
   }
}
