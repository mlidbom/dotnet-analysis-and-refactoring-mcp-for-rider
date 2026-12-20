using System;
using System.Threading.Tasks;

namespace Glazes;

public static class GlazeExtensions
{
   extension(string glaze)
   {
      public Task<TResult> ApplyAsync<TResult>(Func<string, Task<TResult>> apply) => apply(glaze);
      public Task<TResult> RequireAsync<TResult>(Func<string, Task<TResult>> apply) where TResult : notnull => apply(glaze);
   }
}
