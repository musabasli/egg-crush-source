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
