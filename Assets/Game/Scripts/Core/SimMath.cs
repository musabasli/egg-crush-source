using UnityEngine;

// Helpers for the view and for the brains that steer the eggs.

namespace EasterGame
{
    /// <summary>
    /// Conversions between the 2D arena plane and the 3D world, plus shared steering.
    /// A sim Vector2 (x, y) is world (x, height, y).
    /// </summary>
    public static partial class SimMath
    {
        /// <summary>Arena plane to world. The second component becomes world Z.</summary>
        public static Vector3 ToWorld(Vector2 simPoint, float height = 0f)
        {
            return new Vector3(simPoint.x, height, simPoint.y);
        }

        /// <summary>World to arena plane. World Z becomes the second component. Height is dropped.</summary>
        public static Vector2 ToSim(Vector3 worldPoint)
        {
            return new Vector2(worldPoint.x, worldPoint.z);
        }

        /// <summary>
        /// Arrive-style steering toward a point: full throttle when far, easing off inside slowRadius,
        /// and braking against the current velocity so the egg settles on the target instead of orbiting it.
        /// Returns a value for EggControl.Steer (length 0..1).
        /// </summary>
        public static Vector2 Seek(Egg self, Vector2 target, float slowRadius)
        {
            Vector2 toTarget = target - self.Position;
            float distance = toTarget.magnitude;
            if (distance < 0.0001f)
            {
                return BrakeSteer(self);
            }

            float wantedSpeed = self.Stats.MaxSpeed;
            if (slowRadius > 0f && distance < slowRadius)
            {
                wantedSpeed *= distance / slowRadius;
            }

            Vector2 wantedVelocity = toTarget * (wantedSpeed / distance);
            return VelocitySteer(self, wantedVelocity);
        }

        /// <summary>Steering that drives the egg's velocity toward a wanted velocity.</summary>
        public static Vector2 VelocitySteer(Egg self, Vector2 wantedVelocity)
        {
            // Reach the wanted velocity in about ResponseTime seconds, limited by full throttle.
            const float ResponseTime = 0.12f;
            float acceleration = Mathf.Max(0.01f, self.Stats.Acceleration);
            Vector2 steer = (wantedVelocity - self.Velocity) / (ResponseTime * acceleration);
            return Vector2.ClampMagnitude(steer, 1f);
        }

        /// <summary>Steering that brings the egg to a stop.</summary>
        public static Vector2 BrakeSteer(Egg self)
        {
            return VelocitySteer(self, Vector2.zero);
        }
    }
}
