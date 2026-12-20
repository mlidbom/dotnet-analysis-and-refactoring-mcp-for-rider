using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using Royder.Primary.Hosting;
using Royder.Primary.Specifications.Harness.StandIns;
using Royder.Primary.Transport;
using Royder.Primary.Worktrees;
using Xunit;

namespace Royder.Primary.Specifications.Harness;

/// <summary>
///   A primary wired as it serves, by <see cref="PrimaryServices.AddPrimary"/>, with stand-ins for what can't run in a
///   specification: the desktop Riders and the private Rider. It trusts some of a folder of Git repositories.
/// </summary>
/// <remarks>
///   A context changes <see cref="Settings"/> or <see cref="Catalog"/> in its constructor. The primary reads them and
///   starts as the specification's lifetime starts (<see cref="InitializeAsync"/>), and a context then acts in its own
///   override of it.
/// </remarks>
public abstract class APrimaryWithStandInRiders : IAsyncLifetime
{
   const string TheToolsBuild = "primary-0123456789abcdef";
   const string TheStagedHost = "the packaged host's hash";

   readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("royder-primary-");
   readonly HttpClient _http = PrimaryServices.RiderClient();
   GitRepositories? _repositoryCopy;
   IHost? _primary;
   Task? _stopping;

   protected APrimaryWithStandInRiders()
   {
      DesktopRiders = new StandInDesktopRider();
      PrivateRider = new StandInPrivateRider(TheToolsBuild, TheStagedHost);
      Directory.CreateDirectory(InTheFolder("profile"));
      Settings = new JsonObject
      {
         ["catalogFile"] = InTheFolder("catalog.json"),
         ["rider"] = new JsonObject
         {
            ["profileDirectory"] = InTheFolder("profile"), ["riderHome"] = InTheFolder("rider"), ["assetsDirectory"] = InTheFolder("assets"),
            ["toolsBuild"] = TheToolsBuild, ["remoteDevPort"] = 24931
         }
      };
      Catalog = new JObject
      {
         ["build"] = TheToolsBuild, ["host"] = TheStagedHost,
         ["tools"] = new JArray(ATool.WithASolutionSelector("list_solutions", "The Rider's own description of list_solutions."),
                                ATool.WithASolutionSelector("find_usages", "As the pinned catalog defines it."),
                                TheToolWithoutASolutionSelector),
         ["initialize"] = new JObject { ["serverInfo"] = new JObject { ["name"] = "dotnet-analysis-and-refactoring" } }
      };
   }

   /// <summary>A tool of the pinned catalog that takes no solution selector.</summary>
   protected static JObject TheToolWithoutASolutionSelector => new()
   {
      ["name"] = "describe_royder", ["description"] = "A tool of no solution.",
      ["inputSchema"] = new JObject { ["type"] = "object", ["properties"] = new JObject { ["topic"] = new JObject { ["type"] = "string" } } }
   };

   /// <summary>A specification that changes Git or its files gets a copy of the assembly's repositories.</summary>
   protected virtual bool ChangesTheRepositories => false;
   private protected GitRepositories Repositories { get; private set; } = null!;
   private protected StandInDesktopRider DesktopRiders { get; }
   private protected StandInPrivateRider PrivateRider { get; }
   private protected WorktreeWarnings Warnings { get; } = new();

   /// <summary>The time of day the primary goes by, which a specification can move ahead.</summary>
   private protected MovableClock Clock { get; } = new();

   /// <summary>The primary's settings as its file will hold them: trusting <see cref="GitRepositories.Named"/> and the checkouts directly in <see cref="GitRepositories.FolderOfRepositories"/>.</summary>
   protected JsonObject Settings { get; }

   /// <summary>The pinned catalog as its file will hold it, as a capture writes it.</summary>
   protected JObject Catalog { get; }

   string SettingsFile => InTheFolder("settings.json");

   private protected PrimaryRequests Requests => _primary!.Services.GetRequiredService<PrimaryRequests>();

   public virtual async ValueTask InitializeAsync()
   {
      var template = (await TestContext.Current.GetFixture<GitRepositories>())!;
      if(ChangesTheRepositories) _repositoryCopy = template.CopyTo(InTheFolder("repositories"));
      Repositories = _repositoryCopy ?? template;
      Settings["repositories"] = new JsonArray(Repositories.Named);
      Settings["repositoryFolders"] = new JsonArray(Repositories.FolderOfRepositories);
      Settings["desktopPort"] = DesktopRiders.Port;
      Settings["rider"]!["backendMcpPort"] = PrivateRider.BasePort;
      await File.WriteAllTextAsync((string)Settings["catalogFile"]!, Catalog.ToString());
      WriteTheSettings();
      var primary = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
      primary.Services.AddPrimary(PrimarySettings.Read(SettingsFile), _http);
      primary.Services.AddSingleton<IPrivateRider>(PrivateRider);
      primary.Services.AddSingleton<ILogger<ManagedWorktrees>>(Warnings);
      primary.Services.AddSingleton<TimeProvider>(Clock);
      primary.Services.AddSingleton(PreviousPrimary.None);
      _primary = primary.Build();
      await _primary.StartAsync();
   }

   /// <summary>Writes <see cref="Settings"/> to the primary's settings file, which it reads the trusted repositories from at each use.</summary>
   protected void WriteTheSettings() => File.WriteAllText(SettingsFile, Settings.ToJsonString());

   /// <summary>The primary's answer to a call to <paramref name="tool"/> with <paramref name="arguments"/>.</summary>
   protected async Task<ToolAnswer> Call(string tool, JObject arguments)
   {
      var answer = await Answer("tools/call", new JObject { ["name"] = tool, ["arguments"] = arguments });
      return new ToolAnswer((string)answer.SelectToken("result.content[0].text")!, (bool)answer.SelectToken("result.isError")!);
   }

   /// <summary>
   ///   The texts of the primary's answer to a call to <paramref name="tool"/> with <paramref name="arguments"/>, in order:
   ///   the answer's own, and any the primary added after it, each a text block of its own.
   /// </summary>
   protected async Task<string[]> TextsOfTheAnswerTo(string tool, JObject arguments)
   {
      var answer = await Answer("tools/call", new JObject { ["name"] = tool, ["arguments"] = arguments });
      return [.. answer.SelectToken("result.content")!.Select(it => (string)it["text"]!)];
   }

   /// <summary>
   ///   The texts of the first answer to <paramref name="call"/>, repeated, with a block after its own, as the primary
   ///   adds the late outcome of an edit: it records the outcome a moment after Rider answers the edit.
   /// </summary>
   protected static async Task<string[]> TheFirstAnswerWithABlockAdded(Func<Task<string[]>> call)
   {
      var waited = System.Diagnostics.Stopwatch.StartNew();
      while(true)
      {
         var texts = await call();
         if(texts.Length > 1) return texts;
         if(waited.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException($"No answer had a block added in 15 seconds. The last: {string.Join(" | ", texts)}");
         await Task.Delay(100);
      }
   }

   /// <summary>The primary's answer to a call to <c>find_usages</c> at a file of <paramref name="checkout"/>.</summary>
   protected Task<ToolAnswer> CallNamingAFileIn(string checkout) => Call("find_usages", new JObject { ["filePath"] = GitRepositories.FileIn(checkout), ["line"] = 1, ["column"] = 1 });

   /// <summary>The primary's answer to <c>tools/list</c>: the tools it lists.</summary>
   protected async Task<JArray> ListedTools() => (JArray)(await Answer("tools/list"))["result"]!["tools"]!;

   /// <summary>The primary's answer to <c>GET /health</c>.</summary>
   protected async Task<JObject> Health() => (await Requests.Health(CancellationToken.None)).Json;

   async Task<JObject> Answer(string method, JObject? parameters = null) =>
      (await Requests.Answer(new JObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters ?? [] }, CancellationToken.None))!;

   /// <summary>Waits until <paramref name="condition"/> holds, as for what the primary does on its own once a second, such as closing idle projects.</summary>
   protected static async Task Until(Func<bool> condition, string what)
   {
      var waited = System.Diagnostics.Stopwatch.StartNew();
      while(!condition())
      {
         if(waited.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException($"Waited 15 seconds for {what}.");
         await Task.Delay(50);
      }
   }

   string InTheFolder(string relativePath) => Path.Combine(_folder.FullName, relativePath);

   protected Task StopThePrimary() => _stopping ??= _primary!.StopAsync();

   public async ValueTask DisposeAsync()
   {
      try
      {
         using var http = _http;
         await using var privateRider = PrivateRider;
         await using var desktopRiders = DesktopRiders;
         using var primary = _primary;
         desktopRiders.AnswersItsHeldCalls();
         privateRider.AnswersItsHeldCalls();
         // Past the time a call whose answer the primary lost may still run in Rider, which its stop waits out.
         Clock.MovesAhead(TimeSpan.FromMinutes(3));
         if(primary != null) await StopThePrimary();
      }
      finally
      {
         _repositoryCopy?.Dispose();
         _folder.Delete(recursive: true);
      }
   }
}
