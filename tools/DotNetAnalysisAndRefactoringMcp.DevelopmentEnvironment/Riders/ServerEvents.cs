using System.Collections.Concurrent;
using Compze.Internals.SystemCE;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>The lines of an open event stream, read as they come, until it is disposed of, which closes the stream.</summary>
public sealed class ServerEvents : IDisposable
{
   static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

   readonly CancellationTokenSource _closing = new();
   readonly HttpResponseMessage _response;
   readonly BlockingCollection<string> _lines = new();
   readonly Task _reading;

   public ServerEvents(Uri address)
   {
      _response = Client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, _closing.Token).GetAwaiter().GetResult();
      _response.EnsureSuccessStatusCode();
      _reading = Task.Run(ReadTheLines);
   }

   async Task ReadTheLines()
   {
      try
      {
         using var reader = new StreamReader(await _response.Content.ReadAsStreamAsync(_closing.Token).ConfigureAwait(false));
         while(await reader.ReadLineAsync(_closing.Token).ConfigureAwait(false) is {} line) _lines.Add(line);
      }
      // Dispose cancels the read: a TaskCanceledException on .NET 11, with the aborted socket read inside (observed 2026-12-09).
      catch(OperationCanceledException) when(_closing.IsCancellationRequested) {}
   }

   /// <summary>Whether a line containing <paramref name="text"/> comes within <paramref name="timeout"/>.</summary>
   public bool Sends(string text, TimeSpan timeout)
   {
      var deadline = DateTime.UtcNow + timeout;
      while(DateTime.UtcNow < deadline)
         if(_lines.TryTake(out var line, deadline - DateTime.UtcNow) && line.ContainsOrdinal(text))
            return true;
      return false;
   }

   /// <summary>Closes the stream: cancelling the read ends the connection, and the reading with it.</summary>
   public void Dispose()
   {
      _closing.Cancel();
      _reading.GetAwaiter().GetResult();
      _response.Dispose();
      _lines.Dispose();
      _closing.Dispose();
   }
}
