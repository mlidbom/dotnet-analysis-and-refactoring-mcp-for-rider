// On Windows: dotnet run --file tests/verify_sandbox_turn.cs
// Takes the real sandbox turn and hands it to a keeper. No Rider is needed.
#:property TargetFramework=net11.0-windows10.0.19041.0
#:project ../tools/DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment/DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.csproj

using System.Diagnostics;
using System.Reflection;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

if(args is ["keep"])
{
   Console.ReadLine(); // The controller closes the pipe when the keeper should release the duplicated handle.
   return;
}

if(args is ["wait", var waiter, var record])
{
   using var held = SandboxTurn.Take("sandbox turn check, waiter " + waiter);
   File.AppendAllLines(record, [waiter]);
   return;
}

var admissions = Path.GetTempFileName();
var children = new List<Process>();
try
{
   using var turn = SandboxTurn.Take("the sandbox turn check", TimeSpan.FromMinutes(1));
   var keep = Start("keep");
   var waiters = new List<Process>();
   foreach(var number in Enumerable.Range(1, 6))
   {
      var process = Start("wait", number.ToString(), admissions);
      waiters.Add(process);
      // The first wait message means this process already has its place. Only then start the next.
      var waiting = await process.StandardError.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
      if(waiting?.StartsWith("Waiting for the sandbox turn at position ") != true)
         throw new InvalidOperationException($"Waiter {number} did not join the queue: {waiting}");
   }

   turn.PassTo(keep);
   turn.Dispose();
   if(SandboxTurn.Holder()?.ProcessId != keep.Id)
      throw new InvalidOperationException("The keeper did not hold the turn after the original holder released its handle.");
   foreach(var killed in new[] { waiters[0], waiters[3] })
   {
      killed.Kill();
      await killed.WaitForExitAsync();
   }

   keep.StandardInput.Close();
   await Task.WhenAll(children.Select(it => it.WaitForExitAsync())).WaitAsync(TimeSpan.FromMinutes(20));
   foreach(var survivor in waiters.Except([waiters[0], waiters[3]]))
      if(survivor.ExitCode != 0) throw new InvalidOperationException(await survivor.StandardError.ReadToEndAsync());

   var actual = File.ReadAllLines(admissions);
   if(!actual.SequenceEqual(["2", "3", "5", "6"]))
      throw new InvalidOperationException($"Expected 2, 3, 5, 6; acquired in order: {string.Join(", ", actual)}.");
   Console.WriteLine("PASS: six processes queued. Killed waiters 1 and 4. After the keeper exited, 2, 3, 5, 6 took the turn in order.");
}
finally
{
   foreach(var child in children)
   {
      if(!child.HasExited) child.Kill();
      child.WaitForExit();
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
      start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
   foreach(var argument in arguments) start.ArgumentList.Add(argument);
   var child = Process.Start(start)!;
   children.Add(child);
   return child;
}
