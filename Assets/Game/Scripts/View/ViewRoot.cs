using System.Collections.Generic;
using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// Everything the player sees and touches, built from code under one object: the camera, the arena,
    /// the light, one view per egg, the effects and the player's input. It listens to the simulation's
    /// events, turns them into feedback (flash, squash, sparks, shake, hit-stop), and draws the eggs in
    /// LateUpdate from the positions the sim has just produced.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ViewRoot : MonoBehaviour
    {
        private IArenaSim sim;
        private ViewAssets assets;
        private CameraRig rig;
        private ArenaView arena;
        private CrushFx fx;
        private SparkField sparks;
        private AbilityFx ability;
        private GuardFx guard;
        private EasterGame.PlayerBrain brain;
        private Transform eggParent;
        private readonly List<EggView> active = new List<EggView>(32);
        private readonly Stack<EggView> pool = new Stack<EggView>(32);
        private GameObject warmRoot;
        private int warmFrames;
        private float builtRadius;
        private int lastTick;

        /// <summary>Make the whole presentation for a simulation, as a child of parent.</summary>
        public static ViewRoot Create(IArenaSim sim, Transform parent)
        {
            GameObject go = new GameObject("View");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            ViewRoot root = go.AddComponent<ViewRoot>();
            root.Build(sim);
            return root;
        }

        /// <summary>The player's input. Hand this to the game loop as the brain of the player's egg.</summary>
        public IEggBrain PlayerBrain
        {
            get { return brain; }
        }

        public CameraRig Rig
        {
            get { return rig; }
        }

        public ArenaView Arena
        {
            get { return arena; }
        }

        private void Build(IArenaSim simulation)
        {
            sim = simulation;
            float radius = sim.Config.ArenaRadius;
            builtRadius = radius;

            assets = new ViewAssets();
            rig = new CameraRig(transform, radius);
            arena = new ArenaView(transform, assets, radius);
            fx = new CrushFx(transform, assets, arena, rig);
            sparks = new SparkField(transform, assets);
            ability = new AbilityFx(transform, assets, arena, fx, sim);
            guard = new GuardFx(transform, assets, arena, sim);
            eggParent = ViewAssets.NewChild(transform, "Eggs");

            GameObject brainObject = new GameObject("PlayerBrain");
            brainObject.transform.SetParent(transform, false);
            brain = brainObject.AddComponent<EasterGame.PlayerBrain>();
            brain.Init(rig);

            for (int i = 0; i < ViewTuning.EggPoolWarm; i++)
            {
                pool.Push(new EggView(eggParent, assets, arena, fx, sparks, sim));
            }

            BuildWarmup();

            sim.Spawned += OnSpawned;
            sim.Removed += OnRemoved;
            sim.Launched += OnLaunched;
            sim.Hit += OnHit;
            sim.WallSlam += OnWallSlam;
            sim.Crushed += OnCrushed;
            sim.Dashed += OnDashed;
            sim.Shockwave += OnShockwave;
            sim.Healed += OnHealed;
            sim.AbilityStarted += OnAbilityStarted;
            sim.AbilityEnded += OnAbilityEnded;

            for (int i = 0; i < sim.Eggs.Count; i++)
            {
                OnSpawned(sim.Eggs[i]);
            }

            lastTick = sim.Tick;
        }

        private void OnDestroy()
        {
            if (sim != null)
            {
                sim.Spawned -= OnSpawned;
                sim.Removed -= OnRemoved;
                sim.Launched -= OnLaunched;
                sim.Hit -= OnHit;
                sim.WallSlam -= OnWallSlam;
                sim.Crushed -= OnCrushed;
                sim.Dashed -= OnDashed;
                sim.Shockwave -= OnShockwave;
                sim.Healed -= OnHealed;
                sim.AbilityStarted -= OnAbilityStarted;
                sim.AbilityEnded -= OnAbilityEnded;
                sim = null;
            }

            if (arena != null)
            {
                arena.Clear();
            }

            if (assets != null)
            {
                assets.Dispose();
            }
        }

        private void LateUpdate()
        {
            if (sim == null)
            {
                return;
            }

            float dt = GameClock.Dt;
            float udt = GameClock.UnscaledDt;

            float radius = sim.Config.ArenaRadius;
            if (Mathf.Abs(radius - builtRadius) > 0.01f)
            {
                builtRadius = radius;
                arena.Build(radius);
                rig.SetArenaRadius(radius);
            }

            if (sim.Tick < lastTick)
            {
                fx.Clear();
                sparks.Clear();
                ability.Clear();
                guard.Clear();
            }

            lastTick = sim.Tick;

            Reconcile();
            rig.Tick(udt);
            float alpha = sim.Alpha;
            Quaternion cameraRotation = rig.Camera.transform.rotation;
            for (int i = 0; i < active.Count; i++)
            {
                active[i].Sync(alpha, dt, udt, cameraRotation);
            }

            fx.Tick(dt);
            sparks.Tick(dt, cameraRotation);
            ability.Tick(alpha, dt, udt);
            guard.Tick(alpha, udt);

            if (warmRoot != null)
            {
                warmFrames++;
                if (warmFrames > 3)
                {
                    Destroy(warmRoot);
                    warmRoot = null;
                    ability.EndWarm();
                }
            }
        }

        // ---- Sim events ----

        /// <summary>
        /// The sim only delivers events while it is being advanced, which it is not on the title screen or
        /// after game over. So every frame, make sure each alive egg has a view and no view outlives its egg.
        /// </summary>
        private void Reconcile()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Egg egg = active[i].Egg;
                if (egg == null || !egg.Alive)
                {
                    EggView view = active[i];
                    active.RemoveAt(i);
                    view.Release();
                    pool.Push(view);
                }
            }

            IReadOnlyList<Egg> eggs = sim.Eggs;
            for (int i = 0; i < eggs.Count; i++)
            {
                if (Find(eggs[i]) == null)
                {
                    OnSpawned(eggs[i]);
                }
            }
        }

        private void OnSpawned(Egg egg)
        {
            if (egg == null || !egg.Alive || Find(egg) != null)
            {
                return;
            }

            EggView view = pool.Count > 0 ? pool.Pop() : new EggView(eggParent, assets, arena, fx, sparks, sim);
            view.Bind(egg);
            active.Add(view);
        }

        private void OnRemoved(Egg egg)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i].Egg == egg)
                {
                    EggView view = active[i];
                    active.RemoveAt(i);
                    view.Release();
                    pool.Push(view);
                    return;
                }
            }
        }

        private void OnLaunched(Egg egg)
        {
            EggView view = Find(egg);
            if (view != null)
            {
                view.Pulse(ViewTuning.LaunchPulse);
            }
        }

        private void OnHit(HitEvent e)
        {
            float strength = Mathf.Clamp01(e.Intensity01);
            EggView a = Find(e.A);
            EggView b = Find(e.B);

            if (e.ByAbility)
            {
                // The carrot landed: the victim is flattened, a big star bursts at the point, and the whole
                // screen feels it. The swinging egg itself takes nothing, so it does not squash.
                if (b != null)
                {
                    b.OnHit(e.Normal, 1f, e.DamageToB > 0f);
                }

                fx.AbilityHit(e.Point);
                rig.Shake(ViewTuning.AbilityHitShake);
                rig.Kick(e.Normal, ViewTuning.AbilityHitKick);
                sim.FreezeFor(ViewTuning.AbilityHitStop);
                return;
            }

            if (a != null)
            {
                a.OnHit(e.Normal, strength, e.DamageToA > 0f);
            }

            if (b != null)
            {
                b.OnHit(e.Normal, strength, e.DamageToB > 0f);
            }

            if (!e.Damaging)
            {
                return;
            }

            bool playerHurt = (e.A != null && e.A.Team == Team.Player && e.DamageToA > 0f)
                || (e.B != null && e.B.Team == Team.Player && e.DamageToB > 0f);
            bool guarded = (e.GuardedA && e.A != null && e.A.Team == Team.Player)
                || (e.GuardedB && e.B != null && e.B.Team == Team.Player);
            fx.HitBurst(e.Point, strength);
            float shake = strength * ViewTuning.HitShake * (playerHurt ? ViewTuning.PlayerHurtShakeMult : 1f);
            if (guarded)
            {
                // The hit landed where the player's egg was looking: the arc lights up, a ring pops at the
                // point of contact, and the screen takes it more calmly.
                guard.Flash();
                fx.Ring(e.Point, ViewTuning.GuardPingRadius);
                shake *= ViewTuning.GuardShakeMult;
            }

            rig.Shake(shake);
            rig.Kick(e.Normal, strength * ViewTuning.HitKick);
            if (strength >= ViewTuning.MinStopIntensity)
            {
                sim.FreezeFor(Mathf.Lerp(ViewTuning.HitStopMin, ViewTuning.HitStopMax, strength));
            }
        }

        private void OnWallSlam(WallSlamEvent e)
        {
            float strength = Mathf.Clamp01(e.Intensity01);
            EggView view = Find(e.Egg);
            if (view != null)
            {
                view.OnHit(e.Normal, strength, e.Damage > 0f);
            }

            fx.WallHit(e.Point, e.Normal, strength);
            rig.Shake(strength * ViewTuning.WallShake);
            if (e.Damage > 0f && strength >= ViewTuning.MinStopIntensity)
            {
                sim.FreezeFor(ViewTuning.WallStop);
            }
        }

        private void OnCrushed(CrushEvent e)
        {
            Egg victim = e.Victim;
            if (victim == null)
            {
                return;
            }

            fx.Crush(e.Position, e.Velocity, victim.Stats.Radius, victim.Tint, e.ChainDepth);
            rig.Shake(victim.Team == Team.Player ? ViewTuning.PlayerCrushShake : ViewTuning.CrushShake);
            if (e.Velocity.sqrMagnitude > 0.01f)
            {
                rig.Kick(e.Velocity.normalized, ViewTuning.HitKick * ViewTuning.CrushKickMult);
            }

            sim.FreezeFor(e.ChainDepth > 0 ? ViewTuning.ChainStop : ViewTuning.CrushStop);
        }

        private void OnDashed(DashEvent e)
        {
            Egg egg = e.Egg;
            if (egg == null)
            {
                return;
            }

            EggView view = Find(egg);
            if (view != null)
            {
                view.OnDash(e.Direction);
            }

            float radius = egg.Stats.Radius;
            for (int i = 0; i < ViewTuning.DashDustPuffs; i++)
            {
                fx.Dust(e.Position, e.Direction, radius);
            }

            if (egg.Team == Team.Player)
            {
                rig.Shake(ViewTuning.DashShake);
                rig.Kick(e.Direction, ViewTuning.DashKick);
            }
        }

        private void OnShockwave(ShockwaveEvent e)
        {
            fx.Ring(e.Center, e.Radius);
            rig.Shake(ViewTuning.ShockwaveShake);
        }

        private void OnHealed(HealEvent e)
        {
            Egg egg = e.Egg;
            if (egg == null)
            {
                return;
            }

            EggView view = Find(egg);
            if (view != null)
            {
                view.Pulse(ViewTuning.HealPulse);
            }

            fx.Sparkle(egg.Position, egg.Stats.Radius);
        }

        private void OnAbilityStarted(AbilityEvent e)
        {
            Egg egg = e.Egg;
            if (egg == null)
            {
                return;
            }

            // The hammer pops out, the egg pops with it, and a ring races out over the floor.
            ability.Begin(e);
            EggView view = Find(egg);
            if (view != null)
            {
                view.Pulse(ViewTuning.AbilityPulse);
            }

            fx.Ring(e.Position, e.Radius * ViewTuning.AbilityStartRing);
            if (egg.Team == Team.Player)
            {
                rig.Shake(ViewTuning.AbilityStartShake);
            }
        }

        private void OnAbilityEnded(Egg egg)
        {
            ability.End(egg);
        }

        private EggView Find(Egg egg)
        {
            if (egg == null)
            {
                return null;
            }

            for (int i = 0; i < active.Count; i++)
            {
                if (active[i].Egg == egg)
                {
                    return active[i];
                }
            }

            return null;
        }

        // ---- Warmup ----

        /// <summary>
        /// Draw one of every material for a few frames, hidden under the meadow, so shaders and meshes are
        /// ready before the first wave. Also builds the shell materials for the standard egg kinds.
        /// </summary>
        private void BuildWarmup()
        {
            warmRoot = new GameObject("Warmup");
            warmRoot.transform.SetParent(transform, false);
            warmRoot.transform.localPosition = new Vector3(0f, -6f, 0f);

            AddWarm(assets.EggMesh, assets.FlashWhite);
            AddWarm(assets.EggMesh, assets.FlashRed);
            AddWarm(assets.BlobMesh, assets.Shadow);
            AddWarm(assets.LaneMesh, assets.Albumen);
            AddWarm(assets.BlobMesh, assets.Yolk);
            AddWarm(assets.SphereMesh, assets.YolkLight);
            AddWarm(assets.SphereMesh, assets.Puff);
            AddWarm(assets.SphereMesh, assets.Spark);
            AddWarm(assets.SphereMesh, assets.Sparkle);
            AddWarm(assets.StarMesh, assets.StarYellow);
            AddWarm(assets.StarMesh, assets.StarWhite);
            for (int i = 0; i < assets.Cracks.Length; i++)
            {
                AddWarm(assets.EggMesh, assets.Cracks[i]);
            }

            for (int i = 0; i < assets.Faces.Length; i++)
            {
                AddWarm(assets.FaceMesh, assets.Faces[i]);
            }

            for (int i = 0; i < assets.RingFade.Length; i++)
            {
                AddWarm(assets.RingMesh, assets.RingFade[i]);
            }

            // The spin effect and the hammer's trail: every mesh with its texture and see-through material.
            AddWarm(assets.SlowRibbonMesh, assets.WarmRibbonWhite);
            AddWarm(assets.FastRibbonMesh, assets.WarmRibbonRainbow);
            AddWarm(assets.TrailMesh, assets.WarmRibbonRainbow);
            AddWarm(assets.SpinRingMesh, assets.WarmRingGlow);
            AddWarm(assets.SpinRingMesh, assets.WarmRingRainbow);
            for (int i = 0; i < assets.TwinkleMats.Length; i++)
            {
                AddWarm(assets.TwinkleMesh, assets.TwinkleMats[i]);
            }

            ability.Warm();
            AddWarm(guard.Mesh, guard.Material);

            EggKind[] kinds = { EggKind.Player, EggKind.Chaser, EggKind.Charger, EggKind.Tank };
            for (int i = 0; i < kinds.Length; i++)
            {
                PatternKind pattern;
                Color accent;
                EggView.StyleFor(kinds[i], out pattern, out accent);
                Color tint = Palette.ForKind(kinds[i]);
                AddWarmBody(assets.Body(tint, pattern, accent));
                AddWarm(assets.ShardMeshes[i % assets.ShardMeshes.Length], assets.ShardMaterial(tint));
            }

            // The game spawns each enemy kind in two colors (ColorA and ColorB), not only the default one.
            EnemyKind[] enemies = EnemyKinds.All;
            for (int i = 0; i < enemies.Length; i++)
            {
                PatternKind pattern;
                Color accent;
                EggView.StyleFor(enemies[i].Kind, out pattern, out accent);
                Mesh shardMesh = assets.ShardMeshes[i % assets.ShardMeshes.Length];
                AddWarmBody(assets.Body(enemies[i].ColorA, pattern, accent));
                AddWarmBody(assets.Body(enemies[i].ColorB, pattern, accent));
                AddWarm(shardMesh, assets.ShardMaterial(enemies[i].ColorA));
                AddWarm(shardMesh, assets.ShardMaterial(enemies[i].ColorB));
            }
        }

        private void AddWarmBody(BodyLook look)
        {
            AddWarm(assets.EggMesh, look.Sharp);
            if (look.Blur != look.Sharp)
            {
                AddWarm(assets.EggMesh, look.Blur);
            }
        }

        private void AddWarm(Mesh mesh, Material material)
        {
            Transform t = ViewAssets.NewChild(warmRoot.transform, "Warm");
            t.localScale = new Vector3(0.02f, 0.02f, 0.02f);
            ViewAssets.AddMesh(t, mesh, material);
        }
    }
}
