using System.Globalization;
using Compze.Threading.Interprocess;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>
///   One place in the queue for <see cref="SandboxTurn"/>. A waiter keeps its numbered file open until it takes
///   the turn or stops waiting. Windows deletes the file when its handle closes, even if the process is killed.
/// </summary>
/// <remarks>
///   todo: <see cref="IProcessLock"/> serves waiters in order since Compze.Threading.Interprocess 0.32.0-alpha. Replace
///   this class with it in Royder and the .NET Terminal Symbol Linker together, as they take the same turn.
/// </remarks>
sealed class SandboxTurnWaiter : IDisposable
{
   const string Extension = ".waiter";

   readonly string _folder;
   readonly long _number;
   readonly FileStream _place;

   SandboxTurnWaiter(string folder, long number)
   {
      _folder = folder;
      _number = number;
      var path = Path.Combine(folder, number.ToString(CultureInfo.InvariantCulture) + Extension);
      _place = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
   }

   /// <summary>
   ///   Joins behind every current waiter. Only assigning the next number needs the mutex. From then on
   ///   a waiter's predecessors can only leave, so it can count them without holding the mutex. The mutex is held
   ///   only while a number is assigned, so Compze's default lock timeout applies to it.
   /// </summary>
   public static SandboxTurnWaiter Join()
   {
      var folder = Directory.CreateDirectory(SandboxTurn.TheFile + ".queue").FullName;
      using var assigningNumbers = IMutex.NewGlobal("SandboxRiders.SandboxTurnWaiter.Join");
      using var held = assigningNumbers.TakeLock();
      return new SandboxTurnWaiter(folder, NumbersIn(folder).DefaultIfEmpty().Max() + 1);
   }

   /// <summary>This waiter's place in line: 1 when no waiter that joined before it still waits.</summary>
   public int Position => NumbersIn(_folder).Count(it => it < _number) + 1;

   public void Dispose() => _place.Dispose();

   static IEnumerable<long> NumbersIn(string folder) =>
      Directory.EnumerateFiles(folder, "*" + Extension)
               .Select(it => long.Parse(Path.GetFileNameWithoutExtension(it), CultureInfo.InvariantCulture));
}
