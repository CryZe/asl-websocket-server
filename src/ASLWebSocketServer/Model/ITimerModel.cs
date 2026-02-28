namespace LiveSplit.Model
{
    public interface ITimerModel
    {
        LiveSplitState CurrentState { get; set; }

        void Start();
        void Split();
        void Reset();
        void Reset(bool updateSplits);
        void Pause();
        void UndoSplit();
        void SkipSplit();
        void InitializeGameTime();
    }
}
