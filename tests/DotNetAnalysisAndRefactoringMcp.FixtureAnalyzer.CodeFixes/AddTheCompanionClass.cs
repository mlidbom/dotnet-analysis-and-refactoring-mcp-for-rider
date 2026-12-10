using System.Collections.Immutable;
using System.Composition;
using System.IO;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer.CodeFixes;

/// <summary>
///   The quick-fix of <see cref="LonelyClassAnalyzer" />'s diagnostic: adds the class's companion, named after it, in a
///   file of its own beside it.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class AddTheCompanionClass : CodeFixProvider
{
   public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(LonelyClassAnalyzer.DiagnosticId);

   public override FixAllProvider? GetFixAllProvider() => null;

   public override Task RegisterCodeFixesAsync(CodeFixContext context)
   {
      var lonely = ClassToFix.ReportedBy(context.Diagnostics[0]);
      var companion = lonely.Name + "Companion";
      context.RegisterCodeFix(CodeAction.Create($"Add the class '{companion}' in a file of its own",
                                                _ => Task.FromResult(WithTheCompanion(context.Document, lonely.Namespace, companion)),
                                                equivalenceKey: nameof(AddTheCompanionClass)),
                              context.Diagnostics);
      return Task.CompletedTask;
   }

   static Solution WithTheCompanion(Document beside, string @namespace, string companion)
   {
      var fileName = companion + ".cs";
      var source = SourceText.From($"namespace {@namespace};\n\npublic class {companion}\n{{\n}}\n");
      return beside.Project.AddDocument(fileName, source, beside.Folders, Path.Combine(Path.GetDirectoryName(beside.FilePath)!, fileName)).Project.Solution;
   }
}
