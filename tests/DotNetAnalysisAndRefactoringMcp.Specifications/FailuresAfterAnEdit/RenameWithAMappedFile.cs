using System.IO.MemoryMappedFiles;
using System.Text;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.FailuresAfterAnEdit;

/// <summary>
///   A base and override in different files. Windows won't let Rider truncate the base's file
///   while a view of it is mapped. Its safe write first copies it to a file ending in <c>~</c>.
/// </summary>
sealed class RenameWithAMappedFile
{
   public string Answer { get; }
   public string FilePath { get; }
   public string Original { get; }
   public string Renamed => Original.Replace("Height()", "Elevation()", StringComparison.Ordinal);
   public byte[] Bytes { get; }
   public string Override { get; }
   public string Source { get; }
   public bool BackupExists { get; }

   public RenameWithAMappedFile(TheSandboxWithTheFixtureSolution sandbox, string prefix, bool keepMapped, Action<string>? afterRelease = null)
   {
      const string folder = "Shapes.Drawing/FailuresAfterAnEdit";
      const string ns = "Shapes.Drawing.FailuresAfterAnEdit";
      FilePath = sandbox.PathOf($"{folder}/{prefix}Base.cs");
      var derived = sandbox.PathOf($"{folder}/{prefix}Derived.cs");
      Original = $"namespace {ns};\r\npublic abstract class {prefix}Base {{ public abstract int Height(); }}\r\n";
      var implementation = $"namespace {ns};\npublic class {prefix}Derived : {prefix}Base {{ public override int Height() => 3; }}\n";
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(() =>
      {
         File.WriteAllText(FilePath, Original, Encoding.UTF8);
         File.WriteAllText(derived, implementation);
      });
      sandbox.McpServer.CallTool("get_file_errors", new { filePaths = new[] { FilePath, derived } });
      var rename = new { symbolName = $"{ns}.{prefix}Base.Height", newName = "Elevation" };
      var next = new { symbolName = $"{ns}.{prefix}Derived", newName = "Later" };
      Answer = WhileMapped(keepMapped, afterRelease, () => sandbox.McpServer.CallTool("rename_symbol", new { renames = keepMapped ? new[] { rename, next } : [rename] }));
      Bytes = File.ReadAllBytes(FilePath);
      Override = File.ReadAllText(derived);
      BackupExists = File.Exists(FilePath + "~");
      Source = sandbox.McpServer.CallTool("get_symbol_source", new { symbolName = $"{ns}.{prefix}Base" });
   }

   string WhileMapped(bool keepMapped, Action<string>? afterRelease, Func<string> rename)
   {
      using var stream = File.Open(FilePath, FileMode.Open, FileAccess.Read, keepMapped ? FileShare.ReadWrite : FileShare.ReadWrite | FileShare.Delete);
      using var mapping = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true);
      using var view = mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
      if(keepMapped) return rename();

      using var watcher = new FileSystemWatcher(Path.GetDirectoryName(FilePath)!, Path.GetFileName(FilePath) + "~");
      var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      watcher.Created += (_, _) => started.TrySetResult();
      watcher.EnableRaisingEvents = true;
      var release = ReleaseAfterTheWriteBegins();
      var answer = rename();
      release.GetAwaiter().GetResult();
      return answer;

      async Task ReleaseAfterTheWriteBegins()
      {
         await started.Task.WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
         await Task.Delay(150).ConfigureAwait(false);
         view.Dispose();
         mapping.Dispose();
         afterRelease?.Invoke(FilePath);
      }
   }
}
