#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Application.Progress;
using JetBrains.ReSharper.Feature.Services.OverridesSupport;
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   The parameter at one position throughout a member's hierarchy. <see cref="HeadlessRenameWorkflow"/>
///   gives the source parameters to ReSharper as one rename. The answer also identifies compiled members.
/// </summary>
/// <remarks>
///   Rider's parameter suggestions use a lighter finder that can stop at the root when starting in an
///   implementation. <see cref="OverridesFinder"/> is the finder Rider's member rename uses. It follows
///   each root back down to the other implementations as well.
/// </remarks>
sealed class ParameterHierarchy
{
   readonly List<IParameter> _additional = [];
   readonly List<string> _members = [];
   readonly HashSet<string> _compiled = new(StringComparer.Ordinal);
   readonly SkippedElements _skipped = new();

   ParameterHierarchy() {}

   public static ParameterHierarchy? Of(IDeclaredElement element, string newName)
   {
      if(element is not IParameter { ContainingParametersOwner: IOverridableMember member } parameter || member is ICompiledElement)
         return null;

      using var context = CompilationContexts.For(parameter);
      var position = parameter.ContainingParametersOwner.Parameters.IndexOf(parameter);
      if(position < 0) return null;

      using var progress = NullProgressIndicator.Create();
      var finder = OverridesFinder.CreateInstance(member);
      finder.Find(progress);
      var hierarchy = new ParameterHierarchy();
      foreach(var found in finder.Overrides)
         hierarchy._skipped.Guard(found.Member, () => hierarchy.Include(found, position, parameter, newName));
      return hierarchy;
   }

   public IReadOnlyList<IParameter> AdditionalParameters => _additional;

   public string? Error => _skipped.Line is {} skipped ? $"Cannot rename the parameter throughout its hierarchy. ReSharper {skipped}." : null;

   void Include(HierarchyMember found, int position, IParameter selected, string newName)
   {
      var parameter = ((IParametersOwner)found.Member).Parameters[position];
      if(parameter.ShortName != newName)
      {
         if(!parameter.Equals(selected)) _additional.Add(parameter);
         _members.Add(Description(found.Member, parameter));
      }

      foreach(var instance in found.HierarchyProblems.SelectMany(CompiledMembers))
         _compiled.Add(Description(instance.Member, ((IParametersOwner)instance.Member).Parameters[position]));
   }

   static IEnumerable<OverridableMemberInstance> CompiledMembers(HierarchyProblem problem) =>
      problem switch
      {
         ImplementsMemberFromCompiledCode implementation => implementation.CompiledMembers,
         IsImplementedInCompiledCode implemented => implemented.CompiledMembers,
         _ => []
      };

   static string Description(IOverridableMember member, IParameter parameter) =>
      $"{PsiHelpers.GetQualifiedName(member)} ({parameter.ShortName})";

   public IEnumerable<string> Lines()
   {
      if(_additional.Count == 0 && _compiled.Count == 0) yield break;
      yield return "Parameters in this rename:";
      foreach(var member in _members.OrderBy(it => it, StringComparer.Ordinal)) yield return "  " + member;
      foreach(var member in _compiled.OrderBy(it => it, StringComparer.Ordinal)) yield return $"  Unchanged compiled member: {member}";
   }
}
