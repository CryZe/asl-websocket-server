using System;

namespace LiveSplit.Model
{
    /// <summary>
    /// Represents a segment (split) in a speedrun.
    /// </summary>
    public class Segment
    {
        public string Name { get; set; }
        public Time SplitTime { get; set; }
        public Time BestSegmentTime { get; set; }
        public Time PersonalBestSplitTime { get; set; }

        public Segment(string name)
        {
            Name = name;
            SplitTime = default;
            BestSegmentTime = default;
            PersonalBestSplitTime = default;
        }
    }

    /// <summary>
    /// Represents a pair of real time and game time.
    /// </summary>
    public struct Time
    {
        public TimeSpan? RealTime { get; set; }
        public TimeSpan? GameTime { get; set; }

        public Time(TimeSpan? realTime, TimeSpan? gameTime)
        {
            RealTime = realTime;
            GameTime = gameTime;
        }

        public TimeSpan? this[TimingMethod method]
        {
            get => method == TimingMethod.RealTime ? RealTime : GameTime;
            set
            {
                if (method == TimingMethod.RealTime) RealTime = value;
                else GameTime = value;
            }
        }
    }
}
