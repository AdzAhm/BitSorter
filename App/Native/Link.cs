using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace BitSorter.Native
{
    /// <summary>The page has gone: its window was closed, or it is being loaded again.</summary>
    internal sealed class Gone : Exception { }

    /// <summary>
    /// The one page and what passes between it and the engine (App/page/native.js reads it): asks go out many to a message, in order,
    /// what the student does comes in a line each. Everything here but the listening is the engine's own thread's.
    /// </summary>
    internal sealed class Link
    {
        private readonly WebSocket _socket;
        private readonly BlockingCollection<JsonElement[]> _done = new BlockingCollection<JsonElement[]>();
        private readonly BlockingCollection<byte[]> _answers = new BlockingCollection<byte[]>();
        private byte[] _out = new byte[1 << 16];
        private int _length;

        /// <summary>The most a message from the page may be: a whole import's files, and room round them.</summary>
        private const int MostIn = 256 << 20;

        public Link(WebSocket socket)
        {
            _socket = socket;
            new Thread(Listen) { IsBackground = true, Name = "page" }.Start();
        }

        private void Listen()
        {
            try
            {
                var piece = new byte[1 << 16];
                using var whole = new MemoryStream();
                while (true)
                {
                    whole.SetLength(0);
                    WebSocketReceiveResult got;
                    do
                    {
                        got = _socket.ReceiveAsync(new ArraySegment<byte>(piece), CancellationToken.None).GetAwaiter().GetResult();
                        if (got.MessageType == WebSocketMessageType.Close || whole.Length + got.Count > MostIn)
                            return;
                        whole.Write(piece, 0, got.Count);
                    }
                    while (!got.EndOfMessage);

                    if (got.MessageType == WebSocketMessageType.Binary)
                    {
                        _answers.Add(whole.ToArray());
                        continue;
                    }
                    using JsonDocument line = JsonDocument.Parse(whole.ToArray());
                    var parts = new JsonElement[line.RootElement.GetArrayLength()];
                    for (int i = 0; i < parts.Length; i++)
                        parts[i] = line.RootElement[i].Clone();
                    _done.Add(parts);
                }
            }
            catch (Exception e) when (e is WebSocketException || e is IOException || e is JsonException || e is InvalidOperationException || e is ObjectDisposedException)
            {
                // Gone, or no page of ours: the end either way.
            }
            finally
            {
                _done.CompleteAdding();
                _answers.CompleteAdding();
            }
        }

        /// <summary>The next thing the student did or the page asked for, waited for. Throws <see cref="Gone"/> once there is no page.</summary>
        public JsonElement[] Next() => Take(_done);

        private static T Take<T>(BlockingCollection<T> from)
        {
            try
            {
                return from.Take();
            }
            catch (InvalidOperationException)
            {
                throw new Gone();
            }
        }

        // ---- asks ----

        private Span<byte> Room(int bytes)
        {
            if (_length + bytes > _out.Length)
                Array.Resize(ref _out, (int)Math.Min(Array.MaxLength, Math.Max(_out.Length * 2L, _length + (long)bytes)));
            _length += bytes;
            return _out.AsSpan(_length - bytes, bytes);
        }

        public Link Ask(int what) => Int(what);

        public Link Int(int value)
        {
            MemoryMarshal.Write(Room(4), in value);
            return this;
        }

        public Link Real(double value)
        {
            MemoryMarshal.Write(Room(8), in value);
            return this;
        }

        public Link Text(string value)
        {
            if (value == null)
                return Int(-1);
            int bytes = Encoding.UTF8.GetByteCount(value);
            Int(bytes);
            Encoding.UTF8.GetBytes(value, Room(bytes));
            return this;
        }

        /// <summary>Bytes at a multiple of eight, where the page can read numbers in place; <paramref name="none"/> for no list at all.</summary>
        public Link Bytes(ReadOnlySpan<byte> value, bool none = false)
        {
            if (none)
                return Int(-1);
            Int(value.Length);
            Pad();
            value.CopyTo(Room(value.Length));
            return this;
        }

        /// <summary>Room the page fills in and sends back.</summary>
        public Link Blank(int bytes)
        {
            Int(bytes);
            Pad();
            Room(bytes).Clear();
            return this;
        }

        private void Pad() => Room((8 - (_length & 7)) & 7).Clear();

        /// <summary>Sends every ask so far.</summary>
        public void Send()
        {
            if (_length == 0)
                return;
            try
            {
                _socket.SendAsync(new ArraySegment<byte>(_out, 0, _length), WebSocketMessageType.Binary, true, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception e) when (e is WebSocketException || e is IOException || e is InvalidOperationException || e is ObjectDisposedException)
            {
                throw new Gone();
            }
            finally
            {
                _length = 0;
            }
            if (_out.Length > 32 << 20)
                _out = new byte[1 << 16];   // one great drawing does not keep its room for good
        }

        /// <summary>Sends them, and waits for the answer to the last.</summary>
        public byte[] Answer()
        {
            Questions++;
            Waited.Start();
            Send();
            byte[] answer = Take(_answers);
            Waited.Stop();
            return answer;
        }

        /// <summary>How many times an answer has been waited for this frame, and for how long.</summary>
        public int Questions { get; set; }

        /// <inheritdoc cref="Questions"/>
        public readonly System.Diagnostics.Stopwatch Waited = new System.Diagnostics.Stopwatch();

        public double Number() => MemoryMarshal.Read<double>(Answer());

        public string Words()
        {
            byte[] said = Answer();
            return said.Length == 1 && said[0] == 0 ? null : Encoding.UTF8.GetString(said);
        }
    }
}
