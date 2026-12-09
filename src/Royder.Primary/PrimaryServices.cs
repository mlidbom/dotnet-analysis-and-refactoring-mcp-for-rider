using Royder.Primary.Hosting;
using Royder.Primary.Transport;
using Royder.Primary.Worktrees;

namespace Royder.Primary;

/// <summary>
///   The primary's components as its container wires them: what answers MCP requests and <c>/health</c>, and the
///   Riders it answers them with. The process adds its public port, the control pipe and logging.
/// </summary>
/// <remarks>The specifications wire the primary with it too, with stand-ins for the Riders.</remarks>
static class PrimaryServices
{
   /// <summary>
   ///   Adds the primary's components, configured by <paramref name="settings"/>, reaching the Riders with
   ///   <paramref name="http"/>. Reads the pinned catalog at once, so that a catalog of another build fails before the
   ///   primary takes over the public port.
   /// </summary>
   /// <remarks>
   ///   The container also needs the <see cref="PreviousPrimary"/>, which comes with the public port, and an
   ///   <see cref="IHostApplicationLifetime"/>.
   /// </remarks>
   public static IServiceCollection AddPrimary(this IServiceCollection services, PrimarySettings settings, HttpClient http)
   {
      services.AddSingleton(settings);
      services.AddSingleton(settings.Rider);
      services.AddSingleton(new ToolCatalog(settings.CatalogFile, settings.Rider.ToolsBuild));
      services.AddSingleton(new WorktreeJournal(settings.Rider.ProfileDirectory));
      services.AddSingleton(http);
      services.AddSingleton(TimeProvider.System);
      services.AddSingleton<PrivateRiderBasePort>();
      services.AddSingleton<OrdinaryRiders>();
      services.AddSingleton<RiderReadiness>();
      services.AddSingleton<IPrivateRider>(_ => new SharedRiderHost(settings.Rider, http));
      services.AddSingleton<ManagedWorktrees>();
      services.AddHostedService(it => it.GetRequiredService<ManagedWorktrees>());
      services.AddSingleton<PrimaryToolCatalog>();
      services.AddSingleton<LateEditOutcomes>();
      services.AddSingleton<PrimaryRequests>();
      services.AddSingleton<ToolCatalogEvents>();
      services.AddHostedService(it => it.GetRequiredService<ToolCatalogEvents>());
      return services;
   }

   /// <summary>The client the primary reaches Riders with: no proxy and no redirects, on loopback ports.</summary>
   public static HttpClient RiderClient()
   {
#pragma warning disable CA2000 //review: the HttpClient owns its handler and disposes of it with itself, a hand-over to a constructor that the analyzer can't follow.
      return new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(150) };
#pragma warning restore CA2000
   }
}
