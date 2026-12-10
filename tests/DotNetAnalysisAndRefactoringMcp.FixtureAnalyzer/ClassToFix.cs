using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer;

/// <summary>
///   The class a diagnostic of the fixture analyzer reports, as its quick-fix reads it from the diagnostic: its name and
///   namespace, which the analyzer puts in the diagnostic's properties.
/// </summary>
public sealed class ClassToFix
{
   const string NameProperty = "name";
   const string NamespaceProperty = "namespace";

   ClassToFix(string name, string @namespace)
   {
      Name = name;
      Namespace = @namespace;
   }

   public string Name { get; }

   public string Namespace { get; }

   /// <summary>The properties of a diagnostic that reports <paramref name="symbol" />.</summary>
   public static ImmutableDictionary<string, string?> PropertiesOf(ISymbol symbol) =>
      ImmutableDictionary<string, string?>.Empty
                                          .Add(NameProperty, symbol.Name)
                                          .Add(NamespaceProperty, symbol.ContainingNamespace.ToDisplayString());

   /// <summary>The class <paramref name="diagnostic" /> reports.</summary>
   public static ClassToFix ReportedBy(Diagnostic diagnostic) =>
      new(diagnostic.Properties[NameProperty]!, diagnostic.Properties[NamespaceProperty]!);
}
