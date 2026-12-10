using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer;

/// <summary>
///   Reports a class whose name begins with <c>Lonely</c>, which the quick-fix <c>AddTheCompanionClass</c> fixes by adding a
///   class in a file of its own: a Roslyn fix that adds a document, as Compze.Teventive's Add the tevent class does.
///   The fixture solution declares no such class: the specifications write one.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LonelyClassAnalyzer : DiagnosticAnalyzer
{
   public const string DiagnosticId = "FIXTURE0001";

   static readonly DiagnosticDescriptor Rule = new(DiagnosticId,
                                                   "A lonely class",
                                                   "The class '{0}' has no companion",
                                                   "Fixture",
                                                   DiagnosticSeverity.Warning,
                                                   isEnabledByDefault: true);

   public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

   public override void Initialize(AnalysisContext context)
   {
      context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
      context.EnableConcurrentExecution();
      context.RegisterSymbolAction(Analyze, SymbolKind.NamedType);
   }

   static void Analyze(SymbolAnalysisContext context)
   {
      if(context.Symbol.Name.StartsWith("Lonely", StringComparison.Ordinal))
         context.ReportDiagnostic(Diagnostic.Create(Rule, context.Symbol.Locations[0], ClassToFix.PropertiesOf(context.Symbol), context.Symbol.Name));
   }
}
