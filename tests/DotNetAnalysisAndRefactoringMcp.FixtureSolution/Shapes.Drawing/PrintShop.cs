using Shapes.ExtensionRenames;

namespace Shapes.Drawing;

public static class PrintShop
{
   public static Func<Print, int> Darken => it => it.Shade(tone: 3);

   public static int Cut(Print print) =>
      print.Trim(margin: 1) + PrintExtensions.Trim(print, height: 7, margin: 2)
    + print.Trim(margin: 3.5);
}
