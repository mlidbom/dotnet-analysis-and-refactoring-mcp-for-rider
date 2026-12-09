// What the waits the standalone primary and the development tools end by closing throw, on this machine's .NET:
// Socket.Accept (PublicPort.Accept), HttpListener.GetContextAsync (PrivateRiderBasePort.Answering), and a cancelled read
// of an HTTP response's lines (ServerEvents.ReadTheLines). README.md beside it has the results.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")] // Socket.DuplicateAndClose, as the primary hands its port over.

Console.WriteLine($".NET {Environment.Version}");

Describe("Socket.Accept waiting, socket disposed by another thread", () =>
{
   var socket = Listening();
   new Thread(() => { Thread.Sleep(300); socket.Dispose(); }).Start();
   socket.Accept();
});
Describe("Socket.Accept called after Dispose", () =>
{
   var socket = Listening();
   socket.Dispose();
   socket.Accept();
});
Describe("Socket.Accept waiting, socket DuplicateAndClose'd by another thread", () =>
{
   var socket = Listening();
   new Thread(() => { Thread.Sleep(300); socket.DuplicateAndClose(Environment.ProcessId); }).Start();
   socket.Accept();
});
Describe("Socket.Accept called after DuplicateAndClose", () =>
{
   var socket = Listening();
   socket.DuplicateAndClose(Environment.ProcessId);
   socket.Accept();
});

Describe("HttpListener.GetContextAsync waiting, listener closed", () =>
{
   var listener = StartedListener();
   new Thread(() => { Thread.Sleep(300); listener.Close(); }).Start();
   listener.GetContextAsync().GetAwaiter().GetResult();
});
Describe("HttpListener.GetContextAsync called after Close", () =>
{
   var listener = StartedListener();
   listener.Close();
   listener.GetContextAsync().GetAwaiter().GetResult();
});

Describe("ReadLineAsync of an HTTP event stream, cancelled", () =>
{
   var listener = StartedListener();
   _ = Task.Run(async () =>
   {
      var context = await listener.GetContextAsync();
      context.Response.SendChunked = true;
      var stream = context.Response.OutputStream;
      await stream.WriteAsync(Encoding.UTF8.GetBytes("first\n"));
      await stream.FlushAsync();
      await Task.Delay(Timeout.Infinite);
   });
   using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
   using var closing = new CancellationTokenSource();
   using var response = client.GetAsync(Address(listener), HttpCompletionOption.ResponseHeadersRead, closing.Token).GetAwaiter().GetResult();
   using var reader = new StreamReader(response.Content.ReadAsStreamAsync(closing.Token).GetAwaiter().GetResult());
   Console.WriteLine($"   read: {reader.ReadLineAsync(closing.Token).AsTask().GetAwaiter().GetResult()}");
   var reading = reader.ReadLineAsync(closing.Token).AsTask();
   Thread.Sleep(300);
   closing.Cancel();
   try { reading.GetAwaiter().GetResult(); }
   finally { listener.Close(); }
});

static Socket Listening()
{
   var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
   socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
   socket.Listen(16);
   return socket;
}

static HttpListener StartedListener()
{
   var port = FreePort();
   var listener = new HttpListener();
   listener.Prefixes.Add($"http://localhost:{port}/");
   listener.Start();
   return listener;
}

static string Address(HttpListener listener) => listener.Prefixes.Single();

static int FreePort()
{
   using var probe = new TcpListener(IPAddress.Loopback, 0);
   probe.Start();
   return ((IPEndPoint)probe.LocalEndpoint).Port;
}

static void Describe(string what, Action action)
{
   Console.WriteLine(what);
   var watch = Stopwatch.StartNew();
   try
   {
      action();
      Console.WriteLine("   threw nothing");
   }
   catch(Exception exception)
   {
      Console.WriteLine($"   {Shape(exception)} after {watch.ElapsedMilliseconds} ms");
      for(var inner = exception.InnerException; inner != null; inner = inner.InnerException) Console.WriteLine($"     inner: {Shape(inner)}");
   }
}

static string Shape(Exception exception) =>
   exception switch
   {
      SocketException socket          => $"SocketException {socket.SocketErrorCode} ({socket.ErrorCode}): {socket.Message}",
      HttpListenerException listening => $"HttpListenerException {listening.ErrorCode}: {listening.Message}",
      _                               => $"{exception.GetType().FullName}: {exception.Message}"
   };
