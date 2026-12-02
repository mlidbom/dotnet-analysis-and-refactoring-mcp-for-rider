namespace Shapes.Drawing.Lookups;

/// <summary>Measures a list of names.</summary>
public static class SizeLookup
{
   public static (int Size, bool Exact) Measure(IReadOnlyList<string> names) => (names.Count, true);

   public static int SizeOf(IReadOnlyList<string> names) => Measure(names).Size;
}
