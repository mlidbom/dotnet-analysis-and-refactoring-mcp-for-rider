using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Royder.Primary.Worktrees;

namespace Royder.Primary.Specifications.Harness;

/// <summary>Warnings the primary logged while opening, maintaining and closing its worktrees.</summary>
sealed class WorktreeWarnings : ILogger<ManagedWorktrees>
{
   readonly ConcurrentQueue<string> _messages = new();
   public string[] Messages => [.._messages];

   public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
   public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

   public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
   {
      if(IsEnabled(logLevel)) _messages.Enqueue(formatter(state, exception));
   }
}
