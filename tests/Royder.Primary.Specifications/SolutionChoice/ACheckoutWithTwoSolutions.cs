using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

namespace Royder.Primary.Specifications.SolutionChoice;

/// <summary>
///   A checkout with two solutions, as a repository with a cfproj has: <see cref="TheRootSolution"/> at its root, and
///   <see cref="TheServerSolution"/> in the folder of the project <c>Server</c>, which it lists. With nothing of the
///   checkout open, the primary opens the server's solution for a file of that project, its folder holding the file
///   more closely (<c>SolutionFit</c>).
/// </summary>
public abstract class ACheckoutWithTwoSolutions : APrimaryWithStandInRiders
{
   protected override bool ChangesTheRepositories => true;

   protected string TheRootSolution => GitRepositories.SolutionOf(Repositories.Named);
   protected string TheServerSolution => Path.Combine(TheServersFolder, "Server.slnx");
   protected string AFileOfTheServer => Path.Combine(TheServersFolder, "Handler.cs");
   string TheServersFolder => Path.Combine(Repositories.Named, "Server");

   /// <summary>Whether <see cref="TheRootSolution"/> lists the server's project too, as a repository's solution of everything does.</summary>
   protected virtual bool TheRootSolutionListsTheServer => true;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      Directory.CreateDirectory(TheServersFolder);
      await File.WriteAllTextAsync(Path.Combine(TheServersFolder, "Server.csproj"), """<Project Sdk="Microsoft.NET.Sdk" />""");
      await File.WriteAllTextAsync(AFileOfTheServer, "");
      await File.WriteAllTextAsync(TheServerSolution, """<Solution><Project Path="Server.csproj" /></Solution>""");
      await File.WriteAllTextAsync(TheRootSolution, TheRootSolutionListsTheServer
                                                       ? """
                                                         Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Server", "Server\Server.csproj", "{6F1D2B6C-0D3A-4C1E-9A57-1B2C3D4E5F60}"
                                                         EndProject
                                                         """
                                                       : "");
   }

   /// <summary>The primary's answer to a call to <c>find_usages</c> at <see cref="AFileOfTheServer"/>, naming <paramref name="solution"/> or no solution.</summary>
   protected Task<ToolAnswer> CallNamingAFileOfTheServer(string? solution = null)
   {
      var arguments = new JObject { ["filePath"] = AFileOfTheServer, ["line"] = 1, ["column"] = 1 };
      if(solution != null) arguments["solutionName"] = solution;
      return Call("find_usages", arguments);
   }

   /// <summary>
   ///   The answer refusing a call for <paramref name="refused"/> while the checkout's <paramref name="served"/> is open
   ///   in the private Rider, or, <paramref name="opening"/>, being opened there.
   /// </summary>
   protected static ToolAnswer RefusedWhileTheCheckoutServes(string served, string refused, bool opening) =>
      new($"This worktree {(opening ? "is opening" : "serves")} '{served}' in Royder's private Rider, which serves one solution of a worktree at a time. "
        + $"Pass '{served}' as solutionName, or call close_worktree with solutionPath '{served}' first to open '{refused}'.", IsError: true);

   protected static ToolAnswer AnsweredByThePrivateRiderFor(string solution) => new($"The private Rider answered find_usages for {solution}", IsError: false);
}
