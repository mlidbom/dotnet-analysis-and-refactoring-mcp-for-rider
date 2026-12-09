using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Tree;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

public class ListSymbolsInFileTool : IMcpAlwaysLoadedTool
{
   readonly ISolution _solution;

   public ListSymbolsInFileTool(ISolution solution) => _solution = solution;

   public string Name => "list_symbols_in_file";
   public ToolAnnotations Annotations => ToolAnnotations.ReadOnly;

   public string Description =>
      "List all symbols declared in a file: types, methods, properties, fields, events. " +
      "Provides a structural overview of a file without reading the full source. " +
      "Pass multiple files via the 'filePaths' array to list symbols from several files in one call.";

   public object InputSchema => new
                                {
                                   type = "object",
                                   properties = new
                                                {
                                                   filePath = new { type = "string", description = "Absolute path to the file" },
                                                   filePaths = new
                                                               {
                                                                  type = "array",
                                                                  description = "Array of absolute file paths to list symbols from in batch. Results are concatenated with separators. Alternative to single 'filePath' parameter.",
                                                                  items = new { type = "string" }
                                                               },
                                                   kinds = new { type = "string", description = "Comma-separated filter: 'type', 'method', 'property', 'field', 'event'. Default: all (excluding locals/parameters)." },
                                                   includeLocals = new { type = "boolean", description = "Include local variables, parameters and type parameters. Default: false." }
                                                },
                                   required = Array.Empty<string>()
                                };

   public object Execute(JObject arguments) =>
      ToolBatch.Of(arguments, "filePaths", item: "filePath")?.Run(ExecuteSingle) ?? ExecuteSingle(arguments);

   object ExecuteSingle(JObject arguments)
   {
      var filePath = arguments["filePath"]?.ToString();
      var kindsFilter = arguments["kinds"]?.ToString();
      var includeLocals = arguments["includeLocals"]?.Value<bool>() ?? false;

      if(string.IsNullOrEmpty(filePath))
         return new { error = "filePath is required" };

      var resolved = PsiHelpers.ResolveFile(_solution, filePath);
      if(!resolved.IsFound)
         return new { error = resolved.Error };
      var sourceFile = resolved.SourceFile;

      var psiFile = PsiHelpers.GetPsiFile(sourceFile);
      if(psiFile == null)
         return new { error = "Could not get PSI tree for file" };

      var kindSet = !string.IsNullOrEmpty(kindsFilter)
                       ? new HashSet<string>(kindsFilter.Split(',').Select(k => k.Trim()), StringComparer.OrdinalIgnoreCase)
                       : null;

      // Collect property/event names to filter compiler-generated accessors
      var propertyNames = new HashSet<string>();
      var eventNames = new HashSet<string>();
      var skipped = new SkippedElements();
      var declarations = new List<IDeclaration>();
      foreach(var declaration in psiFile.Descendants().OfType<IDeclaration>())
         declarations.Add(declaration);

      foreach(var node in declarations)
      {
         skipped.Guard(() => node.DeclaredName,
                       () =>
                       {
                          var el = node.DeclaredElement;
                          if(el is IProperty p) propertyNames.Add(p.ShortName);
                          if(el is IEvent e) eventNames.Add(e.ShortName);
                       });
      }

      var symbols = new List<SymbolEntry>();
      var seen = new HashSet<string>();

      foreach(var node in declarations)
      {
         skipped.Guard(() => node.DeclaredName,
                       () =>
                       {
                          var element = node.DeclaredElement;
                          if(element == null) return;
                          if(element is INamespace) return;

                          if(!includeLocals && (element is ILocalVariable || element is IParameter || element is ITypeParameter))
                             return;

                          // Skip compiler-generated accessors (get_X/set_X, add_X/remove_X)
                          if(element is IMethod accessorMethod)
                          {
                             var name = accessorMethod.ShortName;
                             if((name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal)) &&
                                propertyNames.Contains(name.Substring(4)))
                                return;
                             if((name.StartsWith("add_", StringComparison.Ordinal) || name.StartsWith("remove_", StringComparison.Ordinal)) &&
                                eventNames.Contains(name.Substring(name.IndexOf('_') + 1)))
                                return;
                          }

                          if(kindSet != null && !MatchesKindFilter(element, kindSet))
                             return;

                          var range = TreeNodeExtensions.GetDocumentRange(node);
                          if(!range.IsValid()) return;

                          var (line, _) = PsiHelpers.GetLineColumn(range.StartOffset);

                          //bug: the key is the line alone, so a declaration on the line of another is left out: a method
                          //   declared on its class's line was missing from the list (royder-batch-rename, 2026-12-03).
                          //   The key should be the line and the declared element.
                          var key = $"{line}";
                          if(!seen.Add(key)) return;

                          string containingType = null;
                          if(element is IClrDeclaredElement clr)
                          {
                             var ct = clr.GetContainingType();
                             if(ct != null)
                                containingType = ct.ShortName;
                          }

                          symbols.Add(new SymbolEntry
                                      {
                                         Element = element,
                                         ContainingType = containingType,
                                         Line = line,
                                         IsType = element is ITypeElement and not ITypeParameter // A type parameter is a type element to ReSharper.
                                      });
                       });
      }

      // Format compact output with indentation by containing type
      var sb = new StringBuilder();
      sb.Append(filePath).Append(" — ").Append(symbols.Count).Append(" symbols").Append('\n');

      string lastContainingType = null;
      foreach(var sym in symbols)
      {
         if(sym.IsType)
         {
            // Type declaration — top-level (no indent)
            sb.Append('\n');
            sb.Append(Signature.Of(sym.Element));
            sb.Append(" :").Append(sym.Line.ToString(CultureInfo.InvariantCulture)).Append('\n');
            lastContainingType = sym.Element.ShortName;
         } else if(sym.ContainingType != null)
         {
            // Member — indent under its containing type
            if(sym.ContainingType != lastContainingType)
            {
               // New containing type we haven't seen as a declaration
               sb.Append('\n');
               sb.Append('(').Append(sym.ContainingType).Append(')').Append('\n');
               lastContainingType = sym.ContainingType;
            }

            sb.Append("  ").Append(Signature.Of(sym.Element));
            sb.Append(" :").Append(sym.Line.ToString(CultureInfo.InvariantCulture)).Append('\n');
         } else
         {
            // Top-level non-type (rare: delegates, etc.)
            sb.Append(Signature.Of(sym.Element));
            sb.Append(" :").Append(sym.Line.ToString(CultureInfo.InvariantCulture)).Append('\n');
            lastContainingType = null;
         }
      }

      if(skipped.Line != null)
         sb.Append('\n').Append(skipped.Line).Append('\n');

      return sb.ToString().TrimEnd();
   }

   class SymbolEntry
   {
      public IDeclaredElement Element;
      public string ContainingType;
      public int Line;
      public bool IsType;
   }

   static bool MatchesKindFilter(IDeclaredElement element, HashSet<string> kindSet)
   {
      if(element is ITypeElement && kindSet.Contains("type")) return true;
      if(element is IMethod && kindSet.Contains("method")) return true;
      if(element is IProperty && kindSet.Contains("property")) return true;
      if(element is IField && kindSet.Contains("field")) return true;
      if(element is IEvent && kindSet.Contains("event")) return true;
      return false;
   }
}
