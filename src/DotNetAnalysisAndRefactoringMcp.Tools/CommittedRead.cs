using System;
using System.Threading.Tasks;
using JetBrains.Application;
using JetBrains.Application.Threading;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>Interruptible reads on Rider's JetPool after it commits outstanding changes to its documents.</summary>
sealed class CommittedRead(ISolution solution, Lifetime lifetime)
{
   readonly IShellLocks _locks = solution.Locks;
   readonly Lifetime _lifetime = lifetime;

   public IReadConstraint Constraint { get; } = solution.GetPsiServices().Files.AllDocumentsAreCommittedConstraint;

   public Task<T> Run<T>(Func<T> read) =>
      _locks.StartConstrainedReadActionAsync(_lifetime, Constraint, () =>
      {
         var result = read();
         Interruption.Current.CheckAndThrow();
         return result;
      });
}
