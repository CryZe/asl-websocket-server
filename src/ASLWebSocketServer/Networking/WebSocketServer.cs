using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using LiveSplit.Model;
using LiveSplit.Options;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LiveSplit.Networking
{
    /// <summary>
    /// WebSocket server that hosts connections from timer clients implementing
    /// the livesplit-core server protocol.
    ///
    /// In the original livesplit-core protocol, the timer IS the server.
    /// Here, we reverse that: we host the server and the timer connects to us.
    /// We send commands to the timer and receive responses / events.
    /// </summary>
    public class WebSocketServer : IDisposable
    {
        private readonly HttpListener _httpListener;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly List<WebSocket> _clients = new List<WebSocket>();
        private readonly object _clientsLock = new object();
        private readonly string _url;

        // For request-response pattern
        private readonly ConcurrentDictionary<WebSocket, BlockingCollection<string>> _responseQueues
            = new ConcurrentDictionary<WebSocket, BlockingCollection<string>>();

        public event EventHandler<string> EventReceived;
        public event EventHandler<TimerStateUpdate> TimerStateUpdated;
        public event EventHandler ClientConnected;
        public event EventHandler ClientDisconnected;

        public bool HasConnectedClients
        {
            get
            {
                lock (_clientsLock)
                    return _clients.Any(c => c.State == WebSocketState.Open);
            }
        }

        public WebSocketServer(string url = "http://localhost:16835/")
        {
            _url = url;
            _httpListener = new HttpListener();
            _httpListener.Prefixes.Add(url);
        }

        public async Task StartAsync()
        {
            _httpListener.Start();
            Log.Info($"[WebSocket] Server listening on {_url}");

            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    var context = await _httpListener.GetContextAsync();
                    if (context.Request.IsWebSocketRequest)
                    {
                        var wsContext = await context.AcceptWebSocketAsync(null);
                        _ = Task.Run(() => HandleClientAsync(wsContext.WebSocket));
                    }
                    else
                    {
                        context.Response.StatusCode = 400;
                        context.Response.Close();
                    }
                }
                catch (ObjectDisposedException) { break; }
                catch (HttpListenerException) { break; }
                catch (Exception ex)
                {
                    Log.Error(ex);
                }
            }
        }

        private async Task HandleClientAsync(WebSocket ws)
        {
            var responseQueue = new BlockingCollection<string>();
            _responseQueues[ws] = responseQueue;

            lock (_clientsLock)
                _clients.Add(ws);

            Log.Info("[WebSocket] Timer client connected");
            ClientConnected?.Invoke(this, EventArgs.Empty);

            var buffer = new byte[8192];
            var messageBuffer = new StringBuilder();

            try
            {
                while (ws.State == WebSocketState.Open && !_cts.IsCancellationRequested)
                {
                    var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), _cts.Token);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                        break;
                    }

                    if (result.MessageType == WebSocketMessageType.Text)
                    {
                        messageBuffer.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));

                        if (result.EndOfMessage)
                        {
                            string message = messageBuffer.ToString();
                            messageBuffer.Clear();
                            ProcessIncomingMessage(ws, message, responseQueue);
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            catch (Exception ex)
            {
                Log.Error(ex);
            }
            finally
            {
                lock (_clientsLock)
                    _clients.Remove(ws);

                _responseQueues.TryRemove(ws, out _);
                responseQueue.Dispose();

                Log.Info("[WebSocket] Timer client disconnected");
                ClientDisconnected?.Invoke(this, EventArgs.Empty);

                if (ws.State != WebSocketState.Closed && ws.State != WebSocketState.Aborted)
                {
                    try { ws.Dispose(); } catch { }
                }
            }
        }

        private void ProcessIncomingMessage(WebSocket ws, string message, BlockingCollection<string> responseQueue)
        {
            try
            {
                // Messages from the timer could be:
                // 1. Event: { "event": "Splitted" }
                // 2. Response: { "success": ... } or { "error": ... }
                // We split the message by newlines as multiple JSON objects may arrive together
                foreach (string line in message.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed))
                        continue;

                    var json = JObject.Parse(trimmed);

                    if (json.ContainsKey("event"))
                    {
                        string eventName = json["event"].ToString();
                        HandleEvent(eventName);
                        EventReceived?.Invoke(this, eventName);
                    }
                    else
                    {
                        // It's a response (success or error)
                        responseQueue.TryAdd(trimmed, TimeSpan.FromMilliseconds(100));
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex);
            }
        }

        private void HandleEvent(string eventName)
        {
            var update = new TimerStateUpdate();

            switch (eventName)
            {
                case "Started":
                    update.Phase = TimerPhase.Running;
                    update.SplitIndex = 0;
                    break;
                case "Splitted":
                    update.DidSplit = true;
                    break;
                case "Finished":
                    update.Phase = TimerPhase.Ended;
                    break;
                case "Reset":
                    update.Phase = TimerPhase.NotRunning;
                    update.SplitIndex = 0;
                    break;
                case "Paused":
                    update.Phase = TimerPhase.Paused;
                    break;
                case "Resumed":
                case "PausesUndoneAndResumed":
                    update.Phase = TimerPhase.Running;
                    break;
                case "SplitUndone":
                    update.DidUndoSplit = true;
                    break;
                case "SplitSkipped":
                    update.DidSkipSplit = true;
                    break;
                case "PausesUndone":
                case "ComparisonChanged":
                case "TimingMethodChanged":
                case "GameTimeInitialized":
                case "GameTimeSet":
                case "GameTimePaused":
                case "GameTimeResumed":
                case "LoadingTimesSet":
                case "CustomVariableSet":
                    // Informational events that don't change phase/splits
                    return;
                default:
                    Log.Info($"[WebSocket] Unknown event: {eventName}");
                    return;
            }

            TimerStateUpdated?.Invoke(this, update);
        }

        /// <summary>
        /// Sends a message to all connected clients.
        /// </summary>
        public void SendToAll(string message)
        {
            byte[] data = Encoding.UTF8.GetBytes(message);
            var segment = new ArraySegment<byte>(data);

            WebSocket[] clients;
            lock (_clientsLock)
                clients = _clients.Where(c => c.State == WebSocketState.Open).ToArray();

            foreach (var client in clients)
            {
                try
                {
                    client.SendAsync(segment, WebSocketMessageType.Text, true, CancellationToken.None)
                        .GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Log.Error(ex);
                }
            }
        }

        /// <summary>
        /// Sends a command and waits for the response from the first connected client.
        /// </summary>
        public string SendAndWaitForResponse(string message, int timeoutMs = 2000)
        {
            WebSocket client;
            BlockingCollection<string> responseQueue;

            lock (_clientsLock)
                client = _clients.FirstOrDefault(c => c.State == WebSocketState.Open);

            if (client == null)
                return null;

            if (!_responseQueues.TryGetValue(client, out responseQueue))
                return null;

            // Clear any stale responses
            while (responseQueue.TryTake(out _)) { }

            // Send the command
            byte[] data = Encoding.UTF8.GetBytes(message);
            try
            {
                client.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Text, true, CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                return null;
            }

            // Wait for response
            if (responseQueue.TryTake(out string response, timeoutMs))
                return response;

            return null;
        }

        public void Dispose()
        {
            _cts.Cancel();

            lock (_clientsLock)
            {
                foreach (var client in _clients.ToArray())
                {
                    try
                    {
                        if (client.State == WebSocketState.Open)
                            client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Server shutting down", CancellationToken.None)
                                .GetAwaiter().GetResult();
                    }
                    catch { }
                    try { client.Dispose(); } catch { }
                }
                _clients.Clear();
            }

            try { _httpListener.Stop(); } catch { }
            try { _httpListener.Close(); } catch { }
            _cts.Dispose();
        }
    }

    /// <summary>
    /// Represents a state update from timer events.
    /// </summary>
    public class TimerStateUpdate
    {
        public TimerPhase? Phase { get; set; }
        public int? SplitIndex { get; set; }
        public bool DidSplit { get; set; }
        public bool DidUndoSplit { get; set; }
        public bool DidSkipSplit { get; set; }
    }
}
