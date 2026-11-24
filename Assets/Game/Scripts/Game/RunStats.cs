using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// Score, wave number and upgrade levels of the current run, plus the best score of all runs.
    /// The best score is kept with PlayerPrefs. Every PlayerPrefs call sits in its own small method and is
    /// guarded, because storage can be blocked inside a browser iframe and must never break the game.
    /// </summary>
    public sealed class RunStats
    {
        public int Score;
        public int Best;
        public bool NewBest;
        public int Wave;
        public int Crushes;

        /// <summary>How many times each upgrade was taken this run, indexed by (int)UpgradeId.</summary>
        public readonly int[] UpgradeStacks = new int[UpgradeCatalog.Count];

        /// <summary>Start a fresh run. The best score is kept.</summary>
        public void Reset()
        {
            Score = 0;
            Wave = 0;
            Crushes = 0;
            NewBest = false;
            Array.Clear(UpgradeStacks, 0, UpgradeStacks.Length);
        }

        public void AddScore(int points)
        {
            if (points > 0)
            {
                Score += points;
            }
        }

        public void LoadBest()
        {
            try
            {
                Best = Mathf.Max(0, ReadStoredBest());
            }
            catch (Exception)
            {
                Best = 0;
            }
        }

        /// <summary>
        /// Call when a run ends. Raises the best score if this run beat it, and saves it when persist is true.
        /// Returns true for a new best.
        /// </summary>
        public bool CommitBest(bool persist)
        {
            NewBest = false;
            if (Score <= 0 || Score <= Best)
            {
                return false;
            }

            Best = Score;
            NewBest = true;
            if (persist)
            {
                try
                {
                    WriteStoredBest(Best);
                }
                catch (Exception)
                {
                    // Storage is unavailable. The best score stays in memory for this session.
                }
            }

            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ReadStoredBest()
        {
            return PlayerPrefs.GetInt(GameTuning.BestScoreKey, 0);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WriteStoredBest(int value)
        {
            PlayerPrefs.SetInt(GameTuning.BestScoreKey, value);
            PlayerPrefs.Save();
        }
    }
}
