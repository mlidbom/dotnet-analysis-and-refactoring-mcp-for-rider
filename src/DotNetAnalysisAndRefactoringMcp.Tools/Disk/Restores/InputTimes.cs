#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DotNetAnalysisAndRefactoringMcp.Disk.Restores;

/// <summary>
///   Disk times of the solution's <see cref="ProjectInputs"/> at one check. Before this tools build's first
///   call a restore may already have run since Rider opened the solution. Include anything written since
///   this backend started in that first check.
/// </summary>
sealed class InputTimes(SolutionInputs inputs)
{
   static readonly DateTime BackendStarted = StartTime();

   public SolutionInputs Inputs { get; } = inputs;
   readonly DateTime[] _times = ReadTimes(inputs.Paths);

   public bool SameAs(InputTimes? before) => before != null && Inputs == before.Inputs && _times.SequenceEqual(before._times);

   public bool Changed(string path, InputTimes? since) =>
      since?.Inputs.IndexOf(path) is {} index ? TimeOf(path) != since._times[index] : TimeOf(path) > BackendStarted;

   /// <summary>
   ///   Rider's restore marks record only the newest output. A deletion or replacing an output with
   ///   an older copy can leave that time unchanged. In those cases the marks tell us nothing.
   /// </summary>
   public bool RestoreAdvanced(string[] files, InputTimes? before) =>
      before == null || files.Max(TimeOf) > files.Max(before.TimeOf);

   DateTime TimeOf(string path) => Inputs.IndexOf(path) is {} index ? _times[index] : DateTime.MinValue;

   static DateTime StartTime()
   {
      using var backend = Process.GetCurrentProcess();
      return backend.StartTime.ToUniversalTime();
   }

   /// <summary>Outside the read lock, with only disk work on the pool.</summary>
   static DateTime[] ReadTimes(string[] paths)
   {
      var times = new DateTime[paths.Length];
      if(paths.Length < 64)
         for(var index = 0; index < paths.Length; index++) Read(index);
      else
         Parallel.For(0, paths.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, Read);
      return times;

      void Read(int index) => times[index] = File.GetLastWriteTimeUtc(paths[index]);
   }
}
