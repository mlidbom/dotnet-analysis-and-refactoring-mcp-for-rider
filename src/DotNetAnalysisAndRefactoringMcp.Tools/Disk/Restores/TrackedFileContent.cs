#nullable enable
using System;
using System.Linq;
using System.Reflection;
using JetBrains.Application.Components;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.ProjectsHost.LiveTracking;
using JetBrains.ProjectModel.ProjectsHost.SolutionHost;
using JetBrains.Util;
using JetBrains.Util.Logging;

namespace DotNetAnalysisAndRefactoringMcp.Disk.Restores;

/// <summary>
///   Rider's comparison of an MSBuild file on disk with the content it has taken in. A new tools
///   build has no earlier disk times. A file written since the backend started may have been loaded
///   days ago, and reloading one shared props file can reload the entire solution.
/// </summary>
sealed class TrackedFileContent
{
   delegate bool IsChanged(FileContentTracker tracker, VirtualFileSystemPath file, Func<VirtualFileSystemPath, int> hash, out int oldHash, out int? newHash);

   static readonly Lazy<TrackedFileContent?> Rider = new(() => Bind(typeof(FileContentTracker)));
   static readonly Lazy<TrackedFileContent?> MissingForSpecifications = new(() => Bind(typeof(object)));

   readonly IsChanged _isChanged;
   readonly Func<VirtualFileSystemPath, int> _hash;

   TrackedFileContent(IsChanged isChanged, Func<VirtualFileSystemPath, int> hash)
   {
      _isChanged = isChanged;
      _hash = hash;
   }

   /// <summary>Bind once per tools build. A missing method leaves the ordinary rescan in place.</summary>
   public static TrackedFileContent? ForThisRider(bool missingForSpecifications) =>
      missingForSpecifications ? MissingForSpecifications.Value : Rider.Value;

   /// <summary>
   ///   The tracker also answers false for an unknown file or one whose first hash is still being
   ///   calculated. Only a comparison that actually asked for the file's hash can rule out a reload.
   /// </summary>
   public bool MatchesDisk(ISolution solution, string file)
   {
      var tracker = solution.ProjectsHostContainer().GetComponent<FileContentTracker>();
      var path = VirtualFileSystemPath.Parse(file, InteractionContext.SolutionContext);
      var compared = false;
      var changed = _isChanged(tracker, path, ReadHash, out _, out _);
      return compared && !changed;

      int ReadHash(VirtualFileSystemPath location)
      {
         compared = true;
         return _hash(location);
      }
   }

   static TrackedFileContent? Bind(Type tracker)
   {
      //hack: FileContentTracker exposes no public read of its MSBuild hashes. OnChange updates them,
      //   and shared props files may have no IProjectFile. Bind the protected read-only comparison
      //   and its disk hash once per tools build. A Rider update can change either signature.
      var compare = Method<IsChanged>("IsContentHashChanged", BindingFlags.Instance);
      var hash = Method<Func<VirtualFileSystemPath, int>>("CalculateFileContentHash", BindingFlags.Static);
      if(compare != null && hash != null) return new TrackedFileContent(compare, hash);

      Logger.GetLogger<TrackedFileContent>().Warn("Rider's FileContentTracker hash comparison is unavailable. " +
                                                  "On the first call after a tools swap Royder will rescan MSBuild files written since the backend started.");
      return null;

      T? Method<T>(string name, BindingFlags kind) where T : Delegate =>
         tracker.GetMethods(kind | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(it => it.Name == name && !it.ContainsGenericParameters)
                .Select(it => Delegate.CreateDelegate(typeof(T), it, throwOnBindFailure: false))
                .OfType<T>()
                .FirstOrDefault();
   }
}
