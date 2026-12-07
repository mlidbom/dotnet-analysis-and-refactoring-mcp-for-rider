namespace Shapes.Drawing.Moving;

/// <summary>Uses <see cref="Shelf{TItem}"/>, so that moving it gives this file a using of its new namespace.</summary>
public static class ShelfUser
{
  public static int OneOnAShelf(double length)
  {
    var shelf = new Shelf<double>();
    shelf.Put(length);
    return shelf.Count;
  }
}
