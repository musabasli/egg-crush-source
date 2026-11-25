using NUnit.Framework;
using UnityEngine;

namespace EasterGame.Tests
{
    /// <summary>
    /// Checks the pure math of the view: the easing curves, the spring, the random numbers and the
    /// camera fit. No simulation is needed, and no rendering: the camera is only asked where things project.
    /// </summary>
    public class ViewMathTests
    {
        [Test]
        public void EasingCurvesStartAtZeroAndEndAtOne()
        {
            Assert.AreEqual(0f, ViewEase.OutCubic(0f), 1e-5f);
            Assert.AreEqual(1f, ViewEase.OutCubic(1f), 1e-5f);
            Assert.AreEqual(0f, ViewEase.OutBack(0f), 1e-5f);
            Assert.AreEqual(1f, ViewEase.OutBack(1f), 1e-5f);
            Assert.AreEqual(0f, ViewEase.OutElastic(0f), 1e-5f);
            Assert.AreEqual(1f, ViewEase.OutElastic(1f), 1e-5f);
        }

        [Test]
        public void OutBackOvershootsBeforeSettling()
        {
            float peak = 0f;
            for (int i = 0; i <= 20; i++)
            {
                peak = Mathf.Max(peak, ViewEase.OutBack(i / 20f));
            }

            Assert.Greater(peak, 1.05f);
        }

        [Test]
        public void SmoothIsFlatOutsideItsEdges()
        {
            Assert.AreEqual(0f, ViewEase.Smooth(0.2f, 0.8f, 0.1f), 1e-5f);
            Assert.AreEqual(1f, ViewEase.Smooth(0.2f, 0.8f, 0.9f), 1e-5f);
            Assert.AreEqual(0.5f, ViewEase.Smooth(0.2f, 0.8f, 0.5f), 1e-5f);
        }

        [Test]
        public void SpringSettlesOnItsTarget()
        {
            Spring spring = new Spring(0f);
            for (int i = 0; i < 120; i++)
            {
                spring.Step(1f, 260f, 15f, 1f / 60f);
            }

            Assert.AreEqual(1f, spring.Value, 0.01f);
            Assert.AreEqual(0f, spring.Velocity, 0.05f);
        }

        [Test]
        public void SpringStaysStableOnALongFrame()
        {
            Spring spring = new Spring(0f);
            spring.Step(1f, 300f, 17f, 0.1f);
            Assert.IsFalse(float.IsNaN(spring.Value));
            Assert.Less(Mathf.Abs(spring.Value), 3f);
        }

        [Test]
        public void SpringDoesNothingWhenTimeStands()
        {
            Spring spring = new Spring(0.25f);
            spring.Velocity = 2f;
            spring.Step(1f, 300f, 17f, 0f);
            Assert.AreEqual(0.25f, spring.Value, 1e-6f);
            Assert.AreEqual(2f, spring.Velocity, 1e-6f);
        }

        [Test]
        public void ViewRngIsDeterministicAndInRange()
        {
            ViewRng a = new ViewRng(77u);
            ViewRng b = new ViewRng(77u);
            for (int i = 0; i < 200; i++)
            {
                float x = a.Next();
                Assert.AreEqual(x, b.Next());
                Assert.GreaterOrEqual(x, 0f);
                Assert.Less(x, 1f);
                float r = a.Range(-2f, 3f);
                b.Range(-2f, 3f);
                Assert.GreaterOrEqual(r, -2f);
                Assert.LessOrEqual(r, 3f);
            }
        }

        [Test]
        public void CameraKeepsTheWholeRimInViewAtEveryAspect()
        {
            GameObject host = new GameObject("ViewMathTestHost");
            try
            {
                const float arenaRadius = 8f;
                CameraRig rig = new CameraRig(host.transform, arenaRadius);
                float[] aspects = { 16f / 9f, 21f / 9f, 4f / 3f, 1f, 9f / 16f, 9f / 19.5f };
                float rimRadius = arenaRadius + ViewTuning.RimThickness;
                float rimTop = ViewTuning.BowlDepth + ViewTuning.RimHeight;

                for (int i = 0; i < aspects.Length; i++)
                {
                    rig.Camera.aspect = aspects[i];
                    rig.Tick(0f);
                    for (int k = 0; k < 48; k++)
                    {
                        float a = k / 48f * Mathf.PI * 2f;
                        Vector3 world = new Vector3(Mathf.Cos(a) * rimRadius, rimTop, Mathf.Sin(a) * rimRadius);
                        Vector3 view = rig.Camera.WorldToViewportPoint(world);
                        string where = "aspect " + aspects[i] + ", rim point " + k;
                        Assert.Greater(view.z, 0f, where);
                        Assert.GreaterOrEqual(view.x, 0f, where);
                        Assert.LessOrEqual(view.x, 1f, where);
                        Assert.GreaterOrEqual(view.y, 0f, where);
                        Assert.LessOrEqual(view.y, 1f, where);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void TheTallestEggAtTheFarRimStaysInView()
        {
            GameObject host = new GameObject("ViewMathTestHost");
            try
            {
                const float arenaRadius = 8f;
                CameraRig rig = new CameraRig(host.transform, arenaRadius);
                float[] aspects = { 16f / 9f, 21f / 9f, 4f / 3f, 1f, 9f / 16f, 9f / 19.5f };

                // The tank is the biggest egg. Stand it against the far rim, leaned back, and look at the top of its head.
                float tankRadius = EggPresets.Tank().Radius;
                float size = tankRadius * ViewTuning.EggVisualScale;
                float tilt = ViewTuning.ViewTiltDeg * Mathf.Deg2Rad;
                float centerZ = arenaRadius - tankRadius;
                float floor = ViewTuning.BowlDepth * centerZ * centerZ / (arenaRadius * arenaRadius);
                Vector3 top = new Vector3(0f, floor + MeshFactory.EggHeight * size * Mathf.Cos(tilt), centerZ + MeshFactory.EggHeight * size * Mathf.Sin(tilt));

                for (int i = 0; i < aspects.Length; i++)
                {
                    rig.Camera.aspect = aspects[i];
                    rig.Tick(0f);
                    Vector3 view = rig.Camera.WorldToViewportPoint(top);
                    string where = "aspect " + aspects[i];
                    Assert.Greater(view.z, 0f, where);
                    Assert.GreaterOrEqual(view.x, 0f, where);
                    Assert.LessOrEqual(view.x, 1f, where);
                    Assert.GreaterOrEqual(view.y, 0f, where);
                    Assert.LessOrEqual(view.y, 1f, where);
                }
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void TheEggHasAClassicShape()
        {
            float height = MeshFactory.EggHeight;
            Assert.GreaterOrEqual(height / 2f, 1.3f, "clearly taller than wide");

            float widestAt = 0f;
            float widest = 0f;
            for (int i = 1; i < 400; i++)
            {
                float y = height * i / 400f;
                float r = MeshFactory.EggRadiusAt(y);
                if (r > widest)
                {
                    widest = r;
                    widestAt = y;
                }
            }

            Assert.AreEqual(1f, widest, 0.01f);
            Assert.Less(widestAt, height * 0.5f, "widest below the middle");
            Assert.Less(MeshFactory.EggRadiusAt(height * 0.75f), MeshFactory.EggRadiusAt(height * 0.25f), "narrower at the top");
            Assert.Greater(MeshFactory.EggRadiusAt(height * 0.05f), 0.4f, "a rounded base, not a peg");
            Assert.AreEqual(0f, MeshFactory.EggRadiusAt(0f), 1e-5f);
            Assert.AreEqual(0f, MeshFactory.EggRadiusAt(height), 1e-5f);
        }

        [Test]
        public void ATiltedEggIsLiftedExactlyEnoughToRestOnTheFloor()
        {
            Assert.AreEqual(0f, MeshFactory.RestLift(1f), 1e-5f);

            // Turn the egg's rounded base about its lowest point and find how far it then dips below the floor.
            float tilt = 20f * Mathf.Deg2Rad;
            float b = MeshFactory.EggBelly;
            float lowest = 0f;
            for (int i = 0; i <= 720; i++)
            {
                float t = i / 720f * Mathf.PI;
                float x = Mathf.Sin(t);
                float y = b * (1f - Mathf.Cos(t));
                lowest = Mathf.Min(lowest, y * Mathf.Cos(tilt) - x * Mathf.Sin(tilt));
            }

            Assert.AreEqual(-lowest, MeshFactory.RestLift(Mathf.Cos(tilt)), 0.002f);

            float last = 0f;
            for (int deg = 5; deg <= 60; deg += 5)
            {
                float lift = MeshFactory.RestLift(Mathf.Cos(deg * Mathf.Deg2Rad));
                Assert.Greater(lift, last);
                last = lift;
            }
        }

        [Test]
        public void SpinStagesGrowWithSpeedAndTheDashStageFollowsTheFlags()
        {
            float lastSlow = -1f;
            float lastFast = -1f;
            for (int i = 0; i <= 40; i++)
            {
                float speed = i * 0.5f;
                float slow = SpinMath.SlowRamp(speed);
                float fast = SpinMath.FastTarget(speed);
                Assert.GreaterOrEqual(slow, lastSlow);
                Assert.GreaterOrEqual(fast, lastFast);
                Assert.GreaterOrEqual(slow, 0f);
                Assert.LessOrEqual(slow, 1f);
                Assert.GreaterOrEqual(fast, 0f);
                Assert.LessOrEqual(fast, 1f);
                lastSlow = slow;
                lastFast = fast;
            }

            Assert.AreEqual(0f, SpinMath.SlowRamp(0f), 1e-6f);
            Assert.AreEqual(1f, SpinMath.SlowRamp(ViewTuning.SpinSlowFullSpeed), 1e-6f);
            Assert.AreEqual(0f, SpinMath.FastTarget(ViewTuning.SpinFastFrom), 1e-6f);
            Assert.AreEqual(1f, SpinMath.FastTarget(ViewTuning.SpinFastFull), 1e-6f);
            Assert.Less(ViewTuning.SpinFastFrom, ViewTuning.SpinFastFull);
            Assert.Less(ViewTuning.SpinFastFull, ViewTuning.SpinDashSpeed);

            Assert.AreEqual(1f, SpinMath.DashTarget(true, false, 0f), 1e-6f);
            Assert.AreEqual(1f, SpinMath.DashTarget(false, true, 0f), 1e-6f);
            Assert.AreEqual(1f, SpinMath.DashTarget(false, false, ViewTuning.SpinDashSpeed + 1f), 1e-6f);
            Assert.AreEqual(0f, SpinMath.DashTarget(false, false, ViewTuning.SpinFastFull), 1e-6f);
        }

        [Test]
        public void StageLevelsFollowTheirTargetAndStandStillWithTime()
        {
            Assert.AreEqual(0.3f, SpinMath.Follow(0.3f, 1f, 0f), 1e-6f);
            float up = SpinMath.Follow(0f, 1f, 0.05f);
            float down = 1f - SpinMath.Follow(1f, 0f, 0.05f);
            Assert.Greater(up, down, "rises faster than it falls");

            float level = 0f;
            for (int i = 0; i < 120; i++)
            {
                level = SpinMath.Follow(level, 1f, 1f / 60f);
            }

            Assert.AreEqual(1f, level, 0.01f);
        }

        [Test]
        public void TheBlurSwitchDoesNotFlicker()
        {
            float middle = (ViewTuning.SpinBlurOn + ViewTuning.SpinBlurOff) * 0.5f;
            Assert.IsFalse(SpinMath.BlurState(false, middle));
            Assert.IsTrue(SpinMath.BlurState(true, middle));
            Assert.IsTrue(SpinMath.BlurState(false, ViewTuning.SpinBlurOn + 0.01f));
            Assert.IsFalse(SpinMath.BlurState(true, ViewTuning.SpinBlurOff - 0.01f));
            Assert.Less(ViewTuning.SpinBlurOff, ViewTuning.SpinBlurOn);
        }

        [Test]
        public void YawOfTurnsTheFrameAlongTheDirection()
        {
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * Mathf.PI * 2f;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Vector3 axis = Quaternion.Euler(0f, SpinMath.YawOf(d * 3f), 0f) * Vector3.right;
                Assert.AreEqual(d.x, axis.x, 1e-4f);
                Assert.AreEqual(d.y, axis.z, 1e-4f);
            }
        }

        private static PoseSample PoseAt(float x)
        {
            PoseSample p;
            p.Position = new Vector3(x, 0f, 0f);
            p.Rotation = Quaternion.identity;
            p.Scale = Vector3.one;
            return p;
        }

        [Test]
        public void PoseHistoryRemembersWhereTheEggWasAtAnyFrameRate()
        {
            float step = 0.025f;
            float[] frames = { 0.06f, 0.016f, 0.033f, 0.1f, 0.016f };
            for (int round = 0; round < frames.Length; round++)
            {
                PoseHistory history = new PoseHistory(6);
                history.Fill(PoseAt(0f));
                PoseSample previous = PoseAt(0f);
                float t = 0f;
                for (int i = 0; i < 80; i++)
                {
                    float dt = frames[(i + round) % frames.Length];
                    t += dt;
                    PoseSample current = PoseAt(10f * t);
                    history.Advance(dt, previous, current, step);
                    previous = current;
                }

                // The egg moves 10 meters per second, so k steps ago it was 10 * k * step behind where it is now.
                for (int k = 1; k <= 3; k++)
                {
                    Assert.AreEqual(10f * (t - k * step), history.Lagged(k).Position.x, 0.03f, "round " + round + ", lag " + k);
                }
            }
        }

        [Test]
        public void HammerAngleIsSmoothBetweenStepsAndExactAtTheEndOfOne()
        {
            float omega = AbilityMath.AngularSpeed(1, 1f, 0.5f);
            Assert.AreEqual(4f * Mathf.PI, omega, 1e-4f);
            Assert.AreEqual(-4f * Mathf.PI, AbilityMath.AngularSpeed(-1, 1f, 0.5f), 1e-4f);
            Assert.AreEqual(0f, AbilityMath.AngularSpeed(1, 1f, 0f), 1e-6f);

            Assert.AreEqual(1.25f, AbilityMath.RenderedAngle(1.25f, omega, 1f, ArenaConfig.FixedDt), 1e-5f);
            float before = AbilityMath.RenderedAngle(1.25f, omega, 0f, ArenaConfig.FixedDt);
            Assert.AreEqual(omega * ArenaConfig.FixedDt, 1.25f - before, 1e-4f);
            float half = AbilityMath.RenderedAngle(1.25f, omega, 0.5f, ArenaConfig.FixedDt);
            Assert.AreEqual((1.25f + before) * 0.5f, half, 1e-4f);
        }

        [Test]
        public void TheBluntFaceOfTheCarrotAlwaysLeadsTheSwing()
        {
            // The model's blunt face is on its -X side and its handle runs along +Z. The head moves along the
            // turning direction of the hammer, which is the derivative of its direction.
            for (int dir = -1; dir <= 1; dir += 2)
            {
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * 0.55f;
                    Vector2 d = AbilityMath.Direction(angle);
                    Vector3 world = new Vector3(d.x, 0f, d.y);
                    Quaternion rot = Quaternion.LookRotation(world, Vector3.up);
                    Vector3 blunt = rot * (Vector3.left * AbilityMath.Mirror(dir));
                    Vector3 moving = new Vector3(-d.y, 0f, d.x) * dir;
                    string where = "direction " + dir + ", angle " + angle;
                    Assert.AreEqual(1f, Vector3.Dot(blunt, moving), 1e-4f, where);
                    Assert.AreEqual(1f, Vector3.Dot(rot * Vector3.forward, world), 1e-4f, where);
                }
            }
        }

        [Test]
        public void HammerPopsInWithAnOvershootAndAwayToNothing()
        {
            Assert.AreEqual(ViewTuning.HammerPopFrom, AbilityMath.PopIn(0f), 1e-4f);
            Assert.AreEqual(1f, AbilityMath.PopIn(ViewTuning.HammerPopSeconds), 1e-4f);
            float peak = 0f;
            for (int i = 0; i <= 20; i++)
            {
                peak = Mathf.Max(peak, AbilityMath.PopIn(ViewTuning.HammerPopSeconds * i / 20f));
            }

            Assert.Greater(peak, 1.03f);
            Assert.AreEqual(1f, AbilityMath.PopAway(0f), 1e-4f);
            Assert.AreEqual(0f, AbilityMath.PopAway(ViewTuning.HammerAwaySeconds), 1e-4f);
        }

        [Test]
        public void EggViewsAndEffectPoolsStayWithinTheirCaps()
        {
            GameObject host = new GameObject("ViewMathTestHost");
            ViewAssets assets = null;
            try
            {
                assets = new ViewAssets();
                SparkField sparks = new SparkField(host.transform, assets);
                Assert.AreEqual(ViewTuning.SparkFieldSize, sparks.Capacity);
                for (int i = 0; i < ViewTuning.SparkFieldSize * 3; i++)
                {
                    sparks.Emit(Vector3.zero, Vector3.up, 0.2f, 0.5f, 0f, i);
                    Assert.LessOrEqual(sparks.ActiveCount, sparks.Capacity);
                }

                sparks.Tick(1f, Quaternion.identity);
                Assert.AreEqual(0, sparks.ActiveCount);

                // One egg view, effects included, may own at most MaxRenderersPerEgg renderers.
                EggView view = new EggView(host.transform, assets, null, null, sparks, null);
                Assert.LessOrEqual(view.RendererCount, ViewTuning.MaxRenderersPerEgg);

                AbilityFx hammers = new AbilityFx(host.transform, assets, null, null, null);
                Assert.AreEqual(ViewTuning.HammerSlots, hammers.Capacity);
                Assert.AreEqual(0, hammers.ActiveCount);
            }
            finally
            {
                if (assets != null)
                {
                    assets.Dispose();
                }

                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ScreenToArenaUndoesTheProjection()
        {
            GameObject host = new GameObject("ViewMathTestHost");
            try
            {
                CameraRig rig = new CameraRig(host.transform, 8f);
                rig.Camera.aspect = 16f / 9f;
                rig.Tick(0f);

                Vector2[] spots = { new Vector2(0f, 0f), new Vector2(3f, 2f), new Vector2(-5f, -4f), new Vector2(6f, -1f) };
                for (int i = 0; i < spots.Length; i++)
                {
                    Vector3 world = SimMath.ToWorld(spots[i], ViewTuning.PointerPlaneHeight);
                    Vector3 screen = rig.Camera.WorldToScreenPoint(world);
                    Vector2 back;
                    Assert.IsTrue(rig.ScreenToArena(new Vector2(screen.x, screen.y), out back));
                    Assert.AreEqual(spots[i].x, back.x, 0.02f);
                    Assert.AreEqual(spots[i].y, back.y, 0.02f);
                }
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
