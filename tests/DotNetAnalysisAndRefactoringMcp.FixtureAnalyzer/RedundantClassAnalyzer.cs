using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer;

/// <summary>
///   Reports a class whose name begins with <c>Redundant</c>, which the quick-fix <c>RemoveTheFileOfTheClass</c> fixes by
///   removing the file that declares it: a Roslyn fix that removes a document. The fixture solution declares no such
///   class: the specifications write one.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RedundantClassAnalyzer : DiagnosticAnalyzer
{
   public const string DiagnosticId = "FIXTURE0002";

   static readonly DiagnosticDescriptor Rule = new(DiagnosticId,
                                                   "A redundant class",
                                                   "The class '{0}' is redundant",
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
      if(context.Symbol.Name.StartsWith("Redundant", StringComparison.Ordinal))
         context.ReportDiagnostic(Diagnostic.Create(Rule, context.Symbol.Locations[0], ClassToFix.PropertiesOf(context.Symbol), context.Symbol.Name));
   }
}
