namespace Shapes.ExtensionRenames;

/// <summary>Mounts, trims and shows prints, as <see cref="PrintExtensions.Display"/> does.</summary>
public static class PrintExtensions
{
   extension(Print @this)
   {
      public Print Mount() => @this;
      public Print Mount(PrintFrame frame) => @this;
      public int Trim(int margin, int height = 10) => height - margin;
      public int Trim(double margin) => (int)margin;
      public Print Hang() => @this;
      public Print Display(PrintFrame frame) => @this;
      public int Shade(int tone = 2) => tone;
   }
}
