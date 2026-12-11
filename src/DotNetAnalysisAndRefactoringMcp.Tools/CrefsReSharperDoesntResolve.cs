#nullable enable
namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   The crefs in doc comments that ReSharper reports as unresolved and the compiler resolves, as far as they are known:
///   what the answers say beside such a report, so that an agent doesn't "fix" a comment that is right.
/// </summary>
/// <remarks>
///   <para>
///     ReSharper 2026.3 resolves no C# 14 cref to an extension block's member, <c>extension(Rope).Inches</c>, which the
///     compiler resolves (from agentharness-facades, 2026-11-26).
///   </para>
///   <para>
///     Nor some crefs to a type nested in the type that encloses the one they document, such as those of Cloyt's
///     <c>IAigentTevent.ItsState</c>, nested in <c>IAigentTevent</c> and derived from it, to <c>Archive.MovingIn.Done</c>
///     and its other siblings (2026-12-11; renames left such crefs behind on 2026-12-02, see <c>CrefsLeftBehind</c>).
///     What sets those apart isn't known, so no note names them.
///   </para>
/// </remarks>
static class CrefsReSharperDoesntResolve
{
   public const string ToAnExtensionBlocksMember =
      "ReSharper 2026.3 resolves no cref to an extension block's member, such as extension(T).Member: only a build that generates the documentation file checks this one";

   /// <summary>
   ///   Whether a cref of which ReSharper can't resolve <paramref name="unresolvedName"/> is one to an extension block's
   ///   member, <c>extension(T).Member</c>, which ReSharper reads as a type named <c>extension</c>.
   /// </summary>
   public static bool IsToAnExtensionBlocksMember(string unresolvedName) => unresolvedName == "extension";
}
