using System;
using System.Collections.Generic;

using LiveSplit.Networking;
using LiveSplit.Options;

namespace LiveSplit.Model
{
    /// <summary>
    /// Represents the state of the timer. In this standalone version, the state
    /// is maintained locally and commands are forwarded to a remote timer via
    /// WebSocket using the livesplit-core server protocol.
    /// </summary>
    public class LiveSplitState
    {
        /// <summary>
        /// The command sender to use for communicating with the remote timer.
        /// Set this before loading the ASL script so that TimerModel picks it up.
        /// </summary>
        public TimerCommandSender CommandSender { get; set; }

        public event EventHandler OnStart;
        public event EventHandler OnSplit;
        public event EventHandler<TimerPhase> OnReset;
        public event EventHandler OnPause;
        public event EventHandler OnResume;
        public event EventHandler OnUndoSplit;
        public event EventHandler OnSkipSplit;

        // Timer phase as known locally (updated from remote events)
        public TimerPhase CurrentPhase { get; set; } = TimerPhase.NotRunning;

        public TimingMethod CurrentTimingMethod { get; set; } = TimingMethod.RealTime;
        public string CurrentComparison { get; set; } = "Personal Best";

        public int CurrentSplitIndex { get; set; }

        public List<Segment> Segments { get; set; } = new List<Segment>();

        public Segment CurrentSplit =>
            (CurrentSplitIndex >= 0 && CurrentSplitIndex < Segments.Count)
                ? Segments[CurrentSplitIndex]
                : null;

        // Game time tracking
        private bool _isGameTimePaused;
        public bool IsGameTimePaused
        {
            get => _isGameTimePaused;
            set
            {
                if (value != _isGameTimePaused)
                {
                    _isGameTimePaused = value;
                    IsGameTimePausedChanged?.Invoke(this, value);
                }
            }
        }

        public event EventHandler<bool> IsGameTimePausedChanged;

        private bool _isGameTimeInitialized;
        public bool IsGameTimeInitialized
        {
            get => _isGameTimeInitialized;
            set => _isGameTimeInitialized = value;
        }

        // Loading times
        public TimeSpan LoadingTimes { get; set; } = TimeSpan.Zero;

        // Current time (can be set from remote queries)
        public Time CurrentTime { get; set; }

        // Custom variables
        public Dictionary<string, string> CustomVariables { get; } = new Dictionary<string, string>();

        public void SetGameTime(TimeSpan? gameTime)
        {
            GameTimeSet?.Invoke(this, gameTime);
        }

        public event EventHandler<TimeSpan?> GameTimeSet;

        public void SetLoadingTimes(TimeSpan loadingTimes)
        {
            LoadingTimes = loadingTimes;
            LoadingTimesSet?.Invoke(this, loadingTimes);
        }

        public event EventHandler<TimeSpan> LoadingTimesSet;

        public void RegisterTimerModel(ITimerModel model)
        {
            // Wire up the timer model's events to our own
        }

        // Methods to fire events (called by the timer model / event handling)
        internal void FireOnStart() => OnStart?.Invoke(this, EventArgs.Empty);
        internal void FireOnSplit() => OnSplit?.Invoke(this, EventArgs.Empty);
        internal void FireOnReset(TimerPhase oldPhase) => OnReset?.Invoke(this, oldPhase);
        internal void FireOnPause() => OnPause?.Invoke(this, EventArgs.Empty);
        internal void FireOnResume() => OnResume?.Invoke(this, EventArgs.Empty);
        internal void FireOnUndoSplit() => OnUndoSplit?.Invoke(this, EventArgs.Empty);
        internal void FireOnSkipSplit() => OnSkipSplit?.Invoke(this, EventArgs.Empty);
    }
}
