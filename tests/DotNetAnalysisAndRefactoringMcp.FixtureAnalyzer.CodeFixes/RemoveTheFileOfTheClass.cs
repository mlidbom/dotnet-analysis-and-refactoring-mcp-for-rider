using System.Collections.Immutable;
using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer.CodeFixes;

/// <summary>The quick-fix of <see cref="RedundantClassAnalyzer" />'s diagnostic: removes the file that declares the class.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class RemoveTheFileOfTheClass : CodeFixProvider
{
   public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(RedundantClassAnalyzer.DiagnosticId);

   public override FixAllProvider? GetFixAllProvider() => null;

   public override Task RegisterCodeFixesAsync(CodeFixContext context)
   {
      var redundant = ClassToFix.ReportedBy(context.Diagnostics[0]);
      var document = context.Document;
      context.RegisterCodeFix(CodeAction.Create($"Remove the file of '{redundant.Name}'",
                                                _ => Task.FromResult(document.Project.Solution.RemoveDocument(document.Id)),
                                                equivalenceKey: nameof(RemoveTheFileOfTheClass)),
                              context.Diagnostics);
      return Task.CompletedTask;
   }
}
