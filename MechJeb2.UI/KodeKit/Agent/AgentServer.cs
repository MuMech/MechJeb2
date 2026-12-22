using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace KodeKit.Agent
{
    /// <summary>
    /// UiAgent over HTTP, for an agent outside the game (an MCP server, a test script, curl), on 127.0.0.1 only unless
    /// <see cref="Start"/> is asked for the network, which the launch never does. Off unless
    /// started; the host starts it when KSP is launched with its argument and a port (<see cref="KodeKitHost.AgentArgument"/>: MechJeb's
    /// <c>-mechjeb-ui-agent &lt;port&gt;</c> or <c>-mechjeb-ui-agent=&lt;port&gt;</c>), or, failing that, when its environment variable
    /// (<see cref="KodeKitHost.AgentPortVariable"/>, MechJeb's MECHJEB_UI_AGENT_PORT) holds a port.
    /// <list type="bullet">
    /// <item>Every request carries the token in an X-Agent-Token header: <see cref="KodeKitHost.AgentTokenVariable"/> (MechJeb's
    /// MECHJEB_UI_AGENT_TOKEN) if set (16 characters at least),
    /// else a random one written to PluginData/agent-token next to this DLL, with that folder's permissions (on most installs every
    /// account of the machine can read it), and deleted when the game quits. 127.0.0.1 is reachable by every local account: the token
    /// is what keeps another account's process out. Listening on the network, it is what keeps every other device out too, and it
    /// travels unencrypted.</item>
    /// <item>A request with an Origin header (a web page's) is refused, so a page open in a browser can't drive the game. The one
    /// exception: once another assembly serves a page's files here (<see cref="ServeFiles"/>), a request whose Origin is the server's
    /// own address, that page's, goes on to the token check like any other.</item>
    /// <item>GET for snapshot, query and changes; POST for act and undo, at most 64 KB.</item>
    /// <item>Another assembly can extend it: <see cref="AddRoute"/> adds a path answered on the main thread under the same rules,
    /// <see cref="ServeFiles"/> a page's files, answered on a worker with no token.</item>
    /// <item>A listener thread takes the requests and hands them to <see cref="Workers"/> threads of the server's own (never the
    /// ThreadPool MechJeb computes on); at most <see cref="MaxWaiting"/> more wait for a worker, and one past that is answered 503 at
    /// once. A worker reads the body (at most 5 s, else 408) and waits while the main thread answers it in <see cref="Pump"/> (Unity's objects
    /// are main-thread only).</item>
    /// <item>No host pumping (the main menu, the space centre, a scene loading, the game in the background without "simulate in
    /// background"): a request is answered 503 at once, and those waiting when the host went are dropped. A request not answered in
    /// 15 s is answered 503 and dropped too: it never runs later.</item>
    /// <item>The server stops when the game quits.</item>
    /// </list>
    /// </summary>
    public static class AgentServer
    {
        /// <summary>
        /// A page's file for <see cref="ServeFiles"/>: the bytes of <paramref name="path"/> (relative to the prefix, "" for the prefix
        /// itself, never with a ".." segment) and their content type, or null when there is no such file. Called on a worker thread:
        /// no Unity object.
        /// </summary>
        public delegate byte[] FileSource(string path, out string contentType);

        /// <summary>The JSON answer of a route added with <see cref="AddRoute"/>, made on the main thread in <see cref="Pump"/>.</summary>
        public delegate string RouteHandler(IDictionary<string, string> query, string body);

        sealed class Route
        {
            public bool Post;
            public RouteHandler Handler;
        }

        sealed class Mount
        {
            public string Prefix;
            public FileSource Source;
        }

        // the paths UiAgent answers: a route can't take them
        static readonly string[] BuiltIn = { "", "/version", "/snapshot", "/query", "/changes", "/act", "/undo", "/theme", "/icons" };

        static readonly ConcurrentDictionary<string, Route> routes = new ConcurrentDictionary<string, Route>(StringComparer.Ordinal);
        static readonly object mountLock = new object();
        static volatile Mount[] mounts = new Mount[0];

        sealed class Request
        {
            public string Path, Body;
            public RouteHandler Handler; // null: UiAgent's own path
            public Dictionary<string, string> Query;
            public string Response;
            public byte[] Bytes; // a snapshot as pooled UTF-8 (its first Length bytes), given back once sent
            public int Length;
            public int State; // 0 waiting, 1 taken by Pump, 2 dropped after the timeout
            public bool FromPage; // sent by the page served here (its Origin, the server's own)
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
        }

        const int MaxBody = 64 * 1024;

        /// <summary>The threads that read requests and wait for the main thread's answer.</summary>
        public const int Workers = 4;

        /// <summary>The requests that may wait for a worker; one more is answered 503 at once.</summary>
        public const int MaxWaiting = 8;

        static HttpListener listener;
        static BlockingCollection<HttpListenerContext> incoming;
        static readonly ConcurrentQueue<Request> pending = new ConcurrentQueue<Request>();
        static bool quitHooked;

        // when a host last pumped (Stopwatch ticks), and whether it went (its scene torn down): no host, no waiting
        static long lastPump;
        static volatile bool hostGone = true;
        static readonly long PumpGap = System.Diagnostics.Stopwatch.Frequency; // 1 s

        public static bool Running => listener != null && listener.IsListening;

        /// <summary>The bridge is running and serves a web page's files (<see cref="ServeFiles"/>): a page can show the windows.</summary>
        public static bool ServesPages => Running && mounts.Length > 0;

        static int pageActFrame = -1;

        /// <summary>
        /// An act from the page served here ran in this frame's <see cref="Pump"/> (not an agent's: a page sends its Origin). A host
        /// that pumps first can tell what the page did this frame, such as a window it opened.
        /// </summary>
        public static bool PageActedThisFrame => pageActFrame == UnityEngine.Time.frameCount;

        // when a client (the page, or an agent) last asked for anything (unscaled seconds)
        static float clientSeenAt = float.NegativeInfinity;

        /// <summary>
        /// How long the clients may go without a request before none counts as there: past a browser's throttling of a hidden tab (Chrome
        /// wakes one once a minute after a few minutes) and an agent's pause between two calls.
        /// </summary>
        public const float PageTimeout = 120;

        /// <summary>
        /// A client (the page served here, or an agent) polled or acted within <see cref="PageTimeout"/>: something can still answer a
        /// page-only dialog. The time no host pumped (the game frozen, in the background, or loading) doesn't count: no request could
        /// reach the game then. While the pumps are late it is true; the first pump after a gap starts the timeout again.
        /// </summary>
        public static bool PageAlive => Running && (UnityEngine.Time.unscaledTime - clientSeenAt < PageTimeout || PumpLate);

        // no host pumped for a second: the clients' requests were answered 503 and never seen
        static bool PumpLate => System.Diagnostics.Stopwatch.GetTimestamp() - Interlocked.Read(ref lastPump) >= PumpGap;

        public static int Port { get; private set; }

        /// <summary>The server listens on every IPv4 address of the machine, not on 127.0.0.1 alone.</summary>
        public static bool OnNetwork { get; private set; }

        /// <summary>Why the last <see cref="Start"/> failed.</summary>
        public enum StartFailure
        {
            None,
            PortInUse,
            Other
        }

        /// <summary>Why the last <see cref="Start"/> failed; <see cref="StartFailure.None"/> when it didn't.</summary>
        public static StartFailure Failure { get; private set; }

        /// <summary>The port the last <see cref="Start"/> asked for, whether it succeeded or not.</summary>
        public static int AskedPort { get; private set; }

        // when StopSoon asked for the stop (unscaled seconds); negative: it didn't
        static float stopAskedAt = -1;

        // the time the answer of the act that asked for the stop gets to be sent
        const float StopDelay = 0.25f;

        /// <summary><see cref="StopSoon"/> was called and the server is about to stop.</summary>
        public static bool Stopping => Running && stopAskedAt >= 0;

        /// <summary>The token a client sends in X-Agent-Token.</summary>
        public static string Token { get; private set; }

        /// <summary>Where the token was written (null when it came from the environment).</summary>
        public static string TokenFile { get; private set; }

        /// <summary>The launch argument that turns the server on, the host's (MechJeb: <c>-mechjeb-ui-agent 8765</c> or <c>-mechjeb-ui-agent=8765</c>).</summary>
        public const string LaunchArgument = KodeKitHost.AgentArgument;

        /// <summary>
        /// Starts the server when KSP was launched with <see cref="LaunchArgument"/> and a port, or else when <see cref="KodeKitHost.AgentPortVariable"/>
        /// holds one. A port that isn't a number in 1-65535 is logged and the server stays off. A host calls it in each scene: once it has
        /// started the server it does nothing more, so a server the player stopped stays off.
        /// </summary>
        public static void StartFromLaunch()
        {
            if (Running || launchDone) return;
            string p = PortArgument(Environment.GetCommandLineArgs()) ?? Environment.GetEnvironmentVariable(KodeKitHost.AgentPortVariable);
            if (string.IsNullOrEmpty(p)) return;
            if (int.TryParse(p, out int port) && port > 0 && port < 65536) launchDone = Start(port);
            else KodeLog.Warning("agent server: \"" + p + "\" is not a port; the server stays off");
        }

        // StartFromLaunch started the server once
        static bool launchDone;

        /// <summary>The port given after <see cref="LaunchArgument"/> ("-arg 8765" or "-arg=8765"); null when the argument isn't there.</summary>
        public static string PortArgument(IList<string> args)
        {
            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (string.Equals(a, LaunchArgument, StringComparison.OrdinalIgnoreCase)) return i + 1 < args.Count ? args[i + 1] : "";
                if (a.StartsWith(LaunchArgument + "=", StringComparison.OrdinalIgnoreCase)) return a.Substring(LaunchArgument.Length + 1);
            }
            return null;
        }

        /// <summary>
        /// Adds a path the server answers on the main thread, as it answers its own: the token is required, the method is POST
        /// (<paramref name="post"/>) or GET, a body is at most 64 KB, and <paramref name="handler"/> runs in <see cref="Pump"/> and
        /// returns the JSON. A handler's exception is answered as an error. For another assembly that extends the bridge (a web page's
        /// data); UiAgent's own paths can't be taken, and adding a path again replaces its handler.
        /// </summary>
        public static void AddRoute(string path, bool post, RouteHandler handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            path = RoutePath(path);
            routes[path] = new Route { Post = post, Handler = handler };
        }

        /// <summary>Removes a path added with <see cref="AddRoute"/>; false when it wasn't there.</summary>
        public static bool RemoveRoute(string path) => routes.TryRemove(RoutePath(path), out _);

        static string RoutePath(string path)
        {
            if (string.IsNullOrEmpty(path) || path[0] != '/') throw new ArgumentException("a route's path starts with /: " + path);
            path = path.TrimEnd('/');
            if (Array.IndexOf(BuiltIn, path) >= 0) throw new ArgumentException(path + " is the bridge's own path");
            return path;
        }

        /// <summary>
        /// Serves a web page's files under <paramref name="prefix"/> ("/ui": "/ui/app.js" asks <paramref name="source"/> for "app.js"),
        /// for GET only, answered on a worker thread with no token, as a browser loads a page. Once a prefix is served, a request whose
        /// Origin is the server's own (<c>http://&lt;address&gt;:&lt;port&gt;</c>, the page's, with the address the request came in on) is let
        /// through to the token check; every other Origin is still refused. The files must hold nothing secret: every account of the
        /// machine, and every device when the server listens on the network, can read them. The page
        /// gets the token from its own URL (a fragment, which the browser never sends) and sends it as any client does.
        /// </summary>
        public static void ServeFiles(string prefix, FileSource source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            prefix = MountPrefix(prefix);
            lock (mountLock)
            {
                var list = new List<Mount>(mounts);
                list.RemoveAll(m => m.Prefix == prefix);
                list.Add(new Mount { Prefix = prefix, Source = source });
                mounts = list.ToArray();
            }
        }

        /// <summary>Stops serving a prefix added with <see cref="ServeFiles"/>; false when it wasn't served.</summary>
        public static bool StopServingFiles(string prefix)
        {
            prefix = MountPrefix(prefix);
            lock (mountLock)
            {
                var list = new List<Mount>(mounts);
                if (list.RemoveAll(m => m.Prefix == prefix) == 0) return false;
                mounts = list.ToArray();
                return true;
            }
        }

        static string MountPrefix(string prefix)
        {
            if (string.IsNullOrEmpty(prefix) || prefix[0] != '/' || prefix.TrimEnd('/').Length == 0)
                throw new ArgumentException("a file prefix starts with / and isn't / alone: " + prefix);
            prefix = prefix.TrimEnd('/');
            if (Array.IndexOf(BuiltIn, prefix) >= 0) throw new ArgumentException(prefix + " is the bridge's own path");
            return prefix;
        }

        /// <summary>
        /// The Origin a page served by <see cref="ServeFiles"/> sends: the address this request came in on. Not the Host header's name: a
        /// page of another site whose name was made to resolve to this machine sends that name in both.
        /// </summary>
        static string OwnOrigin(HttpListenerRequest q) => "http://" + q.LocalEndPoint.Address + ":" + Port;

        // the mount serving this path and the file's path under it; null when no prefix matches or the path climbs (..)
        static Mount MountFor(string absolutePath, out string file)
        {
            file = null;
            foreach (Mount m in mounts)
            {
                if (!absolutePath.StartsWith(m.Prefix, StringComparison.Ordinal)) continue;
                if (absolutePath.Length != m.Prefix.Length && absolutePath[m.Prefix.Length] != '/') continue; // "/uix" isn't under "/ui"
                string rest = absolutePath.Substring(m.Prefix.Length).TrimStart('/');
                foreach (string part in rest.Split('/'))
                    if (part == ".." || part == "." || part.IndexOf('\\') >= 0) return null;
                file = rest;
                return m;
            }
            return null;
        }

        static void ServeFile(HttpListenerContext ctx, Mount m, string file)
        {
            byte[] bytes;
            string type;
            try
            {
                bytes = m.Source(file, out type);
            }
            catch (Exception e)
            {
                KodeLog.Warning("agent server: the file source of " + m.Prefix + " failed on \"" + file + "\": " + e.Message);
                bytes = null;
                type = null;
            }
            if (bytes == null)
            {
                Answer(ctx, 404, Err("no file " + m.Prefix + "/" + file));
                return;
            }
            ctx.Response.ContentType = type ?? "application/octet-stream";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentLength64 = bytes.Length;
            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            ctx.Response.OutputStream.Close();
        }

        /// <summary>
        /// Starts the server with a new token, on 127.0.0.1, or with <paramref name="network"/> on every IPv4 address of the machine.
        /// True when it runs; false when it couldn't start (<see cref="Failure"/> says why). A server already running is left as it is,
        /// and a <see cref="StopSoon"/> not yet done is called off.
        /// </summary>
        public static bool Start(int port, bool network = false)
        {
            stopAskedAt = -1;
            if (Running) return true;
            Failure = StartFailure.None;
            AskedPort = port;
            try
            {
                listener = new HttpListener();
                listener.Prefixes.Add("http://" + (network ? "*" : "127.0.0.1") + ":" + port + "/");
                listener.Start();
                // once the port is ours: the token file may be another game's from this install, which holds the port
                MakeToken();
                Port = port;
                OnNetwork = network;
                UiAgent.Listen();
                incoming = new BlockingCollection<HttpListenerContext>(new ConcurrentQueue<HttpListenerContext>(), MaxWaiting);
                new Thread(Listen) { IsBackground = true, Name = "KodeKit agent server" }.Start();
                for (int i = 0; i < Workers; i++) new Thread(Work) { IsBackground = true, Name = "KodeKit agent worker " + i }.Start(incoming);
                if (!quitHooked)
                {
                    quitHooked = true;
                    Application.quitting += Stop;
                }
                KodeLog.Info("agent server on http://127.0.0.1:" + port + "/ " + (network ? "and the network " : "") +
                          "(snapshot, query, changes, act, undo), token " +
                          (TokenFile != null ? "in " + TokenFile : "from " + KodeKitHost.AgentTokenVariable));
                return true;
            }
            catch (Exception e)
            {
                KodeLog.Error("agent server could not start on port " + port + ": " + e.Message);
                Failure = PortTaken(e) ? StartFailure.PortInUse : StartFailure.Other;
                Stop();
                return false;
            }
        }

        static bool PortTaken(Exception e)
        {
            for (; e != null; e = e.InnerException)
                if (e is SocketException s && s.SocketErrorCode == SocketError.AddressAlreadyInUse) return true;
            return false;
        }

        /// <summary>
        /// Stops the server a moment later, in <see cref="Pump"/>: a stop asked by an act from a client, whose answer is still to be sent.
        /// <see cref="Start"/> before then calls it off.
        /// </summary>
        public static void StopSoon()
        {
            if (Running && stopAskedAt < 0) stopAskedAt = UnityEngine.Time.unscaledTime;
        }

        static void MakeToken()
        {
            string env = Environment.GetEnvironmentVariable(KodeKitHost.AgentTokenVariable);
            if (!string.IsNullOrEmpty(env))
            {
                if (env.Length < 16) throw new ArgumentException(KodeKitHost.AgentTokenVariable + " must have 16 characters at least");
                Token = env;
                TokenFile = null;
                return;
            }
            var bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            Token = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            string dir = Path.Combine(Path.GetDirectoryName(typeof(AgentServer).Assembly.Location) ?? ".", "PluginData");
            Directory.CreateDirectory(dir);
            TokenFile = Path.Combine(dir, "agent-token");
            File.WriteAllText(TokenFile, Token);
        }

        public static void Stop()
        {
            try
            {
                listener?.Stop();
                listener?.Close();
            }
            catch (Exception)
            {
                // closing
            }
            listener = null;
            stopAskedAt = -1;
            OnNetwork = false;
            // the token dies with the server: a stale file would let a client think the game still listens
            try
            {
                if (TokenFile != null && File.Exists(TokenFile)) File.Delete(TokenFile);
            }
            catch (Exception)
            {
                // read-only install: the next launch writes a new token anyway
            }
            TokenFile = null;
            Token = null;
            incoming?.CompleteAdding();
            incoming = null;
            HostGone();
            UiAgent.StopListening();
        }

        /// <summary>
        /// The host's scene is torn down (KodeHost destroyed): requests waiting for the main thread are answered 503 and dropped, and new
        /// ones are answered 503 at once until a host pumps again.
        /// </summary>
        public static void HostGone()
        {
            hostGone = true;
            while (pending.TryDequeue(out Request r))
                if (Interlocked.CompareExchange(ref r.State, 2, 0) == 0)
                    r.Done.Set();
        }

        static void Listen()
        {
            while (Running)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = listener.GetContext();
                }
                catch (Exception)
                {
                    return; // stopped
                }
                BlockingCollection<HttpListenerContext> queue = incoming;
                bool taken;
                try
                {
                    taken = queue != null && queue.TryAdd(ctx);
                }
                catch (InvalidOperationException)
                {
                    taken = false; // stopping
                }
                if (taken) continue;
                try
                {
                    Answer(ctx, 503, Err("busy: " + (Workers + MaxWaiting) + " requests already wait; send fewer at once"));
                }
                catch (Exception)
                {
                    // the client went
                }
            }
        }

        static void Work(object queue)
        {
            var q = (BlockingCollection<HttpListenerContext>)queue;
            try
            {
                foreach (HttpListenerContext ctx in q.GetConsumingEnumerable()) Serve(ctx);
            }
            catch (Exception)
            {
                // stopped
            }
        }

        static bool HostPumping => !hostGone && System.Diagnostics.Stopwatch.GetTimestamp() - Interlocked.Read(ref lastPump) < PumpGap;

        // the body, read for at most 5 s: a client that announces a body and doesn't send it holds no worker for good. Null: timed out
        static byte[] ReadBody(HttpListenerRequest q, out int n)
        {
            var buf = new byte[MaxBody + 1];
            n = 0;
            Stream s = q.InputStream;
            long end = System.Diagnostics.Stopwatch.GetTimestamp() + 5 * System.Diagnostics.Stopwatch.Frequency;
            while (n < buf.Length)
            {
                int left = (int)((end - System.Diagnostics.Stopwatch.GetTimestamp()) * 1000 / System.Diagnostics.Stopwatch.Frequency);
                if (left <= 0) return null;
                IAsyncResult ar = s.BeginRead(buf, n, buf.Length - n, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(left)) return null;
                int k = s.EndRead(ar);
                if (k <= 0) break;
                n += k;
            }
            return buf;
        }

        static void Answer(HttpListenerContext ctx, int status, string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            Answer(ctx, status, bytes, bytes.Length);
        }

        static void Answer(HttpListenerContext ctx, int status, byte[] bytes, int length)
        {
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.StatusCode = status;
            ctx.Response.ContentLength64 = length;
            ctx.Response.OutputStream.Write(bytes, 0, length);
            ctx.Response.OutputStream.Close();
        }

        static void Redirect(HttpListenerContext ctx, string location)
        {
            ctx.Response.StatusCode = 302;
            ctx.Response.RedirectLocation = location;
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.ContentLength64 = 0;
            ctx.Response.OutputStream.Close();
        }

        static string Err(string m) => new JsonWriter().Open().Prop("version", UiAgent.Version).Prop("error", m).Close().ToString();

        static void Serve(HttpListenerContext ctx)
        {
            try
            {
                HttpListenerRequest q = ctx.Request;
                string origin = q.Headers["Origin"];
                if (origin != null && !(mounts.Length > 0 && origin == OwnOrigin(q)))
                {
                    Answer(ctx, 403, Err("requests from web pages are refused"));
                    return;
                }
                if (q.HttpMethod == "GET")
                {
                    Mount m = MountFor(q.Url.AbsolutePath, out string file);
                    if (m != null && q.Url.AbsolutePath.Length == m.Prefix.Length)
                    {
                        // the mount's own path (/ui): its page, under /ui/, so that the page's relative paths resolve under the mount
                        Redirect(ctx, m.Prefix + "/" + q.Url.Query);
                        return;
                    }
                    if (m != null)
                    {
                        ServeFile(ctx, m, file);
                        return;
                    }
                }
                // no token once the server stopped: a request still being read then must not pass with no header
                string token = Token;
                if (token == null || q.Headers["X-Agent-Token"] != token)
                {
                    Answer(ctx, 403, Err("missing or wrong X-Agent-Token"));
                    return;
                }
                string path = q.Url.AbsolutePath.TrimEnd('/');
                routes.TryGetValue(path, out Route route);
                bool act = route != null ? route.Post : path == "/act" || path == "/undo";
                if (act ? q.HttpMethod != "POST" : q.HttpMethod != "GET")
                {
                    Answer(ctx, 405, Err((act ? "POST" : "GET") + " only for " + path));
                    return;
                }
                if (q.ContentLength64 > MaxBody)
                {
                    Answer(ctx, 413, Err("a body of at most " + MaxBody + " bytes"));
                    return;
                }
                var r = new Request { Path = path, Handler = route?.Handler, Query = new Dictionary<string, string>(), FromPage = origin != null };
                foreach (string k in q.QueryString.AllKeys)
                    if (k != null) r.Query[k] = q.QueryString[k];
                if (q.HasEntityBody)
                {
                    byte[] buf = ReadBody(q, out int n);
                    if (buf == null)
                    {
                        // the body didn't come: answered and dropped, nothing runs (the connection closes with the answer)
                        Answer(ctx, 408, Err("the body did not arrive within 5 s; the request was dropped"));
                        return;
                    }
                    if (n > MaxBody)
                    {
                        Answer(ctx, 413, Err("a body of at most " + MaxBody + " bytes"));
                        return;
                    }
                    r.Body = Encoding.UTF8.GetString(buf, 0, n);
                }
                if (!HostPumping)
                {
                    Answer(ctx, 503, Err("no window host is running (the main menu, the space centre, a scene loading, or the game in the background); try again in flight or the editor"));
                    return;
                }
                pending.Enqueue(r);
                if (!r.Done.Wait(TimeSpan.FromSeconds(15)) && Interlocked.CompareExchange(ref r.State, 2, 0) == 0)
                {
                    // dropped before Pump took it: an act that timed out must not run in the next scene
                    Answer(ctx, 503, Err("the game did not answer in 15 s (paused or loading?); the request was dropped"));
                    return;
                }
                r.Done.Wait(); // taken (answered), or dropped when the host went
                if (r.State == 2)
                {
                    Answer(ctx, 503, Err("the scene ended before the game answered; the request was dropped"));
                    return;
                }
                if (r.Bytes == null)
                {
                    Answer(ctx, 200, r.Response);
                    return;
                }
                try
                {
                    Answer(ctx, 200, r.Bytes, r.Length);
                }
                finally
                {
                    UiAgent.ReturnBytes(r.Bytes);
                }
            }
            catch (Exception e)
            {
                // before an answer (a body that doesn't read, a client gone): close the connection rather than leave it open
                try
                {
                    ctx.Response.Abort();
                }
                catch (Exception)
                {
                    // already closed
                }
                KodeLog.Warning("agent request failed: " + e.Message);
            }
        }

        // the snapshot, the request sent most often, as pooled UTF-8 (UiAgent.Handle's answer for the same query, as bytes)
        static void Snapshot(Request r)
        {
            try
            {
                string within = r.Query.TryGetValue("within", out string wv) && wv.Length > 0 ? wv : null;
                bool readouts = !(r.Query.TryGetValue("readouts", out string rv) && rv == "false");
                long since = UiAgent.SinceOf(r.Query.TryGetValue("since", out string sv) ? sv : null);
                bool layout = r.Query.TryGetValue("layout", out string lv) && lv == "true";
                r.Bytes = UiAgent.SnapshotUtf8(within, readouts, since, layout, out r.Length);
            }
            catch (Exception)
            {
                // answered as Handle answers it: an error in JSON, logged there
                r.Bytes = null;
                r.Response = UiAgent.Handle(r.Path, r.Query, r.Body);
            }
        }

        static string HandleRoute(Request r)
        {
            try
            {
                return r.Handler(r.Query, r.Body) ?? Err("the route " + r.Path + " gave no answer");
            }
            catch (Exception e)
            {
                KodeLog.Warning("agent route " + r.Path + " failed: " + e);
                return Err(r.Path + " failed: " + e.Message);
            }
        }

        /// <summary>Answers the waiting requests; call once a frame on the main thread (the change feed records itself, by event).</summary>
        public static void Pump()
        {
            // after a gap with no pump, the clients get the whole timeout again from now
            if (PumpLate) clientSeenAt = UnityEngine.Time.unscaledTime;
            Interlocked.Exchange(ref lastPump, System.Diagnostics.Stopwatch.GetTimestamp());
            hostGone = false;
            while (pending.TryDequeue(out Request r))
            {
                if (Interlocked.CompareExchange(ref r.State, 1, 0) != 0) continue; // dropped after its timeout
                if (r.FromPage && r.Path == "/act") pageActFrame = UnityEngine.Time.frameCount;
                clientSeenAt = UnityEngine.Time.unscaledTime;
                if (r.Handler != null) r.Response = HandleRoute(r);
                else if (r.Path == "/snapshot") Snapshot(r);
                else r.Response = UiAgent.Handle(r.Path, r.Query, r.Body);
                r.Done.Set();
            }
            if (stopAskedAt >= 0 && UnityEngine.Time.unscaledTime - stopAskedAt >= StopDelay) Stop();
        }
    }
}
