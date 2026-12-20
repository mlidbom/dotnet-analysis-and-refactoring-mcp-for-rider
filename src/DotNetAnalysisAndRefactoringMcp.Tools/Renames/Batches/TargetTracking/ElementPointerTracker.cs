#nullable enable
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Pointers;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>
///   Finds a target again by ReSharper's pointer to it, which finds a symbol by what identifies it, such as its name
///   and its module, not by a place in source. For a target with neither a declaration nor a caret to track, such as a
///   compiled type given by its name.
/// </summary>
/// <remarks>
///   Only for those: a stress test of batches found that Rider's reconciling a file with disk can leave a pointer
///   to a symbol in it finding nothing.
/// </remarks>
sealed class ElementPointerTracker(IDeclaredElement element, JToken? kind) : ITargetTracker
{
   readonly IDeclaredElementPointer<IDeclaredElement> _pointer = element.CreateElementPointer();

   /// <summary>The <c>kind</c> the batch item gave, to give again with the target's name.</summary>
   readonly JToken? _kind = kind;

   public RenameSite? Site => null;

   /// <summary>Nothing: the pointer has no place in source to track.</summary>
   public void BeforeEdit(ISolution solution) {}

   /// <summary>Nothing: the pointer has no place in source to track.</summary>
   public void AfterEdit() {}

   /// <summary>Nothing: the pointer has no place in source to track.</summary>
   public void Follow(RenamedFile file) {}

   public IDeclaredElement? Current() => _pointer.FindDeclaredElement();

   /// <summary>The target's qualified name now, and the <c>kind</c> the batch item gave.</summary>
   public JObject? ArgumentsThatResolveItNow()
   {
      if(Current() is not {} element) return null;
      var byName = new JObject { ["symbolName"] = PsiHelpers.GetQualifiedName(element) };
      if(_kind != null) byName["kind"] = _kind;
      return byName;
   }
}
