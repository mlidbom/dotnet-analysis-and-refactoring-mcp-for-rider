namespace Shapes.Web;

public sealed class PictureFrame : WebFrame
{
   public int LabelLength() => Label().Length;
   public int CaptionLength() => Caption().Length;
   public int TextLength() => Show("text").Length;
}
