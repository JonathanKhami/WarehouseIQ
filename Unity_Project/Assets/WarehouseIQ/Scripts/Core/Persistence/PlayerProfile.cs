using System;
using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>
    /// Everything saved between sessions. Public fields + [Serializable] so Unity's JsonUtility
    /// can read and write it without extra libraries. The Unity SaveManager handles the file;
    /// this class holds the rules (best scores, history limit, validation), so they are testable.
    /// </summary>
    [Serializable]
    public sealed class PlayerProfile
    {
        public const int CurrentVersion = 1;
        public const int MaxHistory = 20;

        public int SaveVersion = CurrentVersion;
        public int SelectedDifficulty = (int)Difficulty.Normal;
        public int SelectedStrategy = (int)SchedulingStrategy.PriorityDistance;
        public int HighScore;
        public float BestCompletionRate;
        /// <summary>0 means "no completed shift yet".</summary>
        public float BestAverageDeliveryTime;
        public int ShiftsPlayed;
        public int ShiftsWon;
        public List<ShiftResult> History = new List<ShiftResult>();

        public static PlayerProfile CreateDefault() => new PlayerProfile();

        /// <summary>Updates records with a finished shift. Returns true if a new high score was set.</summary>
        public bool RecordShift(ShiftResult result)
        {
            if (result == null) return false;
            ShiftsPlayed++;
            if (result.Won) ShiftsWon++;
            bool newHigh = result.FinalScore > HighScore;
            if (newHigh) HighScore = result.FinalScore;
            if (result.CompletionRate > BestCompletionRate) BestCompletionRate = result.CompletionRate;
            if (result.OrdersCompleted > 0 &&
                (BestAverageDeliveryTime <= 0f || result.AverageDeliveryTime < BestAverageDeliveryTime))
                BestAverageDeliveryTime = result.AverageDeliveryTime;
            History.Insert(0, result);
            if (History.Count > MaxHistory) History.RemoveRange(MaxHistory, History.Count - MaxHistory);
            return newHigh;
        }

        /// <summary>
        /// Repairs values that could come from a hand-edited or corrupted file. Returns false if the
        /// data was unusable and the caller should fall back to defaults.
        /// </summary>
        public bool Sanitize()
        {
            if (SaveVersion <= 0 || SaveVersion > CurrentVersion) return false;
            if (!Enum.IsDefined(typeof(Difficulty), SelectedDifficulty)) SelectedDifficulty = (int)Difficulty.Normal;
            if (!Enum.IsDefined(typeof(SchedulingStrategy), SelectedStrategy)) SelectedStrategy = (int)SchedulingStrategy.PriorityDistance;
            if (HighScore < 0) HighScore = 0;
            if (float.IsNaN(BestCompletionRate) || BestCompletionRate < 0f || BestCompletionRate > 100f) BestCompletionRate = 0f;
            if (float.IsNaN(BestAverageDeliveryTime) || BestAverageDeliveryTime < 0f) BestAverageDeliveryTime = 0f;
            if (ShiftsPlayed < 0) ShiftsPlayed = 0;
            if (ShiftsWon < 0 || ShiftsWon > ShiftsPlayed) ShiftsWon = Math.Max(0, Math.Min(ShiftsWon, ShiftsPlayed));
            if (History == null) History = new List<ShiftResult>();
            History.RemoveAll(h => h == null);
            if (History.Count > MaxHistory) History.RemoveRange(MaxHistory, History.Count - MaxHistory);
            return true;
        }
    }
}
