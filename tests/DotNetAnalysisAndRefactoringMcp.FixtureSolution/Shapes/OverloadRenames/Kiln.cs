namespace Shapes.OverloadRenames;

public class Kiln : IKiln
{
   public int FireAt(int degrees) => degrees;
   public int FireAt(int degrees, Glaze glaze) => degrees + 1;
   public int Cool(int minutes) => minutes;
   public int Vent() => 0;

   /// <summary>Fired as <see cref="FireAt(int)"/> fires one piece.</summary>
   public sealed class Batch;
}
