using System.Diagnostics;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

/// <summary>A command line program the tools run to completion, such as <c>dotnet build</c> or Gradle.</summary>
public static class ExternalCommand
{
   /// <summary>
   ///   Runs <paramref name="program"/> and waits for it, echoing its output. A nonzero exit code is a failure of the
   ///   tool that ran it, so it throws, with the last lines of the output in the message.
   /// </summary>
   /// <remarks>
   ///   The message carries the output because a specification run shows the exception and not the output: when the
   ///   plugin's build failed in one, it said only that <c>dotnet build</c> exited with 1, and not the compiler's error.
   /// </remarks>
   public static void Run(string program, IReadOnlyList<string> arguments, string workingFolder, IReadOnlyDictionary<string, string>? environment = null)
   {
      var startInformation = StartInformation(program, arguments, workingFolder);
      startInformation.RedirectStandardOutput = true;
      foreach(var (name, value) in environment ?? new Dictionary<string, string>()) startInformation.Environment[name] = value;

      var lastLines = new Queue<string>();
      using var process = Started(startInformation);
      process.OutputDataReceived += (_, line) => Echo(line.Data);
      process.BeginOutputReadLine();
      process.WaitForExit();
      if(process.ExitCode != 0)
         throw new InvalidOperationException($"{program} {string.Join(' ', arguments)} failed with exit code {process.ExitCode}. "
                                           + $"The last lines of its output:\n{string.Join('\n', lastLines)}");

      void Echo(string? line)
      {
         if(line == null) return;
         Console.WriteLine(line);
         lastLines.Enqueue(line);
         if(lastLines.Count > LastLinesInAFailure) lastLines.Dequeue();
      }
   }

   /// <summary>How many of the last lines of a failed command's output <see cref="Run"/> puts in its exception's message.</summary>
   const int LastLinesInAFailure = 30;

   /// <summary>
   ///   Runs <paramref name="program"/>, waits for it, and returns what it wrote to its output, such as the commit that
   ///   <c>git rev-parse</c> names. Its errors are echoed. A nonzero exit code is a failure of the tool that ran it, so it
   ///   throws.
   /// </summary>
   public static string Output(string program, IReadOnlyList<string> arguments, string workingFolder)
   {
      var startInformation = StartInformation(program, arguments, workingFolder);
      startInformation.RedirectStandardOutput = true;

      using var process = Started(startInformation);
      var output = process.StandardOutput.ReadToEnd();
      process.WaitForExit();
      ThrowIfItFailed(process, program, arguments);
      return output;
   }

   static ProcessStartInfo StartInformation(string program, IReadOnlyList<string> arguments, string workingFolder)
   {
      var startInformation = new ProcessStartInfo(program) { WorkingDirectory = workingFolder, UseShellExecute = false };
      foreach(var argument in arguments) startInformation.ArgumentList.Add(argument);
      return startInformation;
   }

   static Process Started(ProcessStartInfo startInformation) =>
      Process.Start(startInformation) ?? throw new InvalidOperationException($"Could not start {startInformation.FileName}.");

   static void ThrowIfItFailed(Process process, string program, IReadOnlyList<string> arguments)
   {
      if(process.ExitCode != 0)
         throw new InvalidOperationException($"{program} {string.Join(' ', arguments)} failed with exit code {process.ExitCode}.");
   }
}
