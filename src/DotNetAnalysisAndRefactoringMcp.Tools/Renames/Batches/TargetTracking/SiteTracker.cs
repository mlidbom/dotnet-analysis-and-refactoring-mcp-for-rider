#nullable enable
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>
///   An <see cref="ITargetTracker"/> that follows a <see cref="RenameSite"/> in the target's source through the batch's
///   renames, and finds the target at the site.
/// </summary>
abstract class SiteTracker(RenameSite site) : ITargetTracker
{
   public RenameSite Site { get; } = site;

   public void BeforeEdit(ISolution solution) => Site.TrackInCurrentDocument(solution);
   public void AfterEdit() => Site.RememberEditedRange();
   public void Follow(RenamedFile file) => Site.Follow(file);

   public abstract IDeclaredElement? Current();

   /// <summary>The position the <see cref="Site"/> starts at now, in the file it is in now.</summary>
   public JObject? ArgumentsThatResolveItNow()
   {
      if(Site.Position is not {} position) return null;
      var (line, column) = position;
      return new JObject { ["filePath"] = Site.File, ["line"] = line, ["column"] = column };
   }
}
