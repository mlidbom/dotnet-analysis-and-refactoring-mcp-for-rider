namespace DotNetAnalysisAndRefactoringMcp.Specifications;

/// <summary>
///   The setup a specification class shares among its specifications, run once, by the first of them: xUnit makes an
///   instance of the class for each, so a static field of the class holds it.
/// </summary>
/// <remarks>
///   A setup that failed fails every specification of the class with its exception, rather than running again on what it
///   left behind. Run again, a batch of renames whose first run had renamed a class with its file met that file, and its
///   conflict hid the first run's failure (2026-12-03).<br/>
///   refactor: <see cref="Compze.xUnitBDD.ISharesOneScenario"/>, in Compze.xUnitBDD since 0.15.0-beta, does this too: it
///   builds each part of a class's scenario once, and rethrows a failed part's exception to every fact. See whether it
///   can replace this class.
/// </remarks>
sealed class RunOnce<T>
{
   Lazy<T>? _run;

   /// <summary>What <paramref name="setUp"/> returned the first time a specification asked, or the exception it threw then.</summary>
   public T Result(Func<T> setUp) => (_run ??= new Lazy<T>(setUp)).Value;
}
