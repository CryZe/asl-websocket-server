using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using LiveSplit.ASL;
using LiveSplit.Model;
using LiveSplit.Networking;
using LiveSplit.Options;

using Newtonsoft.Json.Linq;

namespace LiveSplit
{
    class Program
    {
        private static ASLScript _script;
        private static LiveSplitState _state;
        private static WebSocketServer _wsServer;
        private static TimerCommandSender _commandSender;
        private static FileSystemWatcher _fsWatcher;
        private static volatile bool _doReload;
        private static string _scriptPath;
        private static int _updateInterval = 15; // ~66 Hz default

        static void Main(string[] args)
        {
            Console.Title = "ASL WebSocket Server";
            Log.Info("ASL WebSocket Server starting...");

            // Parse command line arguments
            string wsUrl = "http://localhost:16835/";

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--script":
                    case "-s":
                        if (i + 1 < args.Length)
                            _scriptPath = args[++i];
                        break;
                    case "--url":
                    case "-u":
                        if (i + 1 < args.Length)
                            wsUrl = args[++i];
                        break;
                    case "--help":
                    case "-h":
                        PrintUsage();
                        return;
                }
            }

            if (string.IsNullOrEmpty(_scriptPath))
            {
                Console.Write("Enter path to ASL script: ");
                _scriptPath = Console.ReadLine()?.Trim().Trim('"');
            }

            if (string.IsNullOrEmpty(_scriptPath) || !File.Exists(_scriptPath))
            {
                Log.Error($"ASL script not found: {_scriptPath}");
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
                return;
            }

            _scriptPath = Path.GetFullPath(_scriptPath);
            Log.Info($"Script: {_scriptPath}");
            Log.Info($"WebSocket URL: {wsUrl}");

            // Initialize state
            _state = new LiveSplitState();

            // Initialize WebSocket server
            _wsServer = new WebSocketServer(wsUrl);
            _commandSender = new TimerCommandSender(_wsServer);

            // Inject command sender into state so TimerModel picks it up
            _state.CommandSender = _commandSender;

            // Wire up timer state updates from WebSocket events
            _wsServer.TimerStateUpdated += OnTimerStateUpdated;
            _wsServer.ClientConnected += (s, e) =>
            {
                Log.Info("[Main] Timer client connected - ready to send commands");
                SyncTimerState();
            };
            _wsServer.ClientDisconnected += (s, e) => Log.Info("[Main] Timer client disconnected");

            // Setup file watcher for hot-reload
            SetupFileWatcher();

            // Start WebSocket server in background
            Task.Run(() => _wsServer.StartAsync());

            // Load and run the script
            LoadScript();

            // Main update loop
            Log.Info("[Main] Entering main update loop. Press Ctrl+C to exit.");
            var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            RunUpdateLoop(cts.Token);

            // Cleanup
            CleanupScript();
            _fsWatcher?.Dispose();
            _wsServer?.Dispose();
            Log.Info("[Main] Server stopped.");
        }

        private static void RunUpdateLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    // Check for script reload
                    if (_doReload)
                    {
                        _doReload = false;
                        Log.Info("[Main] Reloading script...");
                        CleanupScript();
                        LoadScript();
                    }

                    // Run ASL update
                    if (_script != null)
                    {
                        _script.Update(_state);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error(ex);
                }

                Thread.Sleep(_updateInterval);
            }
        }

        /// <summary>
        /// One-time state sync when a timer client connects.
        /// After this, we rely entirely on events to track state changes.
        /// </summary>
        private static void SyncTimerState()
        {
            try
            {
                string response = _commandSender.SendQuery("getCurrentState");
                if (response != null)
                {
                    var json = JObject.Parse(response);
                    if (json.ContainsKey("success") && json["success"] != null)
                    {
                        var success = json["success"];
                        if (success.Type == JTokenType.Object)
                        {
                            string stateStr = success["state"]?.ToString();
                            switch (stateStr)
                            {
                                case "NotRunning":
                                    _state.CurrentPhase = TimerPhase.NotRunning;
                                    _state.CurrentSplitIndex = 0;
                                    break;
                                case "Running":
                                    _state.CurrentPhase = TimerPhase.Running;
                                    if (success["index"] != null)
                                        _state.CurrentSplitIndex = success["index"].ToObject<int>();
                                    break;
                                case "Paused":
                                    _state.CurrentPhase = TimerPhase.Paused;
                                    if (success["index"] != null)
                                        _state.CurrentSplitIndex = success["index"].ToObject<int>();
                                    break;
                                case "Ended":
                                    _state.CurrentPhase = TimerPhase.Ended;
                                    break;
                            }
                            Log.Info($"[Main] Synced timer state: {_state.CurrentPhase}, split index: {_state.CurrentSplitIndex}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[Main] Initial timer state sync failed: {ex.Message}");
            }
        }

        private static void OnTimerStateUpdated(object sender, TimerStateUpdate update)
        {
            if (update.Phase.HasValue)
            {
                var oldPhase = _state.CurrentPhase;
                _state.CurrentPhase = update.Phase.Value;

                if (update.Phase == TimerPhase.Running && oldPhase == TimerPhase.NotRunning)
                    _state.FireOnStart();
                else if (update.Phase == TimerPhase.NotRunning && oldPhase != TimerPhase.NotRunning)
                    _state.FireOnReset(oldPhase);
                else if (update.Phase == TimerPhase.Paused && oldPhase == TimerPhase.Running)
                    _state.FireOnPause();
                else if (update.Phase == TimerPhase.Running && oldPhase == TimerPhase.Paused)
                    _state.FireOnResume();
            }

            if (update.SplitIndex.HasValue)
                _state.CurrentSplitIndex = update.SplitIndex.Value;

            if (update.DidSplit)
            {
                _state.CurrentSplitIndex++;
                _state.FireOnSplit();
            }

            if (update.DidUndoSplit)
            {
                if (_state.CurrentSplitIndex > 0)
                    _state.CurrentSplitIndex--;
                _state.FireOnUndoSplit();
            }

            if (update.DidSkipSplit)
            {
                _state.CurrentSplitIndex++;
                _state.FireOnSkipSplit();
            }
        }

        private static void LoadScript()
        {
            try
            {
                Log.Info($"[Main] Loading ASL script: {_scriptPath}");

                string code = File.ReadAllText(_scriptPath);
                _script = ASLParser.Parse(code);

                _script.RefreshRateChanged += (sender, rate) =>
                {
                    _updateInterval = (int)Math.Round(1000 / rate);
                    Log.Info($"[Main] Update interval changed to {_updateInterval}ms ({rate:F1} Hz)");
                };
                _updateInterval = (int)Math.Round(1000 / _script.RefreshRate);

                _script.GameVersionChanged += (sender, version) =>
                {
                    Log.Info($"[Main] Game version: {version}");
                };

                // Set up the timer model's command sender
                // The script creates its own TimerModel in Update(), but we need to
                // wire it to our command sender. We do this by hooking into the state.
                _state.RegisterTimerModel(null);

                // Run startup
                ASLSettings settings = _script.RunStartup(_state);
                Log.Info($"[Main] Script loaded. Settings: {settings.OrderedSettings.Count} custom, {settings.BasicSettings.Count} basic");

                // Log basic settings
                foreach (var kvp in settings.BasicSettings)
                    Log.Info($"[Main]   Basic setting '{kvp.Key}' = {kvp.Value.Value}");
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                _script = null;
            }
        }

        private static void CleanupScript()
        {
            if (_script == null)
                return;

            try
            {
                _script.RunShutdown(_state);
            }
            catch (Exception ex)
            {
                Log.Error(ex);
            }
            finally
            {
                _script = null;
            }
        }

        private static void SetupFileWatcher()
        {
            _fsWatcher = new FileSystemWatcher
            {
                Path = Path.GetDirectoryName(_scriptPath),
                Filter = Path.GetFileName(_scriptPath),
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName
            };

            _fsWatcher.Changed += async (s, e) =>
            {
                await Task.Delay(200);
                _doReload = true;
            };
            _fsWatcher.Renamed += async (s, e) =>
            {
                await Task.Delay(200);
                _doReload = true;
            };
            _fsWatcher.EnableRaisingEvents = true;
        }

        private static void PrintUsage()
        {
            Console.WriteLine("ASL WebSocket Server");
            Console.WriteLine();
            Console.WriteLine("Usage: ASLWebSocketServer [options]");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  -s, --script <path>   Path to the ASL script file");
            Console.WriteLine("  -u, --url <url>       WebSocket server URL (default: http://localhost:16835/)");
            Console.WriteLine("  -h, --help            Show this help message");
            Console.WriteLine();
            Console.WriteLine("The server hosts a WebSocket endpoint that a timer client (implementing the");
            Console.WriteLine("livesplit-core server protocol) can connect to. The ASL script reads game");
            Console.WriteLine("memory and sends timer commands (start, split, reset, etc.) to the client.");
        }
    }
}
