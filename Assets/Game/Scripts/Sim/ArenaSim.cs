using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

// The arena simulation behind IArenaSim (see Core/Contract.cs).
//
// Pure C#: no MonoBehaviour, no UnityEngine.Physics, no UnityEngine.Random, no Time. It only uses Vector2
// and Mathf from UnityEngine. Deterministic: the same spawns and the same brain outputs give the same
// state, step after step, on the same runtime.
//
// The class is split over four files:
//   ArenaSim.cs          state, the public API, Advance and Step, the event queue
//   ArenaSim.Physics.cs  timers, brains, dash, steering, look, egg contacts, the rim, the safety net
//   ArenaSim.Combat.cs   impact damage, the player's front guard, launch, wall slam, crush, shockwave, heal, armor
//   ArenaSim.Ability.cs  the Carrot Smash: swing, sweep, hammer hits
//
// One fixed step runs, in order: timers (a swing whose time ran out ends here), brains (Think), look, dash,
// swing start and movement, egg contacts (impulse, spin kick, damage cut by the front guard), the rim (bounce,
// wall slam), a second separation pass and rim clamp, the hammer sweep, the safety net, crushes (heal, shockwave
// chains), and finally dead eggs leave the list (a swing they were in the middle of ends first).
//
// Event delivery. Every event goes through one queue, so the order is always the order things happened.
//   Inside a step (contacts, crushes, or a brain calling Spawn, Heal, Damage, Despawn or Clear): raised
//   right after that step.
//   Inside an event handler: raised in the same pass, after that handler returns, so handlers may call
//   Spawn, Heal, Damage, Despawn, Clear and FreezeFor safely.
//   From outside both (the game loop calling Spawn or Heal between frames): raised before the call returns.
// A Spawned handler can therefore run before the spawner sets Egg.Tint, so views read Tint when they draw.

namespace EasterGame
{
    /// <summary>
    /// The arena simulation: eggs are circles sliding on the arena plane, advanced in fixed steps of
    /// ArenaConfig.FixedDt. Create it with new ArenaSim(config) and drive it with Advance (or Step in tests).
    /// </summary>
    public sealed partial class ArenaSim : IArenaSim
    {
        private readonly ArenaConfig config;
        private readonly List<Egg> eggs = new List<Egg>(32);
        private readonly ReadOnlyCollection<Egg> eggsReadOnly;
        private readonly List<QueuedEvent> queue = new List<QueuedEvent>(128);
        private readonly List<PendingCrush> pendingCrushes = new List<PendingCrush>(16);

        private int tick;
        private int nextId = 1;
        private float accumulator;
        private float alpha;
        private float freezeLeft;
        private bool inStep;
        private bool dispatching;
        private bool clearRequested;

        // The integrity seal (client side anti-cheat, see StateIntact): a keyed hash of the state the sim owns,
        // taken whenever the sim has finished changing it and compared the next time it starts. It only reads the
        // eggs, so it never changes a result. The key comes from a clock once, outside the simulation itself.
        private readonly ulong sealKey;
        private ulong seal;
        private bool stateIntact = true;

        /// <summary>Create an empty arena. A null config falls back to the default tuning.</summary>
        public ArenaSim(ArenaConfig config)
        {
            this.config = config != null ? config : new ArenaConfig();
            eggsReadOnly = eggs.AsReadOnly();
            sealKey = NewSealKey();
            seal = ComputeSeal();
        }

        // ---- Events (see IArenaSim) ----

        public event Action<Egg> Spawned;
        public event Action<Egg> Removed;
        public event Action<Egg> Launched;
        public event Action<HitEvent> Hit;
        public event Action<WallSlamEvent> WallSlam;
        public event Action<CrushEvent> Crushed;
        public event Action<DashEvent> Dashed;
        public event Action<ShockwaveEvent> Shockwave;
        public event Action<HealEvent> Healed;
        public event Action<AbilityEvent> AbilityStarted;
        public event Action<Egg> AbilityEnded;

        // ---- State ----

        public ArenaConfig Config
        {
            get { return config; }
        }

        public int Tick
        {
            get { return tick; }
        }

        public float Alpha
        {
            get { return alpha; }
        }

        public IReadOnlyList<Egg> Eggs
        {
            get { return eggsReadOnly; }
        }

        public bool IsFrozen
        {
            get { return freezeLeft > 0f; }
        }

        /// <summary>
        /// False once a step or an IArenaSim call found that state the sim owns (an egg's shell, its timers, its
        /// position and the rest of its sim bookkeeping) had changed since the sim last left it, for example by a
        /// memory editor. It stays false until Clear. Stats, Brain, Control and Tint are not part of it.
        /// </summary>
        public bool StateIntact
        {
            get { return stateIntact; }
        }

        public Egg Player
        {
            get
            {
                for (int i = 0; i < eggs.Count; i++)
                {
                    Egg egg = eggs[i];
                    if (egg.Alive && egg.Team == Team.Player)
                    {
                        return egg;
                    }
                }

                return null;
            }
        }

        public int AliveCount(Team team)
        {
            int count = 0;
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (egg.Alive && egg.Team == team)
                {
                    count++;
                }
            }

            return count;
        }

        // ---- Time ----

        public int Advance(float deltaTime)
        {
            // Safety net: nothing should be waiting here, but anything that is goes out before new steps run.
            FlushEvents();

            if (!(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return 0;
            }

            if (freezeLeft > 0f)
            {
                freezeLeft -= deltaTime;
                if (freezeLeft > 0f)
                {
                    return 0;
                }

                // The freeze ended inside this frame: only the time after it counts.
                deltaTime = -freezeLeft;
                freezeLeft = 0f;
            }

            accumulator += deltaTime;
            int maxSteps = config.MaxStepsPerAdvance > 1 ? config.MaxStepsPerAdvance : 1;
            int steps = 0;
            while (accumulator >= ArenaConfig.FixedDt && steps < maxSteps)
            {
                accumulator -= ArenaConfig.FixedDt;
                Step();
                steps++;

                if (freezeLeft > 0f)
                {
                    // A handler asked for hit-stop: the rest of this frame stays frozen.
                    break;
                }
            }

            if (accumulator >= ArenaConfig.FixedDt)
            {
                // Over the step cap (or frozen mid-frame): drop the whole steps, keep the fraction for Alpha.
                accumulator %= ArenaConfig.FixedDt;
            }

            alpha = Mathf.Clamp01(accumulator / ArenaConfig.FixedDt);
            return steps;
        }

        public void Step()
        {
            if (inStep)
            {
                return;
            }

            CheckSeal();
            inStep = true;
            try
            {
                tick++;
                const float dt = ArenaConfig.FixedDt;
                CountDownTimers(dt);
                RunBrains(dt);
                MoveEggs(dt);
                CollideEggs();
                ContainInRim(true);
                SeparateEggs();
                ContainInRim(false);
                SweepHammers(dt);
                EnforceFiniteState();
                ResolveCrushes();
                RemoveDeadEggs();
            }
            finally
            {
                inStep = false;

                // The step ends the same way even when an exception leaves it (a brain that throws, say): its events
                // go out and the seal follows what it changed, so the next step cannot mistake that for an outside
                // edit. The exception itself carries on.
                if (clearRequested)
                {
                    clearRequested = false;
                    ClearNow();
                }

                FlushEvents();
                Reseal();
            }
        }

        public void FreezeFor(float seconds)
        {
            // Longer requests win, they do not add up. NaN fails the comparison and is ignored.
            if (seconds > freezeLeft)
            {
                freezeLeft = seconds;
            }
        }

        // ---- Eggs ----

        /// <summary>
        /// Add an egg (see IArenaSim.Spawn). A position outside the rim is moved just inside it, and the
        /// egg starts with ArenaConfig.SpawnGrace.
        /// </summary>
        public Egg Spawn(EggKind kind, Team team, EggStats stats, Vector2 position, Vector2 velocity, IEggBrain brain, int spinDir = 1)
        {
            CheckSeal();
            Egg egg = new Egg();
            egg.Id = nextId++;
            egg.Kind = kind;
            egg.Team = team;
            egg.SpinDir = spinDir < 0 ? -1 : 1;
            egg.Stats = stats;
            egg.Brain = brain;
            egg.Shell = SafeClamp(stats.MaxShell, 0f, MaxAmount);
            egg.Alive = true;
            egg.Position = Sanitize(ClampInsideRim(Sanitize(position), RadiusOf(egg)));
            egg.PrevPosition = egg.Position;
            egg.Velocity = LimitSpeed(velocity);
            egg.Facing = InitialFacing(egg.Position, egg.Velocity);
            egg.Look = egg.Facing;
            egg.SpawnGraceLeft = Mathf.Max(0f, config.SpawnGrace);

            eggs.Add(egg);
            Enqueue(EventKind.Spawned, egg);
            FlushEvents();
            Reseal();
            return egg;
        }

        public bool IsClear(Vector2 position, float radius)
        {
            if (radius < 0f)
            {
                radius = 0f;
            }

            if (position.magnitude + radius > config.ArenaRadius)
            {
                return false;
            }

            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (!egg.Alive)
                {
                    continue;
                }

                float reach = radius + RadiusOf(egg);
                if ((egg.Position - position).sqrMagnitude < reach * reach)
                {
                    return false;
                }
            }

            return true;
        }

        public Egg Nearest(Vector2 position, Team team, Egg exclude = null)
        {
            Egg best = null;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (!egg.Alive || egg.Team != team || egg == exclude)
                {
                    continue;
                }

                float sqr = (egg.Position - position).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = egg;
                }
            }

            return best;
        }

        /// <summary>
        /// Restore shell, capped at MaxShell. Healed reports the shell actually gained, and is not raised
        /// when the egg was already full.
        /// </summary>
        public void Heal(Egg egg, float amount)
        {
            if (egg == null || !egg.Alive || !(amount > 0f))
            {
                return;
            }

            CheckSeal();
            HealInternal(egg, amount);
            FlushEvents();
            Reseal();
        }

        /// <summary>
        /// Remove shell from outside a collision. This is an explicit request, so SpawnGrace, PlayerHurtGrace
        /// and the swing armor do not block it (the armor still blocks the stun). A null source leaves the kill
        /// to the victim's last attacker.
        /// </summary>
        public void Damage(Egg egg, float amount, Egg source, CrushCause cause)
        {
            if (egg == null || !egg.Alive || !(amount > 0f))
            {
                return;
            }

            CheckSeal();
            Egg credit = source != null ? CreditOwner(source) : null;
            float dealt = ApplyDamage(egg, amount, source, credit, cause, 0, false);
            StunFromDamage(egg, dealt);

            if (!inStep)
            {
                ResolveCrushes();
                RemoveDeadEggs();
                FlushEvents();
            }

            Reseal();
        }

        public void Despawn(Egg egg)
        {
            if (egg == null || !egg.Alive)
            {
                return;
            }

            CheckSeal();
            egg.Alive = false;
            if (!inStep)
            {
                RemoveDeadEggs();
                FlushEvents();
            }

            Reseal();
        }

        public void Clear()
        {
            if (inStep)
            {
                // Called by a brain: finish the step first.
                clearRequested = true;
                return;
            }

            ClearNow();
            FlushEvents();
            Reseal();
        }

        private void ClearNow()
        {
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                egg.Alive = false;
                if (egg.AbilityTimeLeft > 0f)
                {
                    EndSwing(egg);
                }

                egg.AbilityBufferLeft = 0f;
                Enqueue(EventKind.Removed, egg);
            }

            eggs.Clear();
            pendingCrushes.Clear();
            tick = 0;
            accumulator = 0f;
            alpha = 0f;
            freezeLeft = 0f;

            // A new arena starts trusted again (IArenaSim.StateIntact).
            stateIntact = true;
        }

        /// <summary>
        /// Take crushed and despawned eggs out of the list, keeping spawn order. For each one, end a swing it
        /// was in the middle of (AbilityEnded), then raise Removed.
        /// </summary>
        private void RemoveDeadEggs()
        {
            int write = 0;
            int count = eggs.Count;
            for (int read = 0; read < count; read++)
            {
                Egg egg = eggs[read];
                if (egg.Alive)
                {
                    if (write != read)
                    {
                        eggs[write] = egg;
                    }

                    write++;
                }
                else
                {
                    if (egg.AbilityTimeLeft > 0f)
                    {
                        EndSwing(egg);
                    }

                    egg.AbilityBufferLeft = 0f;
                    Enqueue(EventKind.Removed, egg);
                }
            }

            if (write < count)
            {
                eggs.RemoveRange(write, count - write);
            }
        }

        // ---- Integrity seal ----

        /// <summary>
        /// At the start of a step or of an IArenaSim call made from outside the sim: if the eggs differ from what
        /// the sim left behind, something outside changed them. Nested calls (a brain inside a step, an event
        /// handler) skip the check, because the sim is still in the middle of its own change then.
        /// </summary>
        private void CheckSeal()
        {
            if (stateIntact && !inStep && !dispatching && ComputeSeal() != seal)
            {
                stateIntact = false;
            }
        }

        /// <summary>At the end of a step or of an outside IArenaSim call: remember the state the sim leaves behind.</summary>
        private void Reseal()
        {
            if (!inStep && !dispatching)
            {
                seal = ComputeSeal();
            }
        }

        /// <summary>
        /// A keyed hash of every egg's sim state: identity, position, velocity, facing, look, shell, every timer and
        /// buffer, the attacker bookkeeping and the hammer swing. Not Stats, Brain, Control or Tint, which others may change.
        /// It only reads, and it allocates nothing.
        /// </summary>
        private ulong ComputeSeal()
        {
            unchecked
            {
                ulong h = MixBits(sealKey, (uint)eggs.Count);
                for (int i = 0; i < eggs.Count; i++)
                {
                    Egg egg = eggs[i];
                    h = MixBits(h, (uint)egg.Id);
                    h = MixBits(h, (uint)egg.Team);
                    h = MixBits(h, (uint)egg.Kind);
                    h = MixBits(h, (uint)egg.SpinDir);
                    h = MixBits(h, egg.Alive ? 1u : 0u);
                    h = MixVector(h, egg.Position);
                    h = MixVector(h, egg.PrevPosition);
                    h = MixVector(h, egg.Velocity);
                    h = MixVector(h, egg.Facing);
                    h = MixVector(h, egg.Look);
                    h = MixFloat(h, egg.Shell);
                    h = MixFloat(h, egg.DashCooldownLeft);
                    h = MixFloat(h, egg.DashTimeLeft);
                    h = MixFloat(h, egg.StunLeft);
                    h = MixFloat(h, egg.LaunchedTimeLeft);
                    h = MixFloat(h, egg.AbilityCooldownLeft);
                    h = MixFloat(h, egg.AbilityTimeLeft);
                    h = MixFloat(h, egg.AbilityAngle);
                    h = MixBits(h, IdOf(egg.LastAttacker));
                    h = MixFloat(h, egg.DashBufferLeft);
                    h = MixVector(h, egg.BufferedDashDir);
                    h = MixFloat(h, egg.HurtGraceLeft);
                    h = MixFloat(h, egg.SpawnGraceLeft);
                    h = MixFloat(h, egg.WallSlamCooldownLeft);
                    h = MixFloat(h, egg.WallEventCooldownLeft);
                    h = MixFloat(h, egg.AttackerTimeLeft);
                    h = MixBits(h, IdOf(egg.AttackerCredit));
                    h = MixBits(h, IdOf(egg.Launcher));
                    for (int k = 0; k < Egg.PairSlots; k++)
                    {
                        h = MixBits(h, (uint)egg.PairIds[k]);
                        h = MixBits(h, (uint)egg.PairUntilTick[k]);
                    }

                    h = MixFloat(h, egg.AbilityBufferLeft);
                    h = MixFloat(h, egg.SwingStartAngle);
                    h = MixBits(h, (uint)egg.SwingDirection);
                    h = MixFloat(h, egg.SwingDuration);
                    h = MixFloat(h, egg.SwingSweep);
                    h = MixFloat(h, egg.SwingReach);
                    h = MixFloat(h, egg.SwingProgress);
                    h = MixBits(h, (uint)egg.SwingStep);
                    int[] hitIds = egg.SwingHitIds;
                    int hits = egg.SwingHitCount;
                    h = MixBits(h, (uint)hits);
                    for (int k = 0; hitIds != null && k < hits && k < hitIds.Length; k++)
                    {
                        h = MixBits(h, (uint)hitIds[k]);
                    }
                }

                return h;
            }
        }

        private static uint IdOf(Egg egg)
        {
            return egg != null ? unchecked((uint)egg.Id) : 0u;
        }

        /// <summary>One step of the hash. For a fixed value it is a bijection of h, so changing any one word always changes the result.</summary>
        private static ulong MixBits(ulong h, uint value)
        {
            unchecked
            {
                h ^= value;
                h *= 0x9E3779B97F4A7C15UL;
                return h ^ (h >> 29);
            }
        }

        private static ulong MixFloat(ulong h, float value)
        {
            FloatBits bits = default(FloatBits);
            bits.Value = value;
            return MixBits(h, bits.Bits);
        }

        private static ulong MixVector(ulong h, Vector2 value)
        {
            return MixFloat(MixFloat(h, value.x), value.y);
        }

        private static ulong NewSealKey()
        {
            unchecked
            {
                ulong k = (ulong)System.Diagnostics.Stopwatch.GetTimestamp() ^ ((ulong)(uint)System.Environment.TickCount << 32) ^ 0xD6E8FEB86659FD93UL;
                k ^= k >> 30;
                k *= 0xBF58476D1CE4E5B9UL;
                k ^= k >> 27;
                k *= 0x94D049BB133111EBUL;
                return k ^ (k >> 31);
            }
        }

        /// <summary>The bits of a float, read without allocating (no unsafe code, no BitConverter array).</summary>
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct FloatBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)]
            public float Value;

            [System.Runtime.InteropServices.FieldOffset(0)]
            public uint Bits;
        }

        // ---- Event queue ----

        private enum EventKind : byte
        {
            Spawned,
            Removed,
            Launched,
            Hit,
            WallSlam,
            Crushed,
            Dashed,
            Shockwave,
            Healed,
            AbilityStarted,
            AbilityEnded
        }

        /// <summary>One queued event. Only the payload that matches Kind is used.</summary>
        private struct QueuedEvent
        {
            public EventKind Kind;
            public Egg Egg;
            public HitEvent HitData;
            public WallSlamEvent WallSlamData;
            public CrushEvent CrushData;
            public DashEvent DashData;
            public ShockwaveEvent ShockwaveData;
            public HealEvent HealData;
            public AbilityEvent AbilityData;
        }

        private void Enqueue(EventKind kind, Egg egg)
        {
            QueuedEvent queued = default(QueuedEvent);
            queued.Kind = kind;
            queued.Egg = egg;
            queue.Add(queued);
        }

        private void EnqueueHit(HitEvent data)
        {
            QueuedEvent queued = default(QueuedEvent);
            queued.Kind = EventKind.Hit;
            queued.HitData = data;
            queue.Add(queued);
        }

        private void EnqueueWallSlam(WallSlamEvent data)
        {
            QueuedEvent queued = default(QueuedEvent);
            queued.Kind = EventKind.WallSlam;
            queued.WallSlamData = data;
            queue.Add(queued);
        }

        private void EnqueueCrush(CrushEvent data)
        {
            QueuedEvent queued = default(QueuedEvent);
            queued.Kind = EventKind.Crushed;
            queued.CrushData = data;
            queue.Add(queued);
        }

        private void EnqueueDash(DashEvent data)
        {
            QueuedEvent queued = default(QueuedEvent);
            queued.Kind = EventKind.Dashed;
            queued.DashData = data;
            queue.Add(queued);
        }

        private void EnqueueShockwave(ShockwaveEvent data)
        {
            QueuedEvent queued = default(QueuedEvent);
            queued.Kind = EventKind.Shockwave;
            queued.ShockwaveData = data;
            queue.Add(queued);
        }

        private void EnqueueHeal(HealEvent data)
        {
            QueuedEvent queued = default(QueuedEvent);
            queued.Kind = EventKind.Healed;
            queued.HealData = data;
            queue.Add(queued);
        }

        private void EnqueueAbilityStarted(AbilityEvent data)
        {
            QueuedEvent queued = default(QueuedEvent);
            queued.Kind = EventKind.AbilityStarted;
            queued.AbilityData = data;
            queue.Add(queued);
        }

        /// <summary>
        /// Deliver every queued event in order. Handlers may call back into the sim: anything they queue is
        /// delivered in this same pass. A handler that throws is logged and the rest are still delivered.
        /// </summary>
        private void FlushEvents()
        {
            if (dispatching || inStep || queue.Count == 0)
            {
                return;
            }

            dispatching = true;
            try
            {
                for (int i = 0; i < queue.Count; i++)
                {
                    QueuedEvent queued = queue[i];
                    try
                    {
                        Raise(ref queued);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                    }
                }
            }
            finally
            {
                queue.Clear();
                dispatching = false;
            }
        }

        private void Raise(ref QueuedEvent queued)
        {
            switch (queued.Kind)
            {
                case EventKind.Spawned:
                {
                    Action<Egg> handler = Spawned;
                    if (handler != null)
                    {
                        handler(queued.Egg);
                    }

                    break;
                }

                case EventKind.Removed:
                {
                    Action<Egg> handler = Removed;
                    if (handler != null)
                    {
                        handler(queued.Egg);
                    }

                    break;
                }

                case EventKind.Launched:
                {
                    Action<Egg> handler = Launched;
                    if (handler != null)
                    {
                        handler(queued.Egg);
                    }

                    break;
                }

                case EventKind.Hit:
                {
                    Action<HitEvent> handler = Hit;
                    if (handler != null)
                    {
                        handler(queued.HitData);
                    }

                    break;
                }

                case EventKind.WallSlam:
                {
                    Action<WallSlamEvent> handler = WallSlam;
                    if (handler != null)
                    {
                        handler(queued.WallSlamData);
                    }

                    break;
                }

                case EventKind.Crushed:
                {
                    Action<CrushEvent> handler = Crushed;
                    if (handler != null)
                    {
                        handler(queued.CrushData);
                    }

                    break;
                }

                case EventKind.Dashed:
                {
                    Action<DashEvent> handler = Dashed;
                    if (handler != null)
                    {
                        handler(queued.DashData);
                    }

                    break;
                }

                case EventKind.Shockwave:
                {
                    Action<ShockwaveEvent> handler = Shockwave;
                    if (handler != null)
                    {
                        handler(queued.ShockwaveData);
                    }

                    break;
                }

                case EventKind.Healed:
                {
                    Action<HealEvent> handler = Healed;
                    if (handler != null)
                    {
                        handler(queued.HealData);
                    }

                    break;
                }

                case EventKind.AbilityStarted:
                {
                    Action<AbilityEvent> handler = AbilityStarted;
                    if (handler != null)
                    {
                        handler(queued.AbilityData);
                    }

                    break;
                }

                case EventKind.AbilityEnded:
                {
                    Action<Egg> handler = AbilityEnded;
                    if (handler != null)
                    {
                        handler(queued.Egg);
                    }

                    break;
                }
            }
        }
    }
}
