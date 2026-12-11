namespace Shapes;

public sealed partial class Swatch
{
   /// <summary>
   ///   A tint of a swatch, nested in it and declared in two parts: this one, in a file named after both types, and the
   ///   one the Shapes project's source generator writes, with Depth.
   /// </summary>
   public sealed partial class Tint
   {
      public string Name { get; } = "pale";
   }
}
