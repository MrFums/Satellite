using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SPTushonka.Common.Http;

namespace Satellite.Client
{
    // One WebSocket to the server's api/link/<route>, kept open while the game runs, so a report is a message on it
    // and not a request of its own: SPT logs one line for the link, where it logs one for every POST. Each message is
    // answered in turn, as its POST would have been; an empty answer is a report the server didn't take. Until the
    // link is open (the first moments, a server restarting, or a server without links), Plugin.Post sends by POST.
    //
    // SPT 5.0: .NET's own ClientWebSocket. (4.1 used the game's websocket-sharp, which is IL2CPP code in the 5.0 game
    // and no use from here.) It answers on threads of its own, as websocket-sharp did.
    internal sealed class Link
    {
        // tried again after this, doubled after each failure up to the most
        private const float FirstWait = 2f;
        private const float MostWait = 60f;

        // the most an answer may be (the server's are a few hundred bytes)
        private const int MostAnswer = 1 << 20;

        private readonly string _route;
        private readonly object _lock = new object();
        private readonly SemaphoreSlim _sendOne = new SemaphoreSlim(1, 1);
        private ClientWebSocket _socket;
        private volatile bool _connecting;
        private float _wait;
        private float _retryIn;
        private Action<bool, string> _waiting;
        // tries in a row that didn't open, and why the last didn't: said once in the log after a few
        private int _misses;
        private string _why;
        private bool _said;
        private const int SayAfter = 3;

        internal Link(string route)
        {
            _route = route;
            _wait = FirstWait;
        }

        internal bool Open
        {
            get
            {
                var socket = _socket;
                return socket != null && !_connecting && socket.State == WebSocketState.Open;
            }
        }

        // From the plugin's frame: opens the link when it's shut and the wait is over. Never waits itself.
        internal void Tick(float delta)
        {
            if (_connecting || Open)
            {
                return;
            }

            _retryIn -= delta;
            if (_retryIn > 0f)
            {
                return;
            }

            if (_misses >= SayAfter && !_said)
            {
                _said = true;
                Plugin.Log?.LogWarning($"Couldn't open the link to the server's /satellite/api/link/{_route} ({_why ?? "no answer"}). Reports go by POST meanwhile, so SPT logs a line for each.");
            }

            _retryIn = _wait;
            _wait = Math.Min(_wait * 2f, MostWait);
            Connect();
        }

        private void Connect()
        {
            var host = RequestHandler.Host;
            if (string.IsNullOrEmpty(host))
            {
                return;
            }

            var secure = host.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var address = (secure ? "wss://" + host.Substring(8) : host.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "ws://" + host.Substring(7) : host)
                .TrimEnd('/') + "/satellite/api/link/" + _route;

            ClientWebSocket socket;
            try
            {
                socket = new ClientWebSocket();
                // for this link alone: the server's own certificate, as the game's connection takes it
                socket.Options.RemoteCertificateValidationCallback = (sender, certificate, chain, errors) => true;
                socket.Options.SetRequestHeader("Cookie", "PHPSESSID=" + RequestHandler.SessionId);
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            }
            catch (Exception e)
            {
                _why = e.Message;
                _misses++;
                return;
            }

            _socket = socket;
            _connecting = true;
            Task.Run(async () =>
            {
                try
                {
                    using (var opening = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                    {
                        await socket.ConnectAsync(new Uri(address), opening.Token).ConfigureAwait(false);
                    }

                    _connecting = false;
                    _wait = FirstWait;
                    _misses = 0;
                    await Listen(socket).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    _why = e.InnerException?.Message ?? e.Message;
                }

                Shut(socket);
            });
        }

        // the server's answers, one message each, until the link closes
        private async Task Listen(ClientWebSocket socket)
        {
            var buffer = new byte[16 * 1024];
            var message = new MemoryStream();
            while (socket.State == WebSocketState.Open)
            {
                var got = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None).ConfigureAwait(false);
                if (got.MessageType == WebSocketMessageType.Close)
                {
                    _why = "closed " + (int?)got.CloseStatus + (string.IsNullOrEmpty(got.CloseStatusDescription) ? "" : ": " + got.CloseStatusDescription);
                    return;
                }

                message.Write(buffer, 0, got.Count);
                if (message.Length > MostAnswer)
                {
                    _why = "an answer too long";
                    return;
                }

                if (!got.EndOfMessage)
                {
                    continue;
                }

                var answer = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                message.SetLength(0);
                Answered(true, answer);
            }
        }

        private void Shut(ClientWebSocket socket)
        {
            if (socket != _socket)
            {
                return;
            }

            if (_connecting)
            {
                _misses++;
            }

            _connecting = false;
            _socket = null;
            Answered(false, null);
            try
            {
                socket.Abort();
                socket.Dispose();
            }
            catch (Exception)
            {
                // gone already
            }
        }

        private void Answered(bool ok, string answer)
        {
            Action<bool, string> done;
            lock (_lock)
            {
                done = _waiting;
                _waiting = null;
            }

            if (done == null)
            {
                return;
            }

            // an empty answer: the server didn't take it (as a POST answered 400)
            done(ok && !string.IsNullOrEmpty(answer), answer);
        }

        // Sends bytes[0..count) and calls done with the answer, on another thread. False (and done never called) when
        // the link isn't open or something is still waiting for its answer: then it goes by POST.
        internal bool Send(byte[] bytes, int count, Action<bool, string> done)
        {
            var socket = _socket;
            if (socket == null || !Open)
            {
                return false;
            }

            lock (_lock)
            {
                if (_waiting != null)
                {
                    return false;
                }

                _waiting = done;
            }

            // (the bytes are the caller's kept buffer, in use until the answer comes: sent as they are, no copy)
            // (one send at a time on a socket: an answer can come back before its send has quite finished, and the
            // next report must wait for it)
            Task.Run(async () =>
            {
                await _sendOne.WaitAsync().ConfigureAwait(false);
                try
                {
                    await socket.SendAsync(new ArraySegment<byte>(bytes, 0, count), WebSocketMessageType.Text, true, CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    _why = e.Message;
                    Shut(socket);
                }
                finally
                {
                    _sendOne.Release();
                }
            });

            return true;
        }

        internal void Close()
        {
            var socket = _socket;
            _socket = null;
            _connecting = false;
            if (socket == null)
            {
                return;
            }

            try
            {
                socket.Abort();
                socket.Dispose();
            }
            catch (Exception)
            {
                // gone already
            }
        }
    }
}
