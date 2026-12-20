namespace Shapes.Drawing.Renaming;

public class MeasuringStick : GraduatedScale
{
   public int Length() => Measure() + this.Measure();
   public int Reading() => Read();
}
