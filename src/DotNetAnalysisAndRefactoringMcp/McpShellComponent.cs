using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using JetBrains.Application;
using JetBrains.Application.Parts;
using JetBrains.Lifetimes;
using JetBrains.Util;
using Newtonsoft.Json.Linq;
using DotNetAnalysisAndRefactoringMcp.Swapping;
using DotNetAnalysisAndRefactoringMcp.Threading;
using DotNetAnalysisAndRefactoringMcp.Tools;

namespace DotNetAnalysisAndRefactoringMcp;

[ShellComponent(Instantiation.ContainerAsyncAnyThreadSafe)]
public class McpShellComponent : IDisposable
{
   const int DefaultPort = 23751;
   const int MaxPortAttempts = 10;
   readonly ICriticalSection _serverChanges = new CriticalSection();
   volatile McpHttpServer _server;
   bool _disposed;
   readonly ILogger _logger;
   readonly SwappableTools _swappableTools;
   readonly int _primaryPort;

   public int Port => _server?.Port ?? 0;

   public McpShellComponent(Lifetime lifetime, ILogger logger, SwappableTools swappableTools)
   {
      _logger = logger;
      _swappableTools = swappableTools;
      var basePort = GetPort();
      _primaryPort = basePort;

      // Try to bind the primary port; if taken, try subsequent ports
      for(var attempt = 0; attempt < MaxPortAttempts; attempt++)
      {
         var tryPort = basePort + attempt;
         try
         {
            StartServer(tryPort);

            if(_server.IsPrimary)
               _logger.Info($"MCP primary server started on port {tryPort}");
            else
               _logger.Info($"MCP peer server started on port {tryPort} (primary on {basePort})");

#pragma warning disable CA2000 //review: OnTermination disposes the watchdog timer when Rider ends the shell lifetime.
            lifetime.OnTermination(new Timer(_ => Watchdog(), null, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(30)));
#pragma warning restore CA2000

            break;
         }
         catch(HttpListenerException ex)
         {
            // The port is taken, by another Rider's server or anything else: the next one is tried.
            if(attempt == MaxPortAttempts - 1)
               _logger.Error(ex, $"Failed to bind any port in range {basePort}-{tryPort} for MCP server");
            else
               _logger.Info($"Port {tryPort} unavailable, trying next...");
         }
      }

      swappableTools.Swapped += OnToolsSwapped;
      lifetime.OnTermination(() => swappableTools.Swapped -= OnToolsSwapped);
      lifetime.OnTermination(this);
   }

   void StartServer(int port)
   {
      var previous = _server;
      var server = new McpHttpServer(port, _primaryPort, _logger, _swappableTools);
      try
      {
         server.Start();
         previous?.TransferRegistrationsTo(server);
         _server = server;
      }
      catch
      {
         server.Dispose();
         throw;
      }

      previous?.Dispose();
   }

   /// <summary>The tools build served changed: <see cref="McpHttpServer.ToolsSwapped"/>.</summary>
   void OnToolsSwapped() => _server?.ToolsSwapped();

   public void RegisterSolution(McpServerComponent solution) => _server?.RegisterSolution(solution);

   public void UnregisterSolution(McpServerComponent solution) => _server?.UnregisterSolution(solution);

   public void Dispose()
   {
      _serverChanges.Locked(() => _disposed = true);
      _server?.Dispose();
      _logger.Info("MCP server stopped");
   }

   void WatchdogPing()
   {
      var server = _server;
      if(server == null) return;

      // For peers: check if the primary is still alive; if not, try to take over
      if(!server.IsPrimary)
      {
         TryPromoteToPrimary(server);
         return;
      }

      // For primary: verify own listener is responsive
      try
      {
         PingServer(server.Port);
      }
      catch(Exception ex) when(ex is WebException or IOException)
      {
         _logger.Warn($"MCP server health check failed: {ex.Message} — triggering restart");
         server.Restart();
      }
   }

   /// <summary>The watchdog timer's callback: a thread entry, where anything that escapes ends Rider's backend.</summary>
   void Watchdog()
   {
      try
      {
         WatchdogPing();
      }
#pragma warning disable CA1031 //review: the watchdog timer reports failures, including failed takeovers, to the log. An escape would end Rider's backend.
      catch(Exception exception)
      {
         ToolFailure.Logged(exception, "the MCP server's watchdog");
      }
#pragma warning restore CA1031
   }

   /// <summary>
   /// For peer instances: checks if the primary port is available and attempts
   /// to take it over, becoming the new primary.
   /// </summary>
   void TryPromoteToPrimary(McpHttpServer peer)
   {
      try
      {
         // Check if the primary is still responding
         PingServer(_primaryPort);
         // Primary is alive — stay as peer
      }
      catch(Exception unreachable) when(unreachable is WebException or IOException)
      {
         // Primary is unreachable — try to take over
         _logger.Info($"Primary on port {_primaryPort} is unreachable — attempting to take over");

         _serverChanges.Locked(() =>
         {
            if(_disposed || _server != peer) return;
            StartServer(_primaryPort);
            _logger.Info($"Promoted to primary on port {_primaryPort} (was peer on {peer.Port})");
         });
      }
   }

   static void PingServer(int port)
   {
      var url = new Uri($"http://127.0.0.1:{port}/");
      var request = (HttpWebRequest)WebRequest.Create(url);
      request.Method = "POST";
      request.ContentType = "application/json";
      request.Timeout = 5000;

      var body = Encoding.UTF8.GetBytes(
         "{\"jsonrpc\":\"2.0\",\"id\":0,\"method\":\"internal/status\",\"params\":{}}");
      request.ContentLength = body.Length;
      using(var stream = request.GetRequestStream())
         stream.Write(body, 0, body.Length);

      using(var response = (HttpWebResponse)request.GetResponse())
      using(var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
         reader.ReadToEnd();
   }

   static int GetPort()
   {
      var envPort = Environment.GetEnvironmentVariable("DOTNET_ANALYSIS_AND_REFACTORING_MCP_PORT");
      if(!string.IsNullOrEmpty(envPort) && int.TryParse(envPort, out var port))
         return port;

      var installedPrimarySettings = RoyderFolder.InstalledPrimarysSettings;
      if(!File.Exists(installedPrimarySettings)) return DefaultPort;
      var settings = JObject.Parse(File.ReadAllText(installedPrimarySettings));
      var desktopPort = (int?)settings.GetValue("desktopPort", StringComparison.OrdinalIgnoreCase) ?? DefaultPort;
      if(desktopPort < 1 || desktopPort > 65536 - MaxPortAttempts)
         throw new InvalidDataException($"Invalid desktopPort in {installedPrimarySettings}: {desktopPort}");
      return desktopPort;
   }
}
