using Shapes.Drawing.Moving.Natives;

namespace Shapes.Drawing.Moving;

/// <summary>Uses <see cref="OpenedProcess"/> from another namespace, so that a move of it changes this file's using.</summary>
public static class OpenedProcessUser
{
  public static void OpenThisProcess()
  {
    using var opened = new OpenedProcess(Environment.ProcessId);
  }
}
