using System;

using LiveSplit.Networking;
using LiveSplit.Options;

namespace LiveSplit.Model
{
    /// <summary>
    /// Timer model that forwards all operations to a remote timer via WebSocket.
    /// Implements the same interface that ASL scripts expect.
    /// </summary>
    public class TimerModel : ITimerModel
    {
        private LiveSplitState _state;
        public LiveSplitState CurrentState
        {
            get => _state;
            set
            {
                _state = value;
                _state?.RegisterTimerModel(this);
                // Pick up the command sender from the state
                if (_state?.CommandSender != null)
                    CommandSender = _state.CommandSender;
            }
        }

        /// <summary>
        /// The WebSocket server instance used to send commands to the connected timer.
        /// </summary>
        public TimerCommandSender CommandSender { get; set; }

        public void Start()
        {
            Log.Info("[TimerModel] Start");
            CommandSender?.SendCommand("start");
        }

        public void Split()
        {
            Log.Info("[TimerModel] Split");
            CommandSender?.SendCommand("split");
        }

        public void Reset()
        {
            Log.Info("[TimerModel] Reset");
            CommandSender?.SendCommand("reset");
        }

        public void Reset(bool updateSplits)
        {
            Log.Info($"[TimerModel] Reset (saveAttempt={updateSplits})");
            CommandSender?.SendCommand("reset", updateSplits ? "true" : "false");
        }

        public void Pause()
        {
            Log.Info("[TimerModel] Pause");
            CommandSender?.SendCommand("togglePauseOrStart");
        }

        public void UndoSplit()
        {
            Log.Info("[TimerModel] UndoSplit");
            CommandSender?.SendCommand("undoSplit");
        }

        public void SkipSplit()
        {
            Log.Info("[TimerModel] SkipSplit");
            CommandSender?.SendCommand("skipSplit");
        }

        public void InitializeGameTime()
        {
            Log.Info("[TimerModel] InitializeGameTime");
            CurrentState.IsGameTimeInitialized = true;
            CommandSender?.SendCommand("initializeGameTime");
        }

        public void SetGameTime(TimeSpan gameTime)
        {
            CommandSender?.SendSetGameTime(gameTime);
        }

        public void PauseGameTime()
        {
            CommandSender?.SendCommand("pauseGameTime");
        }

        public void ResumeGameTime()
        {
            CommandSender?.SendCommand("resumeGameTime");
        }

        public void SetLoadingTimes(TimeSpan loadingTimes)
        {
            CommandSender?.SendSetLoadingTimes(loadingTimes);
        }

        public void SetCustomVariable(string key, string value)
        {
            CommandSender?.SendSetCustomVariable(key, value);
        }
    }
}
