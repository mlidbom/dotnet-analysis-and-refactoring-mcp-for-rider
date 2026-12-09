using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;
using Vanara.PInvoke;
using static Vanara.PInvoke.User32;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Desktops;

/// <summary>
///   A desktop of Windows' that nobody sees, beside the one Magnus works on, for a <see cref="Riders.SandboxRider"/>: the
///   windows of what is started on it, and of all that starts, show there, so that they neither cover his nor take the
///   foreground from them.
/// </summary>
/// <remarks>
///   <para>
///     Not one of Windows' virtual desktops, which are all on the one Magnus sees, but a desktop of the window station
///     beside it, known by its name, which is gone once no process runs on it and none holds it open: a keeper holds it
///     until the machine restarts (<see cref="HeldUntilTheMachineRestarts"/>). Windows gives a process the desktop of the
///     one that started it, unless it is told another, which <see cref="ProcessStartInfo"/> can't.
///   </para>
///   <para>
///     Magnus, 2026-11-26, after Cloyd's specifications had moved the windows they open to such a desktop: "could your
///     tests do that or something similar with the rider instance that they open?" Until then the sandbox's windows went
///     to the virtual desktop of the Rider the plugin is developed in, small, on its other monitor: in his sight, and each
///     new one took the foreground.
///   </para>
/// </remarks>
sealed class HiddenDesktop : IDisposable
{
   readonly SafeHDESK _desktop;

   HiddenDesktop(string name, SafeHDESK desktop)
   {
      Name = name;
      _desktop = desktop;
   }

   /// <summary>
   ///   The desktop named <paramref name="name"/>, created unless it exists, and held open until the machine restarts by
   ///   a keeper that runs on it (<see cref="HoldUntilTheMachineRestarts"/>).
   /// </summary>
   public static HiddenDesktop HeldUntilTheMachineRestarts(string name)
   {
      var desktop = Named(name);
      desktop.HoldUntilTheMachineRestarts();
      return desktop;
   }

   /// <summary>The desktop named <paramref name="name"/>, created unless it exists.</summary>
   static HiddenDesktop Named(string name)
   {
      var desktop = OpenDesktop(name, 0, false, ACCESS_MASK.GENERIC_ALL);
      if(desktop.IsInvalid) desktop = CreateDesktop(name, 0, ACCESS_MASK.GENERIC_ALL, null);
      if(desktop.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Could not create the desktop {name}.");
      return new HiddenDesktop(name, desktop);
   }

   /// <summary>
   ///   Starts a keeper on it unless one runs: a Windows PowerShell that holds a mutex named after the desktop and sleeps
   ///   until the machine restarts, so that Windows destroys the desktop only then. Returns once the keeper holds its mutex.
   /// </summary>
   /// <remarks>
   ///   <para>
   ///     Each desktop Windows creates leaks objects of DirectComposition's, which the Desktop Window Manager goes on
   ///     composing every frame until the machine restarts: 2 kernel <c>Composition</c> objects and 6 visuals. Opening a
   ///     desktop that exists leaks nothing. Windows destroys a desktop once no process runs on it and none holds it open,
   ///     so until 2026-12-09 every start of a sandbox Rider created its desktop again: once or twice a run of the
   ///     specifications. Created by the tooling's runs, 5,000 of them had slowed every frame of Magnus's screen from 9.6
   ///     to 13.0 ms (topic 1831255fa7a948ff955bf723b527eb28). <c>count-the-composition-objects.ps1</c> of the machine
   ///     stall recorder counts them.
   ///   </para>
   ///   <para>
   ///     A process of its own, as none of the development tools' processes, nor the specifications', outlives the sandbox
   ///     Rider it starts. Windows PowerShell, which every Windows has, so that the specifications can start it as well as
   ///     the development tools, with nothing built for it. On the desktop, so that the keeper's running is what holds it.
   ///   </para>
   /// </remarks>
   void HoldUntilTheMachineRestarts()
   {
      var keepersMutex = $@"Local\Royder.KeeperOfTheDesktop.{Name}";
      if(KeeperRuns()) return;

      using var keeper = Start(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                         ["-NoProfile", "-NonInteractive", "-Command",
                          $"$first = $false; $held = [Threading.Mutex]::new($true, '{keepersMutex}', [ref]$first); if ($first) {{ [Threading.Thread]::Sleep(-1) }}"]);
      var starting = Stopwatch.StartNew();
      while(!KeeperRuns())
      {
         if(keeper.HasExited && !KeeperRuns()) throw new InvalidOperationException($"The keeper of the desktop {Name} exited with {keeper.ExitCode} as it started.");
         if(starting.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException($"The keeper of the desktop {Name} didn't take its mutex within 30 s.");
         Thread.Sleep(100);
      }

      bool KeeperRuns()
      {
         if(!Mutex.TryOpenExisting(keepersMutex, out var mutex)) return false;
         mutex.Dispose();
         return true;
      }
   }

   /// <summary>Its name in Windows' window station, which is the name of the sandbox it is for.</summary>
   public string Name { get; }

   /// <summary>
   ///   Starts <paramref name="program"/> on it, with <paramref name="arguments"/>, as a <see cref="DetachedProcess"/>.
   /// </summary>
   public Process Start(string program, IEnumerable<string> arguments) => DetachedProcess.Start(program, arguments, desktop: $@"WinSta0\{Name}");

   /// <summary>
   ///   Runs <paramref name="work"/> on a thread of its own on this desktop, where it can list the desktop's windows,
   ///   read them and post messages to them: Windows lets a thread do so only on its own desktop.
   /// </summary>
   public T Run<T>(Func<T> work)
   {
      var outcome = new TaskCompletionSource<T>();
      var thread = new Thread(() =>
      {
         try
         {
            if(!SetThreadDesktop(_desktop)) throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Could not put a thread on the desktop {Name}.");
            outcome.SetResult(work());
         }
#pragma warning disable CA1031 //review: the entry point of the thread on the desktop: its failure is handed to the calling thread, which rethrows it below.
         catch(Exception exception)
         {
            outcome.SetException(exception);
         }
#pragma warning restore CA1031
      });
      thread.Start();
      thread.Join();
      return outcome.Task.GetAwaiter().GetResult();
   }

   /// <summary>Lets go of this process's handle of it, which its keeper holds open.</summary>
   public void Dispose() => _desktop.Dispose();
}
