using System.Runtime.InteropServices;

namespace Shapes.Drawing.Moving.Natives;

/// <summary>
///   A partial class with <c>[LibraryImport]</c> methods, whose bodies .NET's LibraryImport source generator writes in a
///   part of the class of its own, which the specifications move to another namespace.
/// </summary>
public sealed partial class OpenedProcess : IDisposable
{
  readonly nint _handle;

  public OpenedProcess(int processId) => _handle = OpenProcess(0x1000, false, processId);

  public void Dispose() => CloseHandle(_handle);

  [LibraryImport("kernel32.dll")]
  private static partial nint OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

  [LibraryImport("kernel32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static partial bool CloseHandle(nint handle);
}
