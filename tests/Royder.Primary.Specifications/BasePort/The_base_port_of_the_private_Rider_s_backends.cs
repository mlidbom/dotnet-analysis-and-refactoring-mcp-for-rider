using System.Net;
using System.Text;
using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.BasePort;

/// <summary>
///   The base port of the private Rider's backends, the settings' <c>backendMcpPort</c>, which the primary holds once it
///   has opened a worktree there: each backend is then a peer, serving its own solution at a port of its own. A backend
///   asks it what a peer asks its cluster's primary.
/// </summary>
public class The_base_port_of_the_private_Rider_s_backends : APrimaryWithStandInRiders
{
   const int ABackendsPort = 34567;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   /// <summary>The HTTP address of the base port, at which a backend asks the cluster's primary.</summary>
   Uri TheBasePortsAddress => new($"http://127.0.0.1:{PrivateRider.BasePort}/");

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await CallNamingAFileIn(Repositories.Named);
   }

   /// <summary>The base port's answer to the JSON-RPC <paramref name="method"/>, asked as a backend asks it.</summary>
   async Task<JObject> Asked(string method, JObject? parameters = null)
   {
      using var http = new HttpClient();
      var request = new JObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters ?? [] };
      using var content = new StringContent(request.ToString(), Encoding.UTF8, "application/json");
      using var response = await http.PostAsync(TheBasePortsAddress, content);
      return JObject.Parse(await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync());
   }

   /// <summary>
   ///   The error with which http.sys refuses a server of a backend that tries to listen on the port, as a backend's
   ///   server listens: null if it isn't refused.
   /// </summary>
   int? TheRefusalOfABackendsServer()
   {
      using var listener = new HttpListener();
      listener.Prefixes.Add(TheBasePortsAddress.AbsoluteUri);
      try { listener.Start(); }
      catch(HttpListenerException refused) { return refused.ErrorCode; }
      return null;
   }

   /// <summary>183, ERROR_ALREADY_EXISTS: the port's prefix conflicts with the primary's registration in http.sys.</summary>
   [XF] public void a_backend_that_tries_to_listen_on_it_is_refused_by_http_sys_as_by_another_backend_s_server() =>
      TheRefusalOfABackendsServer().Must().Be(183);

   public class when_asked_its_status : The_base_port_of_the_private_Rider_s_backends
   {
      JObject _status = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         _status = (JObject)(await Asked("internal/status"))["result"]!;
      }

      [XF] public void it_answers_as_the_cluster_s_primary_on_the_base_port_in_the_primary_s_process() =>
         new { Role = (string?)_status["role"], Port = (int?)_status["port"], Pid = (int?)_status["pid"] }
            .Must().Be(new { Role = (string?)"primary", Port = (int?)PrivateRider.BasePort, Pid = (int?)Environment.ProcessId });
   }

   public class when_a_backend_registers_its_solution : The_base_port_of_the_private_Rider_s_backends
   {
      JObject _registered = null!;
      protected JObject Status { get; private set; } = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         _registered = await Asked("internal/register", new JObject
         {
            ["port"] = ABackendsPort, ["solutionName"] = "Solution", ["solutionPath"] = TheSolution, ["tools"] = new JArray()
         });
         await AfterTheRegistration();
         Status = (JObject)(await Asked("internal/status"))["result"]!;
      }

      protected virtual Task AfterTheRegistration() => Task.CompletedTask;

      [XF] public void it_answers_ok() => _registered["result"]!.Must().Satisfy(it => (bool?)it["ok"] == true);

      [XF] public void its_status_lists_the_solution_with_the_backend_s_port_as_a_peer_s() =>
         Status["solutions"]!.ToString().Must().Be(new JArray(new JObject
         {
            ["name"] = "Solution", ["path"] = TheSolution, ["port"] = ABackendsPort, ["local"] = false
         }).ToString());

      public class and_deregisters_it : when_a_backend_registers_its_solution
      {
         protected override Task AfterTheRegistration() => Asked("internal/deregister", new JObject { ["solutionPath"] = TheSolution });

         [XF] public void its_status_lists_no_solution() => Status["solutions"]!.Must().Satisfy(it => !it.HasValues);
      }
   }
}
