using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Vanara.PInvoke;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>
///   A turn at running sandbox Riders on this machine: one process holds it at a time, and every other process that
///   takes it waits until it ends. A run of the specifications holds it from its build to its last sandbox's exit, the
///   development tools' commands that start, stop or install a sandbox hold it while they run, and a
///   <see cref="SandboxExperiment"/> from <c>sandbox start</c> to <c>sandbox stop</c>. The .NET Terminal Symbol Linker's
///   specifications take the same turn, through <see cref="TheFile"/>.
/// </summary>
/// <remarks>
///   <para>
///     A run of the specifications starts one or two full Riders, gigabytes and several cores each. Several suites at
///     once, beside Magnus's own IDEs, froze his machine (2026-11-17). Two runs of these specifications at once also broke
///     each other, as they share one sandbox: the second one's setup closed the first one's sandbox.
///   </para>
///   <para>
///     A turn is <see cref="TheFile"/> held open for writing, which other processes may then only read. In it is a
///     <see cref="SandboxTurnHolder"/>'s line saying who holds it, for the messages of those who wait. The operating
///     system closes the file when its process dies, so a run that crashed or was killed ends its turn. Any thread may
///     close it, which an xUnit fixture needs: it may be disposed on another thread than the one that constructed it. A
///     system mutex, such as Compze's <c>IMutex</c>, can only be released by the thread that took it.
///   </para>
///   <para>
///     urgent: (Magnus, 2026-11-18) Revisit whether this should be rewritten around a new Compze abstraction.
///     compze-agent-rep proposed <c>IProcessLock</c> for Compze.Threading.Interprocess: a lock held by its holder rather
///     than a thread, released by the operating system when its process dies, over a file held open for writing, as
///     this turn is. If Compze gets it, take it here, and have the symbol linker's session move to it at the same time: both
///     suites take this one turn. It would need to be passed to another process, as <see cref="PassTo"/> does.
///   </para>
/// </remarks>
public sealed class SandboxTurn : IDisposable
{
   /// <summary>
   ///   How long a process waits for the turn before it gives up, beyond the time by which a holder said it lets go. A
   ///   run of the specifications takes about 4 to 11 minutes, but several may be waiting, or one may hang until its own
   ///   timeouts give up.
   /// </summary>
   static readonly TimeSpan HowLongToWait = TimeSpan.FromMinutes(20);

   static readonly TimeSpan HowOftenToTry = TimeSpan.FromMilliseconds(500);

   /// <summary>The HRESULT of an <see cref="IOException"/> for a file that another handle has open in a way that excludes ours.</summary>
   const int SharingViolation = unchecked((int)0x80070020);

   readonly FileStream _heldOpen;
   readonly SandboxTurnHolder _holder;

   SandboxTurn(FileStream heldOpen, SandboxTurnHolder holder)
   {
      _heldOpen = heldOpen;
      _holder = holder;
   }

   /// <summary>
   ///   The file that a holder of the turn keeps open for writing and shares only for reading: every suite that takes
   ///   the turn opens this path so.
   /// </summary>
   public static string TheFile { get; } =
      Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SandboxRiders", "turn.lock");

   /// <summary>
   ///   Waits until no other process holds the turn, then takes it for <paramref name="whatItIsFor"/>, which the
   ///   processes that wait meanwhile name in their messages; with <paramref name="forHowLongAtMost"/>, if it knows how
   ///   long it holds the turn at the most, from when it takes it: its <see cref="Until"/>.
   /// </summary>
   /// <remarks>
   ///   It says on the error stream whenever another holder keeps it waiting. It gives up <see cref="HowLongToWait"/>
   ///   after it began to wait, or after the time by which a holder it waited for said it lets go, whichever is later.
   /// </remarks>
   public static SandboxTurn Take(string whatItIsFor, TimeSpan? forHowLongAtMost = null)
   {
      Directory.CreateDirectory(Path.GetDirectoryName(TheFile)!);
      var givingUp = DateTime.Now + HowLongToWait;
      var holderWaitedFor = "";
      SandboxTurn? turn;
      while((turn = TryToTake(whatItIsFor, forHowLongAtMost)) is null)
      {
         var holder = HoldersLine();
         if(holder != holderWaitedFor)
         {
            holderWaitedFor = holder;
            Console.Error.WriteLine($"Waiting for the sandbox turn, which {Described(holder)} holds.");
         }

         if(SandboxTurnHolder.FromLine(holder)?.Until is {} holdersEnd) givingUp = Later(givingUp, holdersEnd + HowLongToWait);
         if(DateTime.Now > givingUp)
            throw new TimeoutException($"Gave up at {givingUp:HH:mm} waiting for the sandbox turn ({TheFile}), which {Described(holder)} holds.");
         Thread.Sleep(HowOftenToTry);
      }

      return turn;

      static DateTime Later(DateTime one, DateTime other) => one > other ? one : other;
   }

   /// <summary>Who holds the turn now, as its holder wrote it in <see cref="TheFile"/>, or null while nobody holds it.</summary>
   public static string? WhoHoldsIt() => IsHeld() ? Described(HoldersLine()) : null;

   /// <summary>The holder of the turn now, or null while nobody holds it, or for a moment, while a holder writes its line.</summary>
   public static SandboxTurnHolder? Holder() => WhoHoldsIt() is {} line ? SandboxTurnHolder.FromLine(line) : null;

   /// <summary>
   ///   Passes the turn to <paramref name="keeper"/>, another process, which holds it from then on until it exits, and
   ///   names it in <see cref="TheFile"/> as the holder. This process may then dispose of the turn, or exit, and the turn
   ///   goes on. Returns the holder it named.
   /// </summary>
   /// <remarks>
   ///   The file's handle is duplicated into <paramref name="keeper"/>, which needn't know of it: the operating system
   ///   closes it when the keeper exits, as it closes this process's own. So the turn is held throughout, with no moment
   ///   between the two holders in which a third process could take it.
   /// </remarks>
   public SandboxTurnHolder PassTo(Process keeper)
   {
      if(!Kernel32.DuplicateHandle(Kernel32.GetCurrentProcess(), _heldOpen.SafeFileHandle.DangerousGetHandle(), keeper.Handle, out _, 0, false, Kernel32.DUPLICATE_HANDLE_OPTIONS.DUPLICATE_SAME_ACCESS))
         throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Could not pass the sandbox turn to process {keeper.Id}.");
      var keepersTurn = _holder with { ProcessId = keeper.Id };
      Write(_heldOpen, keepersTurn);
      return keepersTurn;
   }

   /// <summary>Ends the turn, unless it was passed to another process: a process waiting for it takes it at its next try.</summary>
   public void Dispose() => _heldOpen.Dispose();

   /// <summary>The time by which this turn lets go at the latest, if it was taken for a known length of time.</summary>
   public DateTime? Until => _holder.Until;

   static SandboxTurn? TryToTake(string whatItIsFor, TimeSpan? forHowLongAtMost)
   {
      FileStream file;
      try
      {
         file = new FileStream(TheFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
      }
      catch(IOException exception) when(exception.HResult == SharingViolation)
      {
         return null;
      }

      var now = DateTime.Now;
      var holder = new SandboxTurnHolder(whatItIsFor, Environment.ProcessId, now, now + forHowLongAtMost);
      Write(file, holder);
      return new SandboxTurn(file, holder);
   }

   static void Write(FileStream file, SandboxTurnHolder holder)
   {
      file.SetLength(0);
      file.Write(Encoding.UTF8.GetBytes(holder.Line));
      file.Flush();
   }

   /// <summary>
   ///   Whether a holder has <see cref="TheFile"/> open for writing: opening it to read, sharing it only for reading, fails
   ///   then. A process that takes the turn meanwhile fails to, and takes it at its next try.
   /// </summary>
   static bool IsHeld()
   {
      if(!File.Exists(TheFile)) return false;
      try
      {
         using var _ = new FileStream(TheFile, FileMode.Open, FileAccess.Read, FileShare.Read);
         return false;
      }
      catch(IOException exception) when(exception.HResult == SharingViolation)
      {
         return true;
      }
   }

   /// <summary>The line in <see cref="TheFile"/>: who holds the turn, if anyone does.</summary>
   static string HoldersLine()
   {
      using var reader = new StreamReader(new FileStream(TheFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
      return reader.ReadToEnd();
   }

   static string Described(string holdersLine) => holdersLine.Length > 0 ? holdersLine : "a process that hasn't yet written who it is";
}
