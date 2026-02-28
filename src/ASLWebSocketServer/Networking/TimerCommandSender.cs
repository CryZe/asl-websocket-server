using System;
using System.Globalization;

using LiveSplit.Options;

namespace LiveSplit.Networking
{
    /// <summary>
    /// Sends timer commands via the WebSocket server to the connected timer client,
    /// using the livesplit-core server protocol format.
    /// </summary>
    public class TimerCommandSender
    {
        private readonly WebSocketServer _server;

        public TimerCommandSender(WebSocketServer server)
        {
            _server = server;
        }

        public void SendCommand(string command)
        {
            string json = $"{{\"command\":\"{command}\"}}";
            _server.SendToAll(json);
        }

        public void SendCommand(string command, string saveAttemptValue)
        {
            string json;
            if (command == "reset")
            {
                json = $"{{\"command\":\"reset\",\"saveAttempt\":{saveAttemptValue}}}";
            }
            else
            {
                json = $"{{\"command\":\"{command}\"}}";
            }
            _server.SendToAll(json);
        }

        public void SendSetGameTime(TimeSpan gameTime)
        {
            string time = FormatTimeSpan(gameTime);
            string json = $"{{\"command\":\"setGameTime\",\"time\":\"{time}\"}}";
            _server.SendToAll(json);
        }

        public void SendSetLoadingTimes(TimeSpan loadingTimes)
        {
            string time = FormatTimeSpan(loadingTimes);
            string json = $"{{\"command\":\"setLoadingTimes\",\"time\":\"{time}\"}}";
            _server.SendToAll(json);
        }

        public void SendSetCustomVariable(string key, string value)
        {
            // Escape JSON strings
            key = EscapeJsonString(key);
            value = EscapeJsonString(value);
            string json = $"{{\"command\":\"setCustomVariable\",\"key\":\"{key}\",\"value\":\"{value}\"}}";
            _server.SendToAll(json);
        }

        /// <summary>
        /// Sends a GetCurrentState command and returns the response.
        /// </summary>
        public string SendQuery(string command)
        {
            string json = $"{{\"command\":\"{command}\"}}";
            return _server.SendAndWaitForResponse(json);
        }

        private static string FormatTimeSpan(TimeSpan ts)
        {
            // livesplit-core format: seconds.nanoseconds (e.g., "123.456000000")
            long totalSeconds = (long)ts.TotalSeconds;
            int nanos = (int)((ts.TotalSeconds - totalSeconds) * 1_000_000_000);
            if (nanos < 0)
            {
                totalSeconds -= 1;
                nanos += 1_000_000_000;
            }
            return $"{totalSeconds}.{Math.Abs(nanos):D9}";
        }

        private static string EscapeJsonString(string s)
        {
            return s?.Replace("\\", "\\\\")
                     .Replace("\"", "\\\"")
                     .Replace("\n", "\\n")
                     .Replace("\r", "\\r")
                     .Replace("\t", "\\t");
        }
    }
}
