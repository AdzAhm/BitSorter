using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace BitSorter.Native
{
    /// <summary>
    /// The page's files and its one socket, served to this computer alone: on 127.0.0.1, under a key nobody else is told, to a page of
    /// this address and no other site's.
    /// </summary>
    internal sealed class Server
    {
        private readonly TcpListener _listener;
        private readonly string _key;
        private readonly Func<bool> _first;
        private readonly Action<Link> _open;

        public int Port { get; }
        public string Address => $"http://127.0.0.1:{Port}/{_key}/";

        /// <param name="first">Whether the page asking for the socket is the one this program is to serve; asked for each.</param>
        public Server(int port, string key, Func<bool> first, Action<Link> open)
        {
            _key = key;
            _first = first;
            _open = open;
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            new Thread(Accept) { IsBackground = true, Name = "server" }.Start();
        }

        public void Stop() => _listener.Stop();

        private void Accept()
        {
            try
            {
                while (true)
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_ => Serve(client));
                }
            }
            catch (Exception e) when (e is SocketException || e is ObjectDisposedException || e is InvalidOperationException)
            {
                // Stopped.
            }
        }

        private void Serve(TcpClient client)
        {
            bool kept = false;
            try
            {
                client.NoDelay = true;   // a frame's small messages go at once
                client.ReceiveTimeout = 10000;
                NetworkStream stream = client.GetStream();
                if (!Read(stream, out string path, out Dictionary<string, string> headers))
                    return;

                string here = "127.0.0.1:" + Port;
                headers.TryGetValue("host", out string host);
                headers.TryGetValue("origin", out string origin);
                if (host != here || (origin != null && origin != "http://" + here) || !path.StartsWith("/" + _key + "/", StringComparison.Ordinal))
                {
                    Say(stream, "403 Forbidden", "text/plain", Array.Empty<byte>());
                    return;
                }

                string name = path.Substring(_key.Length + 2);
                int query = name.IndexOf('?');
                if (query >= 0)
                    name = name.Substring(0, query);
                if (name == "link")
                {
                    if (origin == null || !headers.TryGetValue("sec-websocket-key", out string asked))
                        Say(stream, "400 Bad Request", "text/plain", Array.Empty<byte>());
                    else if (!_first())
                        Say(stream, "503 Service Unavailable", "text/plain", Array.Empty<byte>());
                    else
                    {
                        string answer = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(asked.Trim() + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                        stream.Write(Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + answer + "\r\n\r\n"));
                        client.ReceiveTimeout = 0;
                        kept = true;
                        _open(new Link(WebSocket.CreateFromStream(stream, isServer: true, null, TimeSpan.FromSeconds(30))));
                    }
                    return;
                }

                using Stream file = Assembly.GetExecutingAssembly().GetManifestResourceStream("page/" + (name.Length == 0 ? "index.html" : name));
                if (file == null)
                {
                    Say(stream, "404 Not Found", "text/plain", Array.Empty<byte>());
                    return;
                }
                var bytes = new byte[file.Length];
                file.ReadExactly(bytes);
                Say(stream, "200 OK", TypeOf(name), bytes);
            }
            catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException)
            {
                // The page went.
            }
            finally
            {
                if (!kept)
                    client.Dispose();
            }
        }

        private static string TypeOf(string name) => Path.GetExtension(name) switch
        {
            "" or ".html" => "text/html; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".ico" => "image/x-icon",
            ".ttf" => "font/ttf",
            _ => "application/octet-stream",
        };

        private static void Say(Stream to, string status, string type, byte[] body)
        {
            to.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\n"
                + "X-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nX-Frame-Options: DENY\r\nConnection: close\r\n\r\n"));
            to.Write(body);
        }

        /// <summary>A request's path and headers, their names in small letters. A GET only, of 16 KB at most.</summary>
        private static bool Read(Stream from, out string path, out Dictionary<string, string> headers)
        {
            path = null;
            headers = new Dictionary<string, string>();
            var all = new byte[16384];
            int length = 0;
            // The page sends nothing after a request until it is answered, so its end is the end of what has come.
            while (true)
            {
                if (length == all.Length)
                    return false;
                int got = from.Read(all, length, all.Length - length);
                if (got == 0)
                    return false;
                length += got;
                if (length >= 4 && all[length - 4] == '\r' && all[length - 3] == '\n' && all[length - 2] == '\r' && all[length - 1] == '\n')
                    break;
            }
            string[] lines = Encoding.ASCII.GetString(all, 0, length).Split("\r\n");
            string[] first = lines[0].Split(' ');
            if (first.Length != 3 || first[0] != "GET")
                return false;
            path = first[1];
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0)
                    headers[lines[i].Substring(0, colon).Trim().ToLowerInvariant()] = lines[i].Substring(colon + 1).Trim();
            }
            return true;
        }
    }
}
