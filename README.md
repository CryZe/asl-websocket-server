# ASL WebSocket Server

A standalone Auto Splitter Language (ASL) runtime that reads game memory and sends timer commands over WebSocket using the [livesplit-core server protocol](https://github.com/LiveSplit/livesplit-core/blob/master/src/networking/server_protocol.rs).

This lets you use existing [LiveSplit ASL scripts](https://github.com/LiveSplit/LiveSplit.ScriptableAutoSplit) with any timer that implements the livesplit-core server protocol — no LiveSplit installation required.

## How it works

```
┌──────────────┐         WebSocket          ┌──────────────┐
│  ASL Script   │──── commands ────────────►│    Timer      │
│  (this app)   │◄─── events ──────────────│  (client)     │
└──────┬───────┘                            └──────────────┘
       │
       │ ReadProcessMemory
       ▼
┌──────────────┐
│    Game       │
└──────────────┘
```

1. The server loads and compiles an ASL script
2. The script attaches to the game process and reads memory values
3. A timer client connects via WebSocket
4. When the script detects splits/starts/resets, the server sends commands (`start`, `split`, `reset`, `setGameTime`, etc.) to the timer
5. The timer sends back events (`Started`, `Splitted`, `Reset`, etc.) to keep state in sync

## Requirements

- Windows (uses Win32 APIs for process memory reading)
- [.NET Framework 4.8.1](https://dotnet.microsoft.com/download/dotnet-framework) runtime
- [.NET SDK 6.0+](https://dotnet.microsoft.com/download) (for building)

## Building

```
dotnet build src\ASLWebSocketServer\ASLWebSocketServer.csproj
```

## Usage

```
ASLWebSocketServer [options]

Options:
  -s, --script <path>   Path to the ASL script file
  -u, --url <url>       WebSocket server URL (default: http://localhost:16835/)
  -h, --help            Show help
```

### Examples

```bash
# Run with a script
dotnet run --project src\ASLWebSocketServer\ASLWebSocketServer.csproj -- -s path\to\autosplitter.asl

# Custom WebSocket URL
dotnet run --project src\ASLWebSocketServer\ASLWebSocketServer.csproj -- -s script.asl -u http://localhost:8080/
```

If no script path is provided, you'll be prompted to enter one.

## Features

- **Full ASL compatibility** — Parses and runs ASL scripts using the same grammar, compiler, and runtime as [LiveSplit.ScriptableAutoSplit](https://github.com/LiveSplit/LiveSplit.ScriptableAutoSplit)
- **livesplit-core server protocol** — Sends JSON commands and receives events over WebSocket
- **Hot reload** — Automatically reloads the script when the file changes
- **Process memory reading** — `DeepPointer`, `SignatureScanner`, `MemoryWatcher`, and all `ProcessExtensions` from [LiveSplit.ComponentUtil](https://github.com/LiveSplit/LiveSplit)
- **Game time support** — `isLoading`, `gameTime`, `setGameTime`, `setLoadingTimes`, `initializeGameTime`, `pauseGameTime`, `resumeGameTime`
- **Event-driven state sync** — Timer state is tracked via events (`Started`, `Splitted`, `Reset`, `Paused`, `Resumed`, etc.) with a one-time `getCurrentState` query on connect

## Protocol

The server speaks the [livesplit-core server protocol](https://github.com/LiveSplit/livesplit-core/blob/master/src/networking/server_protocol.rs). Commands sent to the timer:

```json
{"command":"start"}
{"command":"split"}
{"command":"reset","saveAttempt":true}
{"command":"setGameTime","time":"123.456000000"}
{"command":"initializeGameTime"}
{"command":"pauseGameTime"}
{"command":"resumeGameTime"}
{"command":"setLoadingTimes","time":"5.000000000"}
```

Events received from the timer:

```json
{"event":"Started"}
{"event":"Splitted"}
{"event":"Finished"}
{"event":"Reset"}
{"event":"Paused"}
{"event":"Resumed"}
{"event":"SplitUndone"}
{"event":"SplitSkipped"}
```

## Project structure

```
src/ASLWebSocketServer/
├── ASL/                    # ASL language runtime (from LiveSplit.ScriptableAutoSplit)
│   ├── ASLGrammar.cs       # Irony grammar definition
│   ├── ASLParser.cs        # Script parser
│   ├── ASLMethod.cs        # Code block compiler (CSharpCodeProvider)
│   ├── ASLScript.cs        # Script runner (process attach, update loop)
│   ├── ASLState.cs         # State/value definitions + memory reading
│   ├── ASLSettings.cs      # Script settings
│   └── ASLExceptions.cs    # Compiler/runtime exceptions
├── ComponentUtil/          # Game memory utilities (from LiveSplit.Core)
│   ├── DeepPointer.cs      # Multi-level pointer dereferencing
│   ├── ProcessExtensions.cs# ReadProcessMemory, module enumeration, etc.
│   ├── MemoryWatcher.cs    # MemoryWatcher<T>, StringWatcher, MemoryWatcherList
│   ├── SignatureScanner.cs # AOB pattern scanning
│   └── WinAPI.cs           # P/Invoke declarations
├── Model/                  # Timer state model
│   ├── LiveSplitState.cs   # Local timer state + events
│   └── TimerModel.cs       # Forwards commands via WebSocket
├── Networking/             # WebSocket layer
│   ├── WebSocketServer.cs  # HttpListener-based WebSocket server
│   └── TimerCommandSender.cs # Formats livesplit-core protocol JSON
├── Options/
│   └── Log.cs              # Console + Trace logging
└── Program.cs              # Entry point, update loop, hot reload
```

## Acknowledgements

- [LiveSplit.ScriptableAutoSplit](https://github.com/LiveSplit/LiveSplit.ScriptableAutoSplit) — ASL runtime
- [LiveSplit](https://github.com/LiveSplit/LiveSplit) — ComponentUtil (DeepPointer, ProcessExtensions, MemoryWatcher, SignatureScanner)
- [livesplit-core](https://github.com/LiveSplit/livesplit-core) — Server protocol specification
