using Glazes;

namespace Shapes.Web;

public static class GlazedPicture
{
   public static Task<string?> CaptionAsync(Func<string, Task<string?>> apply) => "clear".ApplyAsync(apply);
   public static Task<T> PaintAsync<T>(Func<string, Task<T>> apply) => "clear".ApplyAsync(apply);
   public static Task<string?> TitleAsync(Func<string, Task<string?>> apply) => "blue".ApplyAsync<string?>(apply);
}
