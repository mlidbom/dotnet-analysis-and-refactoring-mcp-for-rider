using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Compze.Threading;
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
///     urgent: (Magnus, 2026-11-18) Move both suites to Compze.Threading.Interprocess's <c>IProcessLock</c> once it
///     serves waiters in order. Preserve the experiment's uninterrupted hold through <see cref="PassTo"/> or by
///     having its keeper take the turn itself.
///   </para>
/// </remarks>
public sealed class SandboxTurn : IDisposable
{
   /// <summary>
   ///   How long a waiter tolerates the same holder and queue position, beyond any end time the holder announced.
   /// </summary>
   static readonly LockTimeout Patience = LockTimeout.Minutes(20);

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
   ///   Only the first <see cref="SandboxTurnWaiter"/> tries the turn file. Each waiter reports its position and
   ///   the holder on the error stream when either changes, and waits for progress again.
   /// </remarks>
   public static SandboxTurn Take(string whatItIsFor, TimeSpan? forHowLongAtMost = null)
   {
      using var waiter = SandboxTurnWaiter.Join(Patience);
      (int Position, string? Holder)? lastSeen = null;
      var givingUp = DateTime.MinValue;
      while(true)
      {
         var position = waiter.Position;
         if(position == 1 && TryToTake(whatItIsFor, forHowLongAtMost) is {} turn) return turn;

         var holder = WhoHoldsIt();
         var now = DateTime.Now;
         if(lastSeen != (position, holder))
         {
            lastSeen = (position, holder);
            var until = holder is null ? null : SandboxTurnHolder.FromLine(holder)?.Until;
            givingUp = (until > now ? until.Value : now) + Patience;
            Console.Error.WriteLine($"Waiting for the sandbox turn at position {position}. {DescribeHolder(holder)}");
         }

         if(now >= givingUp)
            throw new TimeoutException($"Gave up at {givingUp:HH:mm} waiting for the sandbox turn ({TheFile}) at position {position}. {DescribeHolder(holder)}");
         Thread.Sleep(HowOftenToTry);
      }

      static string DescribeHolder(string? holder) => holder is null ? "Nobody holds it." : $"Held by {holder}.";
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
