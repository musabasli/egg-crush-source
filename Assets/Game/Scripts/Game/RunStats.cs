using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// Score, wave number and upgrade levels of the current run, plus the best score of all runs.
    /// The score and the best score live in masked values with a check (SecureInt), so a memory scanner does not
    /// find them and an edit is noticed. The best score is saved with PlayerPrefs as text with a keyed checksum
    /// (SaveCodec), and a save that fails its check is ignored. Every PlayerPrefs call sits in its own small method
    /// and is guarded, because storage can be blocked inside a browser iframe and must never break the game.
    /// </summary>
    public sealed class RunStats
    {
        private readonly SecureInt score;
        private readonly SecureInt best;

        public int Wave;
        public int Crushes;

        /// <summary>How many upgrades were picked in this run.</summary>
        public int Picks;

        /// <summary>How many enemies spawned in this run.</summary>
        public int EnemiesSpawned;

        public bool NewBest;

        /// <summary>A saved best score was found but failed its check, so it was ignored.</summary>
        public bool SaveRejected;

        /// <summary>How many times each upgrade was taken this run, indexed by (int)UpgradeId.</summary>
        public readonly int[] UpgradeStacks = new int[UpgradeCatalog.Count];

        public RunStats() : this(Environment.TickCount)
        {
        }

        public RunStats(int seed)
        {
            score = new SecureInt(seed);
            best = new SecureInt(unchecked(seed * 31 + 7));
        }

        /// <summary>The score of this run. Reading it checks the mask.</summary>
        public int Score
        {
            get { return score.Value; }
        }

        /// <summary>The best score so far, including the saved one.</summary>
        public int Best
        {
            get { return best.Value; }
        }

        /// <summary>A masked number was found edited when it was read.</summary>
        public bool ScoreTampered
        {
            get { return score.Tampered || best.Tampered; }
        }

        /// <summary>Start a fresh run. The best score is kept.</summary>
        public void Reset()
        {
            score.Reset(0);
            Wave = 0;
            Crushes = 0;
            Picks = 0;
            EnemiesSpawned = 0;
            NewBest = false;
            Array.Clear(UpgradeStacks, 0, UpgradeStacks.Length);
        }

        public void AddScore(int points)
        {
            if (points > 0)
            {
                score.Add(points);
            }
        }

        /// <summary>Store the same numbers under new keys. Call it now and then so the stored words keep changing.</summary>
        public void Rekey()
        {
            score.Rekey();
            best.Rekey();
        }

        /// <summary>Read the saved best score. A missing save means 0. A save that fails its check is ignored.</summary>
        public void LoadBest()
        {
            SaveRejected = false;
            int loaded = 0;
            try
            {
                string text = ReadStoredBest();
                if (!string.IsNullOrEmpty(text) && !SaveCodec.TryDecode(text, out loaded))
                {
                    SaveRejected = true;
                    loaded = 0;
                }
            }
            catch (Exception)
            {
                loaded = 0;
            }

            best.Reset(loaded);
        }

        /// <summary>
        /// Call when a run ends. Raises the best score if this run beat it, and saves it when persist is true.
        /// A run whose masked numbers were edited never counts. Returns true for a new best.
        /// </summary>
        public bool CommitBest(bool persist)
        {
            NewBest = false;
            int current = score.Value;
            int record = best.Value;
            if (ScoreTampered || current <= 0 || current <= record)
            {
                return false;
            }

            best.Set(current);
            NewBest = true;
            if (persist)
            {
                try
                {
                    WriteStoredBest(SaveCodec.Encode(current));
                }
                catch (Exception)
                {
                    // Storage is unavailable. The best score stays in memory for this session.
                }
            }

            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ReadStoredBest()
        {
            return PlayerPrefs.GetString(GameTuning.BestScoreKey, string.Empty);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WriteStoredBest(string value)
        {
            PlayerPrefs.SetString(GameTuning.BestScoreKey, value);
            PlayerPrefs.Save();
        }
    }
}
