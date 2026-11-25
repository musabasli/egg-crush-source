#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

// A stand-in for the player, used for automated play checks in the editor.
// It is compiled out of release builds so it cannot be used to cheat.
// Swap it in from a script:  GameRunner.Instance.Sim.Player.Brain = new AutoPilotBrain();

namespace EasterGame
{
    /// <summary>
    /// Plays the player's egg by itself: hunts the nearest enemy, dashes into it when lined up,
    /// swings the hammer when enemies are in reach, and backs off when its shell is low.
    /// </summary>
    public sealed class AutoPilotBrain : IEggBrain
    {
        /// <summary>Dash when an enemy is closer than this.</summary>
        public float DashRange = 4.5f;

        /// <summary>Below this shell fraction the autopilot keeps its distance between dashes.</summary>
        public float CarefulBelow = 0.3f;

        /// <summary>Set false to check the game without the active ability.</summary>
        public bool UseAbility = true;

        public EggControl Think(IArenaSim sim, Egg self, float dt)
        {
            EggControl control = new EggControl();

            Egg target = sim.Nearest(self.Position, Team.Enemy);
            if (target == null)
            {
                control.Steer = SimMath.Seek(self, Vector2.zero, 2f);
                return control;
            }

            Vector2 toTarget = target.Position - self.Position;
            float distance = toTarget.magnitude;
            Vector2 direction = distance > 0.0001f ? toTarget / distance : self.Facing;

            if (UseAbility && self.HasAbility && self.AbilityCooldownLeft <= 0f && !self.IsUsingAbility
                && distance < self.Stats.AbilityRadius + target.Stats.Radius - 0.2f)
            {
                control.Ability = true;
            }

            bool dashReady = self.CanDash && self.DashCooldownLeft <= 0f && !self.IsDashing;
            bool careful = self.ShellFraction < CarefulBelow && !dashReady;

            if (careful)
            {
                // Circle away from the target, drifting toward the middle of the arena.
                Vector2 away = -direction;
                Vector2 side = new Vector2(-direction.y, direction.x);
                Vector2 wanted = (away * 0.6f + side * 0.8f).normalized * self.Stats.MaxSpeed;
                wanted -= self.Position * 0.3f;
                control.Steer = SimMath.VelocitySteer(self, wanted);
                return control;
            }

            control.Steer = SimMath.Seek(self, target.Position, 0f);

            if (dashReady && distance < DashRange + target.Stats.Radius)
            {
                control.Dash = true;
                control.DashDir = direction;
            }

            return control;
        }
    }
}
#endif
