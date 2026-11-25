using System;
using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// Plans each wave and spawns its enemies at the rim, one after another. A wave has a budget that
    /// grows with the wave number, each enemy kind costs part of it, and new kinds unlock over time.
    /// The director only spawns. Counting what is alive and deciding that a wave is cleared is the flow's job.
    /// </summary>
    public sealed class WaveDirector
    {
        private readonly IArenaSim sim;
        private readonly EnemyKind[] queue = new EnemyKind[GameTuning.MaxEnemiesPerWave];
        private GameRng rng;
        private int queueCount;
        private int queueNext;
        private float spawnTimer;
        private float stuckTime;

        public WaveDirector(IArenaSim sim, int seed)
        {
            this.sim = sim;
            rng = new GameRng(seed);
        }

        /// <summary>The wave being spawned, counting from 1. Zero before the first wave.</summary>
        public int Wave { get; private set; }

        /// <summary>How many enemies this director has spawned since the last Reseed (the whole run).</summary>
        public int SpawnedTotal { get; private set; }

        /// <summary>Handed to every charger this director spawns: called when its wind-up starts.</summary>
        public Action<Egg> WindupStarted;

        /// <summary>How many enemies the current wave has in total.</summary>
        public int Planned
        {
            get { return queueCount; }
        }

        /// <summary>How many enemies of the current wave have not appeared yet.</summary>
        public int Remaining
        {
            get { return queueCount - queueNext; }
        }

        /// <summary>True once every enemy of the current wave has been spawned.</summary>
        public bool AllSpawned
        {
            get { return queueNext >= queueCount; }
        }

        /// <summary>Start over with a new random sequence and no wave.</summary>
        public void Reseed(int seed)
        {
            rng = new GameRng(seed);
            Wave = 0;
            SpawnedTotal = 0;
            queueCount = 0;
            queueNext = 0;
            spawnTimer = 0f;
            stuckTime = 0f;
        }

        public void BeginWave(int wave)
        {
            Wave = wave;
            queueCount = Plan(wave, ref rng, queue);
            queueNext = 0;
            spawnTimer = GameTuning.WaveIntroDelay;
            stuckTime = 0f;
        }

        /// <summary>
        /// Fill kinds with the enemies of a wave and return how many there are. The budget is spent on a
        /// guaranteed egg of any kind that unlocks in this wave first, then on a weighted pick among the
        /// kinds that are unlocked, affordable and below their cap for this wave. The result is shuffled.
        /// </summary>
        public static int Plan(int wave, ref GameRng rng, EnemyKind[] kinds)
        {
            float budget = GameTuning.BudgetBase + GameTuning.BudgetPerWave * wave;
            EnemyKind[] all = EnemyKinds.All;
            int count = 0;

            for (int i = 0; i < all.Length && count < kinds.Length; i++)
            {
                EnemyKind kind = all[i];
                if (kind.MinWave == wave && kind.Cost <= budget)
                {
                    kinds[count++] = kind;
                    budget -= kind.Cost;
                }
            }

            while (budget >= 1f && count < kinds.Length)
            {
                float total = 0f;
                for (int i = 0; i < all.Length; i++)
                {
                    if (CanAdd(all[i], wave, budget, kinds, count))
                    {
                        total += all[i].Weight;
                    }
                }

                if (total <= 0f)
                {
                    break;
                }

                float pick = rng.Value() * total;
                EnemyKind chosen = null;
                float running = 0f;
                for (int i = 0; i < all.Length; i++)
                {
                    if (CanAdd(all[i], wave, budget, kinds, count))
                    {
                        chosen = all[i];
                        running += all[i].Weight;
                        if (pick < running)
                        {
                            break;
                        }
                    }
                }

                kinds[count++] = chosen;
                budget -= chosen.Cost;
            }

            // Fisher-Yates shuffle, so the order is mixed.
            for (int i = count - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                EnemyKind swap = kinds[i];
                kinds[i] = kinds[j];
                kinds[j] = swap;
            }

            return count;
        }

        private static bool CanAdd(EnemyKind kind, int wave, float budget, EnemyKind[] kinds, int count)
        {
            if (kind.MinWave > wave || kind.Cost > budget)
            {
                return false;
            }

            int already = 0;
            for (int i = 0; i < count; i++)
            {
                if (kinds[i] == kind)
                {
                    already++;
                }
            }

            return already < kind.CapAt(wave);
        }

        /// <summary>Seconds between two spawns in a wave.</summary>
        public static float SpawnInterval(int wave)
        {
            return Mathf.Max(GameTuning.SpawnIntervalMin, GameTuning.SpawnIntervalStart - GameTuning.SpawnIntervalPerWave * wave);
        }

        /// <summary>
        /// Count down to the next spawn and spawn it when it is due, if there is room. dt is game time,
        /// so it stops during hit-stop. Returns how many enemies were spawned (zero or one).
        /// </summary>
        public int Tick(float dt)
        {
            if (queueNext >= queueCount)
            {
                return 0;
            }

            spawnTimer -= dt;
            if (spawnTimer > 0f)
            {
                return 0;
            }

            if (sim.AliveCount(Team.Enemy) >= GameTuning.MaxAliveEnemies)
            {
                spawnTimer = 0.2f;
                return 0;
            }

            if (!TrySpawn(queue[queueNext]))
            {
                stuckTime += 0.15f;
                spawnTimer = 0.15f;
                return 0;
            }

            stuckTime = 0f;
            queueNext++;
            spawnTimer = SpawnInterval(Wave);
            return 1;
        }

        private bool TrySpawn(EnemyKind kind)
        {
            EggStats stats = kind.BuildStats(Wave);
            float rimDistance = sim.Config.ArenaRadius - stats.Radius - GameTuning.SpawnMargin;
            if (rimDistance <= 0f)
            {
                return false;
            }

            Egg player = sim.Player;
            bool relaxed = stuckTime >= GameTuning.SpawnRelaxAfter;
            float minDistanceSqr = GameTuning.SpawnMinPlayerDistance * GameTuning.SpawnMinPlayerDistance;

            for (int attempt = 0; attempt < GameTuning.SpawnAttempts; attempt++)
            {
                float angle = rng.Range(0f, 6.2831855f);
                Vector2 outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 position = outward * rimDistance;

                if (!relaxed && player != null && (position - player.Position).sqrMagnitude < minDistanceSqr)
                {
                    continue;
                }

                if (!sim.IsClear(position, stats.Radius))
                {
                    continue;
                }

                IEggBrain brain = kind.CreateBrain(Wave, rng.NextInt());
                ChargerBrain charger = brain as ChargerBrain;
                if (charger != null)
                {
                    charger.WindupStarted = WindupStarted;
                }

                Egg egg = sim.Spawn(kind.Kind, Team.Enemy, stats, position, -outward * GameTuning.SpawnInwardSpeed, brain, rng.Sign());
                if (egg != null)
                {
                    egg.Tint = kind.PickColor(ref rng);
                }

                SpawnedTotal++;
                return true;
            }

            return false;
        }
    }
}
