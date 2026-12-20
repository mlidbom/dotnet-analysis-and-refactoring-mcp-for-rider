namespace Shapes.OverloadRenames;

/// <summary>Fires at <see cref="IKiln.FireAt(int)"/>, or glazed at <see cref="IKiln.FireAt(int, Glaze)"/>.</summary>
public interface IKiln
{
   int FireAt(int degrees);
   int FireAt(int degrees, Glaze glaze);
}
