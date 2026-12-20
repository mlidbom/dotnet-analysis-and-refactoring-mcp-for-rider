#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Threading;
using JetBrains.Application;
using JetBrains.Application.Threading;
using JetBrains.DocumentManagers.impl;
using JetBrains.DocumentModel;
using JetBrains.DocumentModel.Storage;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.ProjectsHost;
using JetBrains.ReSharper.Psi;
using JetBrains.Util;
using JetBrains.Util.Logging;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   Brings Rider's copy of files in line with disk before a tool reads them.
/// </summary>
/// <remarks>
///   <para>
///     Suspects are the files a call names, the files <see cref="DiskChanges"/> saw change, and the files that
///     differed before. The frontend rescans changed files and the folders of added or deleted files. The call waits
///     for current document text, for a new file the call names or a project should include, and for a deleted file
///     to leave the project model. ReSharper's caches of a changed file that the project model hasn't registered yet
///     are rebuilt from its document (<see cref="CacheRepairs"/>). Rider keeps some explicitly included files as
///     missing items. Only the first read reports them. Every edit checks them again, even after a tools swap.
///     After a restore, the call waits for Rider to clear <see cref="IProjectFile.IsMissing"/>.
///     The document can already match disk while the file's syntax tree is still empty.
///   </para>
///   <para>
///     The frontend's rescan alone lands anywhere from 0.1 s to 9 s later (measured). So stale documents are
///     also reconciled on the backend (<see cref="Reconciliation"/>). A file that still differs is reported as such,
///     and edit tools refuse it.
///   </para>
///   <para>
///     A change that the call doesn't name is a suspect only once <see cref="DiskChanges"/>' watcher has reported it:
///     within 12 ms on an idle machine, and up to 247 ms under load (measured). An agent's next call comes later than
///     that.
///   </para>
/// </remarks>
public sealed class DiskSync
{
   static readonly ILogger Log = Logger.GetLogger<DiskSync>();

   // A tab open in an editor reloads at the frontend's pace: 0.2 s to 9 s measured. Waiting beats a stale answer.
   static readonly TimeSpan ReloadTimeout = TimeSpan.FromSeconds(10);
   static readonly TimeSpan ReloadPoll = TimeSpan.FromMilliseconds(100);

   /// <summary>
   ///   How long a wait for Rider goes before it asks the frontend to rescan again. Under load, the frontend answered a
   ///   rescan and then didn't pass a deletion on before the 10 s wait ended, in 1 of 40 rounds of
   ///   <c>tests/live_deletion_under_load.py</c>; asked again each second, it did within 4.2 s in 60 of 60
   ///   (2026-11-26).
   /// </summary>
   static readonly TimeSpan RescanAgainAfter = TimeSpan.FromSeconds(1);

   /// <summary>
   ///   How long the watcher's events of a change on disk may take to arrive. A rename sent as a file was written found
   ///   the backend's copy still old, since the watcher hadn't reported the file yet (2026-11-24).
   /// </summary>
   static readonly TimeSpan WatcherLatency = TimeSpan.FromMilliseconds(100);

   // Bound document comparisons after a branch switch. Check membership for every watcher event.
   const int MaxChecked = 500;

   readonly IThreadShared<DiskSyncState> _settled;
   readonly ISolution _solution;
   readonly IShellLocks _locks;
   readonly DiskChanges _changes;

   /// <summary>The paths of the last rescan the frontend didn't answer in time; none once it answers one.</summary>
   IReadOnlyList<string> _unansweredRescan = [];

   /// <summary>
   ///   The disk sync of <paramref name="solution"/>, which keeps what it remembers from one call to the next in
   ///   <paramref name="settled"/>: the host holds that, so that it outlives a tools build.
   /// </summary>
   public DiskSync(ISolution solution, IShellLocks locks, DiskChanges changes, IThreadShared<DiskSyncState> settled)
   {
      _solution = solution;
      _locks = locks;
      _changes = changes;
      _settled = settled;
   }

   /// <summary>
   ///   Brings Rider's copy of the suspects in line with disk before a call's work: among them the files the call names,
   ///   <paramref name="named"/>, by their absolute paths. Its waits end with the call's <paramref name="lifetime"/>.
   /// </summary>
   /// <remarks>
   ///   <paramref name="beforeAnEdit"/> says that an edit follows. Rider's frontend applies an edit to its own copy of each
   ///   file, at the offsets the backend computed on its copy: the two must hold the same text
   ///   (<see cref="FileNotTheEditsResult"/>). So the watcher's events get <see cref="WatcherLatency"/> to arrive, and the
   ///   frontend is asked to rescan every suspect, not only those the backend had stale: the frontend can lag where the
   ///   backend doesn't, as it did while the private Rider was opening a solution.
   /// </remarks>
   public async Task<DiskReport> Run(Lifetime lifetime, McpToolExecution execution, IReadOnlyCollection<string> named, bool beforeAnEdit)
   {
      await WatchProjects(execution).ConfigureAwait(false);
      if(beforeAnEdit)
         await Task.Delay(WatcherLatency, lifetime).ConfigureAwait(false);

      var (changes, suspects, watched, membershipOnly) = TakeSuspects(named, beforeAnEdit);
      var before = await execution.Read(() => Check(suspects, membershipOnly)).ConfigureAwait(false);

      var stale = before.Stale.Where(x => IsUnsettled(it => it.Stale, x)).ToList();
      if(stale.Count > 0)
         await new Reconciliation(_solution, _locks).Reconcile(lifetime, () => stale.Select(file => PresentDocument(ProjectFilesAt(file))).OfType<IDocument>()).ConfigureAwait(false);

      var unregistered = await execution.Read(() => UnregisteredChanges(changes)).ConfigureAwait(false);
      if(unregistered.Count > 0)
         await new CacheRepairs(_solution, _locks).Repair(lifetime, unregistered).ConfigureAwait(false);

      var deleted = before.Deleted.Where(x => IsUnsettled(it => it.Deleted, x)).ToList();
      var absent = before.Absent.Where(x => IsUnsettled(it => it.Absent, x)).ToList();
      var rescan = stale.Concat(unregistered).Concat(deleted).Select(PathToRescan)
                  .Concat(absent)
                  .Concat(absent.Select(Path.GetDirectoryName))
                  .Concat(changes.Directories)
                  .Concat(membershipOnly.Select(PathToRescan))
                  .Concat(beforeAnEdit ? suspects.Where(File.Exists) : [])
                  .Distinct()
                  .ToList();

      if(rescan.Count > 0)
         await Rescan(execution, rescan).ConfigureAwait(false);

      IReadOnlyList<string> projectFolders = before.Absent.Count == 0 ? [] : await execution.Read(ProjectFolders).ConfigureAwait(false);
      var waited = stale.Concat(deleted).Concat(absent.Where(WillJoinAProject)).ToList();
      var after = waited.Count > 0 ? await WaitForReload(lifetime, execution, waited, rescan).ConfigureAwait(false) : DiskState.Clean;
      var state = before.Without(waited).With(after);
      var pending = state.Absent.Where(it => watched.Contains(it) && InAProjectFolder(it)).ToList();
      Remember(suspects, state, pending);

      return new DiskReport(state.Stale, state.Absent.Where(named.Contains).ToList(), beforeAnEdit ? state.Deleted : after.Deleted, _unansweredRescan)
             {
                PendingAdditions = pending
             };

      // A new file worth a wait: one the call names, or one in a project's folder, which an SDK-style project takes
      // in. A call that reaches its types by name, such as a search, finds them only once Rider has it. Not every new
      // file the work tree watch sees: one in no project's folder would cost each call after it the whole wait.
      bool WillJoinAProject(string file) => named.Contains(file) || InAProjectFolder(file);
      bool InAProjectFolder(string file) => projectFolders.Any(folder => Under(file, folder));
   }

   static bool Under(string file, string folder) => file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

   /// <summary>Asks the frontend to rescan <paramref name="paths"/>, and remembers whether it left them unanswered.</summary>
   async Task Rescan(McpToolExecution execution, IReadOnlyCollection<string> paths) =>
      _unansweredRescan = await execution.Rescans.Request(paths).ConfigureAwait(false) == Disk.Rescan.Unanswered ? [.. paths] : [];

   /// <summary>Rescanning the containing folder lets Rider discover that a file has disappeared.</summary>
   static string PathToRescan(string file) => File.Exists(file) ? file : Path.GetDirectoryName(file)!;

   /// <summary>The folders of the solution's project files.</summary>
   IReadOnlyList<string> ProjectFolders() =>
      _solution.GetAllProjects()
               .Where(it => !it.ProjectFileLocation.IsEmpty && it.GetProjectMark() is { IsSolutionFolder: false })
               .Select(it => it.ProjectFileLocation.Directory.FullPath)
               .Distinct()
               .ToList();

   /// <summary>
   ///   Taking a watcher event consumes it. Share the paths to check in the same lock so that a concurrent edit
   ///   also checks a move while the call that took the event waits for Rider. Keep a watched addition
   ///   pending until Rider has the file or an evaluation of its sproj has excluded it.
   /// </summary>
   (DiskChangeSet Changes, HashSet<string> Suspects, HashSet<string> Watched, HashSet<string> MembershipOnly)
      TakeSuspects(IReadOnlyCollection<string> named, bool beforeAnEdit) =>
      _settled.Locked(state =>
      {
         var changes = _changes.Take();
         state.AwaitingFirstCheck.UnionWith(changes.Files);
         var suspects = new HashSet<string>(state.Stale.Keys, StringComparer.Ordinal);
         suspects.UnionWith(named);
         if(beforeAnEdit) suspects.UnionWith(state.Deleted.Keys);
         var membershipOnly = new HashSet<string>(changes.Files.Skip(MaxChecked).Where(it => !suspects.Contains(it)), StringComparer.Ordinal);
         suspects.UnionWith(state.AwaitingFirstCheck);
         return (changes, suspects, new HashSet<string>(state.AwaitingFirstCheck, StringComparer.Ordinal), membershipOnly);
      });

   async Task WatchProjects(McpToolExecution execution)
   {
      if(_settled.Locked(it => it.WatchesProjects))
         return;

      _settled.Locked(it => it.WatchesProjects = true);
      var directories = await execution.Read(() => _solution.GetAllProjects()
                                                            .Select(x => x.Location)
                                                            .Where(x => !x.IsEmpty)
                                                            .Select(x => x.FullPath)
                                                            .Select(x => Directory.Exists(x) ? x : Path.GetDirectoryName(x))
                                                            .Where(x => x != null)
                                                            .Distinct()
                                                            .ToList()).ConfigureAwait(false);

      foreach(var directory in directories)
         _changes.Watch(directory!);
   }

   async Task<DiskState> WaitForReload(Lifetime lifetime, McpToolExecution execution, IReadOnlyCollection<string> files, IReadOnlyCollection<string> rescanned)
   {
      var deadline = DateTime.UtcNow + ReloadTimeout;
      var nextRescan = DateTime.UtcNow + RescanAgainAfter;
      while(true)
      {
         var state = await execution.Read(() => Check(files)).ConfigureAwait(false);
         if(state.IsClean)
            return state;
         if(DateTime.UtcNow > deadline)
         {
            Log.Verbose($"Rider hadn't taken in {state.Stale.Count + state.Absent.Count + state.Deleted.Count} of {files.Count} files after {ReloadTimeout.TotalSeconds} s: "
                      + $"{state.Stale.Count} stale, {state.Absent.Count} in no project, {state.Deleted.Count} deleted and still in their projects, "
                      + $"such as {string.Join(", ", state.Stale.Concat(state.Absent).Concat(state.Deleted).Take(3))}");
            return state;
         }

         if(DateTime.UtcNow > nextRescan && rescanned.Count > 0)
         {
            await Rescan(execution, rescanned).ConfigureAwait(false);
            nextRescan = DateTime.UtcNow + RescanAgainAfter;
         }

         await Task.Delay(ReloadPoll).ConfigureAwait(false);
      }
   }

   DiskState Check(IEnumerable<string> files, HashSet<string>? membershipOnly = null)
   {
      var stale = new List<string>();
      var absent = new List<string>();
      var deleted = new List<string>();
      foreach(var file in files)
      {
         Interruption.Current.CheckAndThrow();
         var projectFiles = ProjectFilesAt(file).ToList();
         if(!File.Exists(file))
         {
            if(projectFiles.Count > 0)
               deleted.Add(file);
         }
         else if(projectFiles.Any(it => it.IsMissing))
            stale.Add(file);
         else if(membershipOnly?.Contains(file) == true && projectFiles.Count > 0)
            continue;
         else if(PresentDocument(projectFiles) is not {} document)
            absent.Add(file);
         else if(!DiskText.Holds(file, document.GetText()))
            stale.Add(file);
      }

      return new DiskState(stale, absent, deleted);
   }

   /// <summary>
   ///   The files of <paramref name="changes"/> whose change Rider's project model hasn't registered: it still has the
   ///   last write time from before it (<see cref="CacheRepairs"/>).
   /// </summary>
   /// <remarks>
   ///   Only changes the watcher reported, once each: after Rider saves a file itself, the project model keeps the last
   ///   write time from before the save until a later change on disk reaches it, while its caches took the edit in from
   ///   the document. Taking the files a call names as well would rebuild such a file's caches at every call naming it.
   /// </remarks>
   IReadOnlyList<string> UnregisteredChanges(DiskChangeSet changes) =>
      changes.Files.Take(MaxChecked)
             .Where(File.Exists)
             .Where(file => ProjectFilesAt(file).Any(it => !it.IsMissing && it.LastWriteTimeUtc != File.GetLastWriteTimeUtc(file)))
             .ToList();

   IEnumerable<IProjectFile> ProjectFilesAt(string file) => _solution.FindProjectItemsByLocation(Parse(file)).OfType<IProjectFile>();

   /// <summary>For deletions use actual membership, including links. For additions use the containing sprojs.</summary>
   internal Dictionary<IProjectMark, string> AffectedProjects(DiskReport disk)
   {
      var projects = new Dictionary<IProjectMark, string>();
      foreach(var item in disk.Deleted.SelectMany(ProjectFilesAt))
         if(item.GetProject() is {} project) Add(project);
      if(disk.PendingAdditions.Count > 0)
         foreach(var project in _solution.GetAllProjects())
            if(!project.ProjectFileLocation.IsEmpty && disk.PendingAdditions.Any(it => Under(it, project.ProjectFileLocation.Directory.FullPath)))
               Add(project);
      return projects;

      void Add(IProject project)
      {
         if(project.GetProjectMark() is { IsSolutionFolder: false } mark) projects[mark] = project.ProjectFileLocation.FullPath;
      }
   }

   internal void Evaluated(IReadOnlyList<string> additions) =>
      _settled.Locked(it => it.AwaitingFirstCheck.ExceptWith(additions));

   static IDocument? PresentDocument(IEnumerable<IProjectFile> projectFiles) =>
      projectFiles.Where(it => !it.IsMissing)
                  .Select(it => it.ToSourceFiles().FirstOrDefault())
                  .FirstOrDefault(it => it != null)
                  ?.Document;

   /// <summary>
   ///   Whether a file is worth a reload and a wait: it was not left in <paramref name="settled"/> by an earlier
   ///   call, or it changed on disk since.
   /// </summary>
   bool IsUnsettled(Func<DiskSyncState, Dictionary<string, DateTime>> settled, string file) =>
      _settled.Locked(it => !settled(it).TryGetValue(file, out var time) || time != DiskTime(file));

   void Remember(IEnumerable<string> checkedFiles, DiskState state, IReadOnlyList<string> pending)
   {
      _settled.Locked(it =>
      {
         foreach(var file in checkedFiles)
         {
            it.AwaitingFirstCheck.Remove(file);
            it.Stale.Remove(file);
            it.Absent.Remove(file);
            it.Deleted.Remove(file);
         }

         foreach(var file in state.Stale)
            it.Stale[file] = DiskTime(file);

         foreach(var file in state.Absent)
            it.Absent[file] = DiskTime(file);

         foreach(var file in state.Deleted)
            it.Deleted[file] = DateTime.MinValue;

         it.AwaitingFirstCheck.UnionWith(pending);
      });
   }

   static DateTime DiskTime(string file) =>
      File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;

   static VirtualFileSystemPath Parse(string path) =>
      VirtualFileSystemPath.Parse(path, InteractionContext.SolutionContext);
}

/// <summary>
///   Differences after disk sync, including files an edit needs Rider to load or stop listing, and
///   the paths of any rescan Rider's frontend didn't answer in time.
/// </summary>
public sealed class DiskReport
{
   public DiskReport(IReadOnlyList<string> stale, IReadOnlyList<string> absent, IReadOnlyList<string> deleted, IReadOnlyList<string> unansweredRescan) =>
      (Stale, Absent, Deleted, UnansweredRescan) = (stale, absent, deleted, unansweredRescan);

   public IReadOnlyList<string> Stale { get; }

   public IReadOnlyList<string> Absent { get; }

   public IReadOnlyList<string> Deleted { get; }

   internal IReadOnlyList<string> PendingAdditions { get; set; } = [];
   internal IReadOnlyList<string> AffectedProjects { get; set; } = [];
   internal bool NeedsReload => Deleted.Count > 0 || PendingAdditions.Count > 0;

   /// <summary>
   ///   The paths of the disk sync's last request to Rider's frontend to rescan them, if the frontend didn't answer it in
   ///   time: it is busy, and hasn't taken them in. None when it answered.
   /// </summary>
   public IReadOnlyList<string> UnansweredRescan { get; }
}

internal sealed class DiskState
{
   public static readonly DiskState Clean = new DiskState([], [], []);

   public DiskState(IReadOnlyList<string> stale, IReadOnlyList<string> absent, IReadOnlyList<string> deleted) =>
      (Stale, Absent, Deleted) = (stale, absent, deleted);

   public IReadOnlyList<string> Stale { get; }

   public IReadOnlyList<string> Absent { get; }

   public IReadOnlyList<string> Deleted { get; }

   public bool IsClean => Stale.Count == 0 && Absent.Count == 0 && Deleted.Count == 0;

   public DiskState Without(IReadOnlyCollection<string> files) =>
      new DiskState(Stale.Except(files).ToList(), Absent.Except(files).ToList(), Deleted.Except(files).ToList());

   public DiskState With(DiskState other) =>
      new DiskState(Stale.Concat(other.Stale).ToList(), Absent.Concat(other.Absent).ToList(), Deleted.Concat(other.Deleted).ToList());
}
