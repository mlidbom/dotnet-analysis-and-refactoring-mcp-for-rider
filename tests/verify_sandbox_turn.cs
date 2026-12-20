#!/usr/bin/env dotnet
// On Windows: dotnet run --file tests/verify_sandbox_turn.cs
// Takes the real sandbox turn and hands it to a keeper. No Rider is needed.
#:property TargetFramework=net11.0-windows10.0.19041.0
#:package Microsoft.Extensions.TimeProvider.Testing@11.0.1
#:project ../tools/DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment/DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.csproj
#:include ../tools/DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment/Riders/SandboxTurnWait.cs

using System.Diagnostics;
using System.Globalization;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;
using Microsoft.Extensions.Time.Testing;

if(args is ["keep"])
{
   Console.ReadLine(); // The controller closes the pipe when the keeper should release the duplicated handle.
   return;
}

if(args is ["wait", var waiter, var record])
{
   using var held = SandboxTurn.Take("sandbox turn check, waiter " + waiter);
   await File.AppendAllLinesAsync(record, [waiter]).ConfigureAwait(false);
   return;
}

CheckPatience();
var admissions = Path.GetTempFileName();
var children = new List<Process>();
try
{
   using var turn = SandboxTurn.Take("the sandbox turn check", TimeSpan.FromMinutes(1));
   var keep = Start("keep");
   var waiters = new List<Process>();
   var messages = new Dictionary<Process, Task<string>>();
   foreach(var number in Enumerable.Range(1, 6))
   {
      var process = Start("wait", number.ToString(CultureInfo.InvariantCulture), admissions);
      waiters.Add(process);
      // The first wait message means this process already has its place. Only then start the next.
      var waiting = await process.StandardError.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
      messages[process] = process.StandardError.ReadToEndAsync();
      if(waiting?.StartsWith("Waiting for the sandbox turn at position ", StringComparison.Ordinal) != true)
         throw new InvalidOperationException($"Waiter {number} did not join the queue: {waiting}");
   }

   turn.PassTo(keep);
   turn.Dispose();
   if(SandboxTurn.Holder()?.ProcessId != keep.Id)
      throw new InvalidOperationException("The keeper did not hold the turn after the original holder released its handle.");
   foreach(var killed in new[] { waiters[0], waiters[3] })
   {
      killed.Kill();
      await killed.WaitForExitAsync().ConfigureAwait(false);
   }

   keep.StandardInput.Close();
   await Task.WhenAll(children.Select(it => it.WaitForExitAsync())).ConfigureAwait(false);
   foreach(var survivor in waiters.Except([waiters[0], waiters[3]]))
      if(survivor.ExitCode != 0) throw new InvalidOperationException(await messages[survivor].ConfigureAwait(false));

   var actual = await File.ReadAllLinesAsync(admissions).ConfigureAwait(false);
   if(!actual.SequenceEqual(["2", "3", "5", "6"]))
      throw new InvalidOperationException($"Expected 2, 3, 5, 6; acquired in order: {string.Join(", ", actual)}.");
   Console.WriteLine("PASS: six processes queued. Killed waiters 1 and 4. After the keeper exited, 2, 3, 5, 6 took the turn in order.");
}
finally
{
   foreach(var child in children)
   {
      if(!child.HasExited) child.Kill();
      await child.WaitForExitAsync().ConfigureAwait(false);
      child.Dispose();
   }
   File.Delete(admissions);
}

Process Start(params string[] arguments)
{
   var start = new ProcessStartInfo(Environment.ProcessPath!)
   {
      CreateNoWindow = true,
      UseShellExecute = false,
      RedirectStandardInput = true,
      RedirectStandardError = true
   };
   if(string.Equals(Path.GetFileNameWithoutExtension(start.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
      start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
   foreach(var argument in arguments) start.ArgumentList.Add(argument);
   var child = Process.Start(start)!;
   children.Add(child);
   return child;
}

static void CheckPatience()
{
   var start = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Local);
   var clock = new FakeTimeProvider(start.ToUniversalTime());
   var wait = new SandboxTurnWait(TimeSpan.FromMinutes(20), clock);
   var first = new SandboxTurnHolder("check run", 1, start, null).Line;
   var second = new SandboxTurnHolder("check run", 2, start.AddMinutes(15), null).Line;
   var experiment = new SandboxTurnHolder("check experiment", 3, start.AddMinutes(50), start.AddMinutes(110)).Line;
   var last = new SandboxTurnHolder("check run", 4, start.AddMinutes(115), null).Line;

   Observe(0, 3, first);
   Observe(15, 3, second);
   Observe(15, 3, second); // The holder changed without the queue moving, as the linker can do.
   Observe(1, 2, second);
   Observe(18, 2, second); // Moving forward renewed patience even with the same holder.
   Observe(1, 2, experiment);
   Observe(65, 2, experiment); // Five minutes past Until, still within patience.
   Observe(0, 2, last);
   Observe(19, 2, last);
   try
   {
      Observe(1, 2, last);
   }
   catch(TimeoutException)
   {
      Console.WriteLine("PASS: an experiment, a new holder and queue progress extend the wait. Twenty stalled minutes exhaust it.");
      return;
   }
   throw new InvalidOperationException("The waiter outlasted its 20 minutes without progress.");

   void Observe(int minutesLater, int position, string holder)
   {
      clock.Advance(TimeSpan.FromMinutes(minutesLater));
      wait.StillWaiting(position, holder);
   }
}
