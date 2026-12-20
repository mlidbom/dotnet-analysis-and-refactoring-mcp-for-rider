using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer.CodeFixes;

/// <summary>A deliberately broken quick-fix for the specification of new errors after an edit.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class CallMissingMembers : CodeFixProvider
{
   public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(LonelyClassAnalyzer.DiagnosticId);

   public override FixAllProvider? GetFixAllProvider() => null;

   public override Task RegisterCodeFixesAsync(CodeFixContext context)
   {
      if(ClassToFix.ReportedBy(context.Diagnostics[0]).Name == "LonelyGauge")
         context.RegisterCodeFix(CodeAction.Create("Call missing members", token => Break(context.Document, token),
                                                   equivalenceKey: nameof(CallMissingMembers)), context.Diagnostics);
      return Task.CompletedTask;
   }

   static async Task<Document> Break(Document document, CancellationToken token)
   {
      var source = await document.GetTextAsync(token).ConfigureAwait(false);
      var at = source.ToString().IndexOf("void Existing", System.StringComparison.Ordinal);
      return document.WithText(source.WithChanges(new TextChange(new TextSpan(at, 0),
         "void Missing() => MissingCall();\n   void Inaccessible() => ((Gauge)this).Read();\n   ")));
   }
}
