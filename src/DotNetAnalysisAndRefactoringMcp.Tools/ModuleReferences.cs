#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.Application;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   The references between a solution's modules, its projects and the assemblies they reference, as ReSharper computes
///   them on first use and keeps until the project model changes: a search for the references to a public symbol takes
///   the modules that reference its own, and finding those takes every module's references.
/// </summary>
/// <remarks>
///   <para>
///     ReSharper computes them in whatever asks first. When that is a refactoring, it does so on Rider's main thread,
///     which Rider can't use for anything else meanwhile, and which can't be stopped. On 2026-12-03 the first rename in
///     a solution the standalone primary had just opened, in a new profile, spent about 30 of its 62 s there, reading the
///     references of 1,161 assemblies from ReSharper's assembly database while the machine was busy.
///   </para>
///   <para>
///     Computed first in a read on a thread of its own, which a write interrupts and which the call's lifetime stops, they
///     cost the refactoring nothing, and an edit not begun by its caller's deadline can still be cancelled.
///   </para>
/// </remarks>
sealed class ModuleReferences(ISolution solution)
{
   readonly ISolution _solution = solution;

   /// <summary>
   ///   Has ReSharper compute, unless it has, the modules that reference the module of each file that declares a symbol the
   ///   call names, or that the call names itself, in that file's own resolve context, as a refactoring there asks for them.
   /// </summary>
   public Task ComputeFor(McpToolExecution execution, JObject arguments) =>
      execution.Read(() =>
      {
         var modules = _solution.GetPsiServices().Modules;
         foreach(var file in FilesOf(arguments))
         {
            Interruption.Current.CheckAndThrow();
            if(file.ResolveContext is {} context)
               modules.GetReverseModuleReferences(file.PsiModule, context);
         }

         return true;
      });

   /// <summary>The files the call names, and those that declare the symbols it names, by name or at a position.</summary>
   IEnumerable<IPsiSourceFile> FilesOf(JObject arguments)
   {
      var files = new HashSet<IPsiSourceFile>();
      foreach(var path in Tools.FileArguments.Of(arguments))
         if(PsiHelpers.GetSourceFile(_solution, path) is {} file)
            files.Add(file);

      foreach(var item in ItemsOf(arguments))
         if(item["symbolName"] is { Type: JTokenType.String } name
         && PsiHelpers.ResolveSymbolByName(_solution, name.ToString(), item["kind"]?.ToString()) is { IsFound: true } resolved)
            foreach(var file in resolved.Element.GetSourceFiles())
               files.Add(file);

      return files;
   }

   /// <summary>The call's items: those of its batch, or the call itself.</summary>
   static IEnumerable<JObject> ItemsOf(JObject arguments) =>
      arguments["renames"] is JArray renames ? renames.OfType<JObject>() : arguments["symbols"] is JArray symbols ? symbols.OfType<JObject>() : [arguments];
}
