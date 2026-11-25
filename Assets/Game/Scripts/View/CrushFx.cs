using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// Every effect that is not an egg: shell shards, yolk puddles, drops, puffs, sparks, comic stars and
    /// shockwave rings. One pool of simple objects, moved by script (no physics components and no
    /// particle system). The pool is a ring buffer, so a busy moment recycles the oldest pieces.
    /// Pieces move with game time, so they freeze together with the game during hit-stop.
    /// </summary>
    public sealed class CrushFx
    {
        private enum Kind
        {
            None,
            Shard,
            Drop,
            Splat,
            Puff,
            Spark,
            Star,
            Ring,
            Puddle,
            Dome,
            Albumen,
            Sparkle
        }

        private sealed class Item
        {
            public Transform T;
            public MeshFilter F;
            public MeshRenderer R;
            public Kind K;
            public bool Active;
            public bool Resting;
            public Vector3 Pos;
            public Vector3 Vel;
            public Vector3 Spin;
            public Vector3 Scale = Vector3.one;
            public Quaternion Rot = Quaternion.identity;
            public Quaternion RestRot = Quaternion.identity;
            public float Age;
            public float Life = 1f;
            public float Size = 1f;
            public float Aux;
            public float Delay;
            public int Slot;
        }

        private readonly ViewAssets assets;
        private readonly ArenaView arena;
        private readonly CameraRig rig;
        private readonly Item[] items;
        private int next;
        private ViewRng rng = new ViewRng(9001u);

        public CrushFx(Transform parent, ViewAssets assets, ArenaView arena, CameraRig rig)
        {
            this.assets = assets;
            this.arena = arena;
            this.rig = rig;

            Transform holder = ViewAssets.NewChild(parent, "Effects");
            items = new Item[ViewTuning.FxPoolSize];
            for (int i = 0; i < items.Length; i++)
            {
                Item it = new Item();
                it.T = ViewAssets.NewChild(holder, "Fx");
                it.R = ViewAssets.AddMesh(it.T, assets.SphereMesh, assets.Puff);
                it.F = it.T.GetComponent<MeshFilter>();
                it.R.enabled = false;
                items[i] = it;
            }
        }

        // ---- Things that happen ----

        /// <summary>An egg was crushed: shards in its color, a yolk puddle, drops, puffs and a big star.</summary>
        public void Crush(Vector2 pos, Vector2 vel, float eggRadius, Color tint, int chainDepth)
        {
            bool chained = chainDepth > 0;
            float floor = arena.HeightAt(pos);
            Vector3 center = new Vector3(pos.x, floor + eggRadius * ViewTuning.CrushCenterHeight, pos.y);
            Vector3 inherit = new Vector3(vel.x, 0f, vel.y) * ViewTuning.ShardInherit;
            Material shardMat = assets.ShardMaterial(tint);

            int big = chained ? (ViewTuning.ShardsBig + 1) / 2 : ViewTuning.ShardsBig;
            int chips = chained ? ViewTuning.ChainChips : ViewTuning.ShardsChips;
            for (int i = 0; i < big + chips; i++)
            {
                bool chip = i >= big;
                Item it = Take(Kind.Shard, assets.ShardMeshes[i % assets.ShardMeshes.Length], shardMat);
                float ang = rng.Range(0f, Mathf.PI * 2f);
                float speed = rng.Range(ViewTuning.ShardSpeedMin, ViewTuning.ShardSpeedMax);
                Vector3 outward = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                it.Pos = center + outward * (eggRadius * ViewTuning.ShardSpawnRadius) + Vector3.up * rng.Range(-0.2f, 0.5f);
                it.Vel = outward * speed + Vector3.up * rng.Range(ViewTuning.ShardLiftMin, ViewTuning.ShardLiftMax) + inherit;
                it.Rot = Quaternion.Euler(rng.Range(0f, 360f), rng.Range(0f, 360f), rng.Range(0f, 360f));
                float spinMax = ViewTuning.ShardSpinMax;
                it.Spin = new Vector3(rng.Range(-spinMax, spinMax), rng.Range(-spinMax, spinMax), rng.Range(-spinMax, spinMax));
                float size = chip ? rng.Range(ViewTuning.ShardChipMin, ViewTuning.ShardChipMax) : rng.Range(ViewTuning.ShardBigMin, ViewTuning.ShardBigMax);
                it.Size = eggRadius * size;
                it.Life = ViewTuning.ShardLife + rng.Range(0f, ViewTuning.ShardLifeJitter);
                Vector3 lying = rng.Next() < ViewTuning.ShardOutsideUp ? Vector3.up : Vector3.down;
                it.RestRot = Quaternion.FromToRotation(Vector3.forward, lying) * Quaternion.AngleAxis(rng.Range(0f, 360f), Vector3.forward);
            }

            Vector3 ground = new Vector3(pos.x, floor, pos.y);
            AddPuddle(ground, Quaternion.FromToRotation(Vector3.up, arena.NormalAt(pos)), eggRadius * rng.Range(ViewTuning.PuddleSizeMin, ViewTuning.PuddleSizeMax));

            int drops = chained ? ViewTuning.ChainDrops : ViewTuning.DropCount;
            for (int i = 0; i < drops; i++)
            {
                Item it = Take(Kind.Drop, assets.SphereMesh, assets.Yolk);
                float ang = rng.Range(0f, Mathf.PI * 2f);
                float speed = rng.Range(ViewTuning.DropSpeedMin, ViewTuning.DropSpeedMax);
                it.Pos = center;
                it.Vel = new Vector3(Mathf.Cos(ang) * speed, rng.Range(ViewTuning.DropLiftMin, ViewTuning.DropLiftMax), Mathf.Sin(ang) * speed);
                it.Size = eggRadius * rng.Range(ViewTuning.DropSizeMin, ViewTuning.DropSizeMax);
                it.Life = ViewTuning.DropLife;
            }

            for (int i = 0; i < ViewTuning.PuffCount; i++)
            {
                float ang = rng.Range(0f, Mathf.PI * 2f);
                Vector3 outward = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Item it = Take(Kind.Puff, assets.SphereMesh, assets.Puff);
                it.Pos = center + outward * (eggRadius * ViewTuning.ShardSpawnRadius);
                it.Vel = outward * ViewTuning.PuffPush + Vector3.up * ViewTuning.PuffRise;
                it.Size = eggRadius * rng.Range(ViewTuning.PuffSizeMin, ViewTuning.PuffSizeMax);
                it.Life = ViewTuning.PuffLife;
            }

            Star(center + Vector3.up * (eggRadius * ViewTuning.CrushStarLift), eggRadius * ViewTuning.CrushStarScale, true);
            Sparks(center, ViewTuning.CrushSparks, 1f);
        }

        /// <summary>Two eggs hit: a comic star and sparks, bigger for harder hits.</summary>
        public void HitBurst(Vector2 point, float intensity)
        {
            float it = Mathf.Clamp01(intensity);
            Vector3 at = new Vector3(point.x, arena.HeightAt(point) + ViewTuning.HitStarHeight, point.y);
            Star(at, Mathf.Lerp(ViewTuning.HitStarMin, ViewTuning.HitStarMax, it), it > ViewTuning.HitStarCoreAbove);
            Sparks(at, ViewTuning.HitSparksBase + (int)(it * ViewTuning.HitSparksPerIntensity), 1f);
        }

        /// <summary>The carrot hammer landed on an egg: a huge comic star with a white core, a burst of sparks and a few puffs.</summary>
        public void AbilityHit(Vector2 point)
        {
            Vector3 at = new Vector3(point.x, arena.HeightAt(point) + ViewTuning.AbilityStarHeight, point.y);
            Star(at, ViewTuning.AbilityStarSize, true);
            Sparks(at, ViewTuning.AbilityHitSparks, ViewTuning.AbilitySparkSpeed);
            Poof(at, ViewTuning.PuffSizeMax, ViewTuning.AbilityHitPuffs);
        }

        /// <summary>A ring of puffs round a point (the hammer popping away) with a few sparks in the middle.</summary>
        public void Poof(Vector3 at, float size, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float ang = rng.Range(0f, Mathf.PI * 2f);
                Vector3 outward = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Item it = Take(Kind.Puff, assets.SphereMesh, assets.Puff);
                it.Pos = at + outward * (size * ViewTuning.ShardSpawnRadius);
                it.Vel = outward * ViewTuning.PuffPush + Vector3.up * ViewTuning.PuffRise;
                it.Size = size * rng.Range(0.8f, 1.2f);
                it.Life = ViewTuning.PuffLife;
            }
        }

        /// <summary>Sparks thrown backward along the floor from the base of a dashing egg.</summary>
        public void DashSparks(Vector2 pos, Vector2 backward, float eggRadius, int count)
        {
            Vector3 at = new Vector3(pos.x, arena.HeightAt(pos) + ViewTuning.DashSparkHeight, pos.y);
            for (int i = 0; i < count; i++)
            {
                float side = rng.Range(-ViewTuning.DashSparkSpread, ViewTuning.DashSparkSpread);
                Vector3 back = new Vector3(backward.x - backward.y * side, 0f, backward.y + backward.x * side);
                Item it = Take(Kind.Spark, assets.SphereMesh, assets.Spark);
                it.Pos = at + back * (eggRadius * ViewTuning.DashSparkBehind);
                it.Vel = back * rng.Range(ViewTuning.DashSparkSpeedMin, ViewTuning.DashSparkSpeedMax)
                    + Vector3.up * rng.Range(ViewTuning.DashSparkLiftMin, ViewTuning.DashSparkLiftMax);
                it.Size = rng.Range(ViewTuning.SparkSizeMin, ViewTuning.SparkSizeMax) * ViewTuning.DashSparkSize;
                it.Life = ViewTuning.SparkLife * rng.Range(1f - ViewTuning.SparkLifeJitter, 1f + ViewTuning.SparkLifeJitter);
            }
        }

        /// <summary>An egg hit the rim: a puff off the wall and a few sparks.</summary>
        public void WallHit(Vector2 point, Vector2 normal, float intensity)
        {
            float it = Mathf.Clamp01(intensity);
            Vector3 at = new Vector3(point.x, arena.HeightAt(point) + ViewTuning.WallPuffHeight, point.y);
            Item puff = Take(Kind.Puff, assets.SphereMesh, assets.Puff);
            puff.Pos = at;
            puff.Vel = new Vector3(normal.x, ViewTuning.WallPuffRise, normal.y) * ViewTuning.WallPuffPush;
            puff.Size = Mathf.Lerp(ViewTuning.WallPuffSizeMin, ViewTuning.WallPuffSizeMax, it);
            puff.Life = ViewTuning.PuffLife;
            Sparks(at, ViewTuning.WallSparksBase + (int)(it * ViewTuning.WallSparksPerIntensity), ViewTuning.WallSparkSpeed);
        }

        /// <summary>A small dust puff, for dashes and flying eggs. Direction is the way the egg travels.</summary>
        public void Dust(Vector2 pos, Vector2 direction, float eggRadius)
        {
            float scatter = ViewTuning.DustScatter;
            Item it = Take(Kind.Puff, assets.SphereMesh, assets.Puff);
            it.Pos = new Vector3(pos.x, arena.HeightAt(pos) + eggRadius * 0.25f, pos.y);
            it.Vel = new Vector3(-direction.x * ViewTuning.DustBack + rng.Range(-scatter, scatter), ViewTuning.DustRise, -direction.y * ViewTuning.DustBack + rng.Range(-scatter, scatter));
            it.Size = eggRadius * rng.Range(ViewTuning.DustSizeMin, ViewTuning.DustSizeMax);
            it.Life = ViewTuning.DustLife;
        }

        /// <summary>A shockwave: a ring that races outward along the floor to the given radius.</summary>
        public void Ring(Vector2 center, float radius)
        {
            Item it = Take(Kind.Ring, assets.RingMesh, assets.RingFade[0]);
            float reach = Mathf.Min(arena.Radius, center.magnitude + radius);
            it.Pos = new Vector3(center.x, arena.HeightAt(reach, 0f) + ViewTuning.RingLift, center.y);
            it.Size = radius;
            it.Life = ViewTuning.RingLife;
            it.Slot = 0;
        }

        /// <summary>Shell was restored: little green sparkles drift up around the egg.</summary>
        public void Sparkle(Vector2 pos, float eggRadius)
        {
            float floor = arena.HeightAt(pos);
            for (int i = 0; i < ViewTuning.SparkleCount; i++)
            {
                float ang = rng.Range(0f, Mathf.PI * 2f);
                float dist = eggRadius * rng.Range(0.3f, 1.1f);
                Item it = Take(Kind.Sparkle, assets.SphereMesh, assets.Sparkle);
                it.Pos = new Vector3(pos.x + Mathf.Cos(ang) * dist, floor + eggRadius * rng.Range(0.2f, 1.8f), pos.y + Mathf.Sin(ang) * dist);
                it.Vel = new Vector3(0f, rng.Range(ViewTuning.SparkleRiseMin, ViewTuning.SparkleRiseMax), 0f);
                it.Size = rng.Range(ViewTuning.SparkleSizeMin, ViewTuning.SparkleSizeMax);
                it.Life = ViewTuning.SparkleLife;
            }
        }

        /// <summary>Hide everything (a new run starts).</summary>
        public void Clear()
        {
            for (int i = 0; i < items.Length; i++)
            {
                Free(items[i]);
            }
        }

        // ---- Per frame ----

        /// <summary>Move every live piece. dt is game time (zero while paused or in hit-stop).</summary>
        public void Tick(float dt)
        {
            Quaternion camRot = rig.Camera.transform.rotation;
            for (int i = 0; i < items.Length; i++)
            {
                Item it = items[i];
                if (!it.Active)
                {
                    continue;
                }

                if (it.Delay > 0f)
                {
                    it.Delay -= dt;
                    continue;
                }

                it.Age += dt;
                if (it.Age >= it.Life)
                {
                    Free(it);
                    continue;
                }

                switch (it.K)
                {
                    case Kind.Shard:
                        TickShard(it, dt);
                        break;
                    case Kind.Drop:
                        TickDrop(it, dt);
                        break;
                    case Kind.Splat:
                        it.T.localScale = it.Scale * (it.Size * Shrink(it));
                        break;
                    case Kind.Puff:
                        TickPuff(it, dt);
                        break;
                    case Kind.Spark:
                        TickSpark(it, dt);
                        break;
                    case Kind.Star:
                        TickStar(it, camRot);
                        break;
                    case Kind.Ring:
                        TickRing(it);
                        break;
                    case Kind.Puddle:
                    case Kind.Albumen:
                    case Kind.Dome:
                        TickPuddle(it);
                        break;
                    case Kind.Sparkle:
                        TickSparkle(it, dt);
                        break;
                }
            }
        }

        private void TickShard(Item it, float dt)
        {
            if (!it.Resting)
            {
                it.Vel.y -= ViewTuning.Gravity * dt;
                float drag = Mathf.Exp(-ViewTuning.ShardDrag * dt);
                it.Vel.x *= drag;
                it.Vel.z *= drag;
                it.Pos += it.Vel * dt;
                it.Rot = Quaternion.Euler(it.Spin * dt) * it.Rot;

                float floor = arena.HeightAt(it.Pos.x, it.Pos.z) + it.Size * ViewTuning.ShardRest;
                if (it.Pos.y < floor)
                {
                    it.Pos.y = floor;
                    if (it.Vel.y < 0f)
                    {
                        it.Vel.y = -it.Vel.y * ViewTuning.ShardBounce;
                    }

                    it.Vel.x *= ViewTuning.ShardSlide;
                    it.Vel.z *= ViewTuning.ShardSlide;
                    it.Spin *= ViewTuning.ShardSpinKeep;
                    if (it.Vel.y < ViewTuning.ShardRestSpeed)
                    {
                        it.Resting = true;
                        it.Vel = Vector3.zero;
                    }
                }

                // Keep shards inside the rim: bounce them off it.
                float maxR = arena.Radius - ViewTuning.ShardRimMargin;
                float r2 = it.Pos.x * it.Pos.x + it.Pos.z * it.Pos.z;
                if (r2 > maxR * maxR)
                {
                    float r = Mathf.Sqrt(r2);
                    float nx = it.Pos.x / r;
                    float nz = it.Pos.z / r;
                    it.Pos.x = nx * maxR;
                    it.Pos.z = nz * maxR;
                    float outward = it.Vel.x * nx + it.Vel.z * nz;
                    if (outward > 0f)
                    {
                        it.Vel.x -= ViewTuning.ShardRimBounce * outward * nx;
                        it.Vel.z -= ViewTuning.ShardRimBounce * outward * nz;
                    }
                }
            }
            else
            {
                // Lying on the floor: ease into a flat pose and wait.
                it.Rot = Quaternion.Slerp(it.Rot, it.RestRot, 1f - Mathf.Exp(-ViewTuning.ShardSettle * dt));
            }

            it.T.SetPositionAndRotation(it.Pos, it.Rot);
            float s = it.Size * Shrink(it);
            it.T.localScale = new Vector3(s, s, s);
        }

        private void TickDrop(Item it, float dt)
        {
            it.Vel.y -= ViewTuning.Gravity * dt;
            it.Pos += it.Vel * dt;
            float ground = arena.HeightAt(it.Pos.x, it.Pos.z);
            if (it.Pos.y <= ground + it.Size * 0.4f && it.Vel.y < 0f)
            {
                // Splat: the drop flattens into a small spot of yolk on the floor.
                it.K = Kind.Splat;
                it.Age = 0f;
                it.Life = ViewTuning.SplatLife;
                it.Pos.y = ground + 0.02f;
                it.Vel = Vector3.zero;
                it.Scale = new Vector3(ViewTuning.SplatWide, ViewTuning.SplatThin, ViewTuning.SplatWide);
                it.T.SetPositionAndRotation(it.Pos, Quaternion.identity);
                it.T.localScale = it.Scale * it.Size;
                return;
            }

            float s = it.Size;
            it.T.SetPositionAndRotation(it.Pos, Quaternion.identity);
            it.T.localScale = new Vector3(s, s * 1.25f, s);
        }

        private void TickPuff(Item it, float dt)
        {
            it.Pos += it.Vel * dt;
            it.Vel *= Mathf.Exp(-ViewTuning.PuffDrag * dt);
            float t = it.Age / it.Life;
            float part = ViewTuning.PuffGrowPart;
            float grow = ViewTuning.FxStartScale + (1f - ViewTuning.FxStartScale) * ViewEase.OutCubic(t / part);
            float s = t < part ? grow : 1f - ViewEase.Smooth(part, 1f, t);
            it.T.position = it.Pos;
            it.T.localScale = new Vector3(it.Size * s, it.Size * s, it.Size * s);
        }

        private void TickSpark(Item it, float dt)
        {
            it.Vel.y -= ViewTuning.Gravity * ViewTuning.SparkGravity * dt;
            it.Pos += it.Vel * dt;
            float s = it.Size * (1f - it.Age / it.Life);
            Quaternion look = it.Vel.sqrMagnitude > 0.01f ? Quaternion.LookRotation(it.Vel) : Quaternion.identity;
            it.T.SetPositionAndRotation(it.Pos, look);
            it.T.localScale = new Vector3(s * ViewTuning.SparkWidth, s * ViewTuning.SparkWidth, s * ViewTuning.SparkLength);
        }

        private void TickStar(Item it, Quaternion camRot)
        {
            float t = it.Age / it.Life;
            float part = ViewTuning.StarGrowPart;
            float top = ViewTuning.StarOvershoot;
            float grow = ViewTuning.FxStartScale + (top - ViewTuning.FxStartScale) * ViewEase.OutBack(t / part);
            float s = t < part ? grow : top * (1f - ViewEase.Smooth(part, 1f, t));
            it.T.SetPositionAndRotation(it.Pos, camRot * Quaternion.AngleAxis(it.Aux, Vector3.forward));
            it.T.localScale = new Vector3(it.Size * s, it.Size * s, it.Size * s);
        }

        private void TickRing(Item it)
        {
            float t = it.Age / it.Life;
            float r = it.Size * ViewEase.OutCubic(t);
            int step = Mathf.Min(assets.RingFade.Length - 1, (int)(t * assets.RingFade.Length));
            if (step != it.Slot)
            {
                it.Slot = step;
                it.R.sharedMaterial = assets.RingFade[step];
            }

            it.T.SetPositionAndRotation(it.Pos, Quaternion.identity);
            it.T.localScale = new Vector3(r, 1f, r);
        }

        private void TickPuddle(Item it)
        {
            float grow = ViewEase.OutBack(it.Age / ViewTuning.PuddleGrow);
            float fade = 1f - ViewEase.Smooth(it.Life - ViewTuning.FxFade * 3f, it.Life, it.Age);
            float s = it.Size * grow * fade;
            it.T.SetPositionAndRotation(it.Pos, it.Rot);
            if (it.K == Kind.Dome)
            {
                float wobble = 1f + 0.05f * Mathf.Sin(it.Age * 9f);
                it.T.localScale = new Vector3(s, s * ViewTuning.PuddleDomeHeight * wobble, s);
            }
            else
            {
                it.T.localScale = new Vector3(s * it.Scale.x, 1f, s * it.Scale.z);
            }
        }

        private void TickSparkle(Item it, float dt)
        {
            it.Pos += it.Vel * dt;
            float t = it.Age / it.Life;
            float s = it.Size * Mathf.Sin(t * Mathf.PI);
            it.T.position = it.Pos;
            it.T.localScale = new Vector3(s, s, s);
        }

        // ---- Spawning helpers ----

        private void AddPuddle(Vector3 ground, Quaternion tilt, float size)
        {
            Quaternion rot = tilt * Quaternion.AngleAxis(rng.Range(0f, 360f), Vector3.up);
            Vector3 up = tilt * Vector3.up;
            float lift = ViewTuning.PuddleLift;

            Item white = Take(Kind.Albumen, assets.BlobMesh, assets.Albumen);
            SetPuddle(white, ground + up * (lift * 0.5f), rot, size * ViewTuning.PuddleWhiteScale, new Vector3(1.05f, 1f, 0.9f), 0f);

            SetPuddle(Take(Kind.Puddle, assets.BlobMesh, assets.Yolk), ground + up * lift, rot, size, Vector3.one, 0f);
            for (int i = 0; i < ViewTuning.PuddleLobes; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float offset = size * ViewTuning.PuddleLobeOffset;
                Vector3 at = ground + rot * new Vector3(Mathf.Cos(a) * offset, lift, Mathf.Sin(a) * offset);
                float lobe = size * rng.Range(ViewTuning.PuddleLobeMin, ViewTuning.PuddleLobeMax);
                SetPuddle(Take(Kind.Puddle, assets.BlobMesh, assets.Yolk), at, rot, lobe, Vector3.one, 0f);
            }

            SetPuddle(Take(Kind.Dome, assets.SphereMesh, assets.YolkLight), ground + up * lift, rot, size * ViewTuning.PuddleDomeScale, Vector3.one, ViewTuning.PuddleDomeDelay);
        }

        private void SetPuddle(Item it, Vector3 pos, Quaternion rot, float size, Vector3 stretch, float delay)
        {
            it.Pos = pos;
            it.Rot = rot;
            it.Size = size;
            it.Scale = stretch;
            it.Life = ViewTuning.PuddleLife;
            it.Delay = delay;
        }

        private void Star(Vector3 at, float size, bool withCore)
        {
            Item star = Take(Kind.Star, assets.StarMesh, assets.StarYellow);
            star.Pos = at;
            star.Size = size;
            star.Life = ViewTuning.StarLife;
            star.Aux = rng.Range(-ViewTuning.StarRollRange, ViewTuning.StarRollRange);
            if (withCore)
            {
                Item core = Take(Kind.Star, assets.StarMesh, assets.StarWhite);
                core.Pos = at - rig.Camera.transform.forward * ViewTuning.StarCoreOffset;
                core.Size = size * ViewTuning.StarCoreScale;
                core.Life = ViewTuning.StarLife;
                core.Aux = star.Aux + ViewTuning.StarCoreRoll;
            }
        }

        private void Sparks(Vector3 at, int count, float speedScale)
        {
            for (int i = 0; i < count; i++)
            {
                Item it = Take(Kind.Spark, assets.SphereMesh, assets.Spark);
                float ang = rng.Range(0f, Mathf.PI * 2f);
                float speed = rng.Range(ViewTuning.SparkSpeedMin, ViewTuning.SparkSpeedMax) * speedScale;
                it.Pos = at;
                it.Vel = new Vector3(Mathf.Cos(ang) * speed, rng.Range(ViewTuning.SparkLiftMin, ViewTuning.SparkLiftMax), Mathf.Sin(ang) * speed);
                it.Size = rng.Range(ViewTuning.SparkSizeMin, ViewTuning.SparkSizeMax);
                it.Life = ViewTuning.SparkLife * rng.Range(1f - ViewTuning.SparkLifeJitter, 1f + ViewTuning.SparkLifeJitter);
            }
        }

        private Item Take(Kind kind, Mesh mesh, Material material)
        {
            next = (next + 1) % items.Length;
            Item it = items[next];
            it.K = kind;
            it.Active = true;
            it.Resting = false;
            it.Age = 0f;
            it.Life = 1f;
            it.Size = 1f;
            it.Aux = 0f;
            it.Delay = 0f;
            it.Slot = -1;
            it.Pos = Vector3.zero;
            it.Vel = Vector3.zero;
            it.Spin = Vector3.zero;
            it.Scale = Vector3.one;
            it.Rot = Quaternion.identity;
            it.F.sharedMesh = mesh;
            it.R.sharedMaterial = material;
            it.R.enabled = true;
            it.T.localScale = Vector3.zero;
            return it;
        }

        private static void Free(Item it)
        {
            it.Active = false;
            it.K = Kind.None;
            it.R.enabled = false;
        }

        /// <summary>1 for most of a piece's life, then falling to 0 over the last FxFade seconds.</summary>
        private static float Shrink(Item it)
        {
            return Mathf.Clamp01((it.Life - it.Age) / ViewTuning.FxFade);
        }
    }
}
