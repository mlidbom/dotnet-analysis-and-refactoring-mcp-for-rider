namespace Shapes.Drawing.FailuresAfterAnEdit;

/// <summary>
///   Its methods are renamed by one batch whose first rename's save fails, as the specification's call asks: Rider applies
///   the first, and the second isn't attempted.
/// </summary>
public static class Toaster
{
  public static int Toast() => 1;

  public static int Pop() => 2;
}
