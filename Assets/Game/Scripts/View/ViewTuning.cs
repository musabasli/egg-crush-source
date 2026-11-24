namespace EasterGame
{
    /// <summary>
    /// Every number that shapes how the game looks and feels, in one place.
    /// Plain static fields, so a debug script can change them while playing.
    /// Units: meters, seconds and degrees unless a name says otherwise.
    /// </summary>
    public static class ViewTuning
    {
        // ---- Camera ----

        /// <summary>How steeply the camera looks down (90 would be straight down).</summary>
        public static float CamElevationDeg = 56f;
        /// <summary>Vertical field of view on wide screens.</summary>
        public static float CamFovLandscape = 36f;
        /// <summary>Vertical field of view on tall (portrait) screens.</summary>
        public static float CamFovPortrait = 52f;
        /// <summary>At or below this width/height the portrait field of view is used.</summary>
        public static float CamPortraitAspect = 0.6f;
        /// <summary>At or above this width/height the landscape field of view is used.</summary>
        public static float CamLandscapeAspect = 1.3f;
        /// <summary>Breathing room (multiplier) around the arena, sideways.</summary>
        public static float CamFitMarginX = 1.06f;
        /// <summary>Breathing room (multiplier) around the arena, up and down (leaves room for the HUD).</summary>
        public static float CamFitMarginY = 1.12f;
        /// <summary>
        /// Extra room above the arena on wide screens, as a fraction of the screen height, so the top HUD does not
        /// cover the far rim. It fades out toward portrait screens (same blend as the field of view).
        /// </summary>
        public static float CamFitTopInset = 0.05f;
        /// <summary>Extra meters added to the rim radius when fitting.</summary>
        public static float CamFitPad = 0.15f;
        /// <summary>Shift of the look-at point along world Z.</summary>
        public static float CamTargetZ = 0f;
        /// <summary>Height of the plane the pointer is projected on (about the egg's middle).</summary>
        public static float PointerPlaneHeight = 0.8f;
        /// <summary>Near plane at this fraction of the distance to the nearest part of the arena, but never closer than CamMinNear.</summary>
        public static float CamNearFraction = 0.5f;
        public static float CamMinNear = 0.5f;
        /// <summary>Far plane: this many times the camera distance, plus a pad (the meadow reaches far).</summary>
        public static float CamFarFactor = 2.5f;
        public static float CamFarPad = 60f;

        /// <summary>Trauma lost per second.</summary>
        public static float ShakeDecay = 1.9f;
        /// <summary>Largest camera offset in meters at full trauma.</summary>
        public static float ShakeMaxOffset = 0.38f;
        /// <summary>Largest camera roll in degrees at full trauma.</summary>
        public static float ShakeMaxRollDeg = 2.2f;
        /// <summary>Noise speed of the shake.</summary>
        public static float ShakeFrequency = 24f;
        public static float KickStiffness = 190f;
        public static float KickDamping = 13f;

        // ---- Input ----

        /// <summary>Real seconds after the game starts running before presses count.</summary>
        public static float InputStartDelay = 0.2f;
        /// <summary>A dash press waits this long for the sim to take it.</summary>
        public static float DashLatchSeconds = 0.4f;
        /// <summary>The mouse counts as moved after this many pixels.</summary>
        public static float MouseMoveThresholdPx = 3f;
        /// <summary>A touch shorter than this is a tap.</summary>
        public static float TapMaxSeconds = 0.25f;
        /// <summary>A touch that moves less than this is a tap.</summary>
        public static float TapMaxPixels = 26f;
        /// <summary>After any touch, the mouse is ignored for this many seconds (browsers can fake mouse events after a tap).</summary>
        public static float TouchPriorityWindow = 1.5f;
        /// <summary>Distance from the pointer where the egg starts to ease off.</summary>
        public static float PointerSlowRadius = 2.5f;

        // ---- Arena ----

        /// <summary>How far the floor rises from center to rim.</summary>
        public static float BowlDepth = 0.5f;
        public static int BowlRings = 24;
        public static int BowlSegments = 64;
        public static float RimThickness = 0.9f;
        public static float RimHeight = 0.6f;
        public static int RimBlocks = 24;
        public static int RimGroups = 3;
        public static int RimArcSteps = 3;
        public static float RimSmoothness = 0.5f;
        public static float FloorSmoothness = 0.35f;
        public static float WickerSmoothness = 0.1f;
        /// <summary>The floor mesh reaches this far past the arena radius, hidden under the rim.</summary>
        public static float BowlOverhang = 0.3f;
        public static int WallSegments = 96;
        /// <summary>The wicker wall sits this far inside the rim's outer edge, and reaches this far up under the rim.</summary>
        public static float WallInset = 0.03f;
        public static float WallOverlap = 0.03f;
        public static float GroundSmoothness = 0.05f;
        public static float GroundRadius = 80f;
        /// <summary>How far the meadow lies below the center of the floor.</summary>
        public static float GroundDrop = 0.9f;
        /// <summary>World size of one meadow texture tile.</summary>
        public static float MeadowTile = 10f;
        /// <summary>Wicker texture repeats per meter of wall.</summary>
        public static float WickerPerMeter = 0.55f;
        public static int SwirlTextureSize = 256;
        public static int MeadowTextureSize = 256;
        public static float LightElevationDeg = 48f;
        public static float LightYawDeg = 35f;
        public static float LightIntensity = 1.15f;
        /// <summary>How far toward the shadow color the equator and ground ambient go (0..1).</summary>
        public static float AmbientEquatorMix = 0.35f;
        public static float AmbientGroundMix = 0.7f;

        // ---- Egg model ----

        public static int EggSegments = 32;
        public static float EggSmoothness = 0.65f;
        /// <summary>Egg views made ahead of time. More are made if needed.</summary>
        public static int EggPoolWarm = 14;
        /// <summary>Face patch: lowest and highest point (egg units, body radius is 1) and half width in degrees.</summary>
        public static float FaceY0 = 1.25f;
        public static float FaceY1 = 2.35f;
        public static float FaceHalfAngleDeg = 64f;
        public static float FaceLift = 0.014f;
        /// <summary>The crack overlay is a slightly bigger copy of the egg.</summary>
        public static float CrackInflate = 1.008f;
        /// <summary>The whole egg leans back, away from the camera, so its face tilts up toward the high camera.</summary>
        public static float ViewTiltDeg = 12f;

        // ---- Egg motion ----

        public static float SpinBase = 150f;
        public static float SpinPerSpeed = 95f;
        public static float WobbleMinDeg = 1.2f;
        public static float WobbleMaxDeg = 13f;
        public static float WobbleFreqMin = 1.2f;
        public static float WobbleFreqExtra = 3.2f;
        public static float LeanMaxDeg = 9f;
        public static float LeanSpeedRef = 8f;
        public static float LeanFollow = 10f;
        public static float RadiusFollow = 12f;
        /// <summary>Breathing: how much the egg grows and shrinks, about once per two seconds.</summary>
        public static float Breathe = 0.015f;
        public static float PopStiffness = 260f;
        public static float PopDamping = 15f;
        public static float GrowPopKick = 4f;
        public static float PulseKick = 3.5f;

        // ---- Squash and stretch, flash, face ----

        public static float SquashStiffness = 300f;
        public static float SquashDamping = 17f;
        public static float SquashMin = 0.10f;
        public static float SquashMax = 0.42f;
        public static float HitHoldSeconds = 0.22f;
        public static float DashStretch = 0.30f;
        public static float DashKickStretch = 0.45f;
        public static float WindupSquash = 0.28f;
        public static float WindupJitter = 0.05f;
        public static float FlashSeconds = 0.08f;
        public static float PainSeconds = 0.30f;
        public static float BlinkHzBase = 5f;
        public static float BlinkHzExtra = 9f;
        public static float FaceYawClamp = 60f;
        public static float FaceFollow = 10f;
        public static float FaceLookMinSpeed = 0.4f;
        public static float FaceLookSpeedRef = 4f;
        /// <summary>Below this shell fraction the face looks worried.</summary>
        public static float HurtBelow = 0.5f;
        /// <summary>Below this shell fraction the face looks dizzy.</summary>
        public static float DizzyBelow = 0.18f;
        /// <summary>Shell fractions at which the three crack stages appear.</summary>
        public static float CrackStage1 = 0.70f;
        public static float CrackStage2 = 0.42f;
        public static float CrackStage3 = 0.18f;

        // ---- Spin streaks and dizzy stars ----

        /// <summary>
        /// The streak band is a funnel round the foot of the egg (egg units): bottom and top height,
        /// and its radius at each end (the shell itself is about 1 wide at the top of the band).
        /// </summary>
        public static float RibbonY0 = 0.30f;
        public static float RibbonY1 = 1.05f;
        public static float RibbonR0 = 0.55f;
        public static float RibbonR1 = 1.28f;
        /// <summary>The band turns this many times faster than the shell, plus a steady turn.</summary>
        public static float RibbonSpeedMult = 1.7f;
        public static float RibbonBaseSpin = 120f;
        /// <summary>Speed (m/s) at which the streaks are fully visible.</summary>
        public static float RibbonSpeedRef = 7f;
        public static float RibbonMaxAlpha = 0.85f;
        /// <summary>Dizzy stars: how many circle the egg's top, how fast, and how big (fraction of the egg's radius).</summary>
        public static float HaloSpinDegPerSec = 200f;
        public static float HaloRadius = 0.85f;
        public static float HaloHeight = 3.0f;
        public static float HaloStarSize = 0.26f;

        // ---- Blob shadow and charger lane ----

        /// <summary>Radius of the blob shadow as a multiple of the egg's radius (the soft edge fades inside it).</summary>
        public static float ShadowScale = 1.9f;
        public static float ShadowLift = 0.025f;
        public static float ShadowOffsetX = 0.12f;
        public static float ShadowOffsetZ = 0.10f;
        public static float LaneMaxLength = 12f;
        public static float LaneLift = 0.05f;
        public static float LaneAlphaMin = 0.45f;
        public static float LaneAlphaMax = 1f;
        public static float LanePulseHz = 2.2f;
        /// <summary>The warning lane stops following the target once the wind-up passes this fraction.</summary>
        public static float LaneLockAt = 0.8f;
        /// <summary>Seconds between dust puffs while an egg dashes or flies.</summary>
        public static float DustInterval = 0.07f;

        // ---- Effects ----

        /// <summary>
        /// The pool is a ring that reuses the oldest slot, so it must hold every effect started within the
        /// longest effect life (the yolk puddle, about 5.6 seconds). One crush takes about 34 slots, and a
        /// long shockwave chain of about 14 crushes in that time needs about 750.
        /// </summary>
        public static int FxPoolSize = 768;
        public static float Gravity = 18f;
        /// <summary>Time over which things shrink to nothing at the end of their life.</summary>
        public static float FxFade = 0.35f;
        public static int ShardsBig = 7;
        public static int ShardsChips = 5;
        public static float ShardLife = 3.2f;
        public static float ShardDrag = 1.1f;
        public static float ShardBounce = 0.38f;
        /// <summary>Resting height of a shard above the floor, as a fraction of its size.</summary>
        public static float ShardRest = 0.12f;
        public static float ShardRestSpeed = 1.2f;
        public static float ShardSettle = 9f;
        /// <summary>How much of the victim's velocity the shards inherit.</summary>
        public static float ShardInherit = 0.6f;
        public static float PuddleLife = 5.5f;
        public static float PuddleGrow = 0.28f;
        public static int DropCount = 5;
        public static float SplatLife = 2.5f;
        public static int PuffCount = 3;
        public static float PuffLife = 0.6f;
        public static float StarLife = 0.26f;
        public static float SparkLife = 0.38f;
        public static float SparkSpeedMin = 4f;
        public static float SparkSpeedMax = 9f;
        public static float RingLife = 0.45f;
        public static float RingLift = 0.08f;
        /// <summary>Inner radius of the shockwave ring relative to its outer radius.</summary>
        public static float RingInner = 0.86f;
        public static float SparkleLife = 0.8f;
        /// <summary>Radius of a comic star for the weakest and strongest hit, in meters.</summary>
        public static float HitStarMin = 0.35f;
        public static float HitStarMax = 0.95f;
        /// <summary>Radius of the star on a crush, as a multiple of the egg's radius.</summary>
        public static float CrushStarScale = 2f;
        /// <summary>
        /// Effects start at this fraction of their full size, so they are already visible
        /// while the game is frozen in hit-stop (their age does not advance during the freeze).
        /// </summary>
        public static float FxStartScale = 0.6f;

        // ---- Effect details: shards ----

        /// <summary>Burst speed sideways and upward, in meters per second.</summary>
        public static float ShardSpeedMin = 1.8f;
        public static float ShardSpeedMax = 4.8f;
        public static float ShardLiftMin = 3f;
        public static float ShardLiftMax = 7f;
        /// <summary>Where shards start: this fraction of the egg's radius from its middle.</summary>
        public static float ShardSpawnRadius = 0.45f;
        /// <summary>Piece size as a fraction of the egg's radius: big pieces, then small chips.</summary>
        public static float ShardBigMin = 0.42f;
        public static float ShardBigMax = 0.75f;
        public static float ShardChipMin = 0.16f;
        public static float ShardChipMax = 0.28f;
        /// <summary>Extra life, random up to this many seconds, so shards do not vanish together.</summary>
        public static float ShardLifeJitter = 0.8f;
        /// <summary>Largest tumble speed per axis, degrees per second.</summary>
        public static float ShardSpinMax = 540f;
        /// <summary>Chance that a resting shard lies with its shell side up (otherwise the cream inside shows).</summary>
        public static float ShardOutsideUp = 0.6f;
        /// <summary>Speed kept sideways, and tumble kept, after each bounce on the floor.</summary>
        public static float ShardSlide = 0.75f;
        public static float ShardSpinKeep = 0.55f;
        /// <summary>How hard shards bounce off the rim (1 = dead stop, 2 = perfect mirror).</summary>
        public static float ShardRimBounce = 1.6f;
        /// <summary>Shards stay this far inside the rim.</summary>
        public static float ShardRimMargin = 0.12f;
        /// <summary>With a shockwave chain (several crushes at once) pieces are fewer.</summary>
        public static int ChainChips = 2;
        public static int ChainDrops = 2;

        // ---- Effect details: yolk ----

        /// <summary>Puddle radius as a multiple of the egg's radius.</summary>
        public static float PuddleSizeMin = 1.5f;
        public static float PuddleSizeMax = 1.9f;
        public static float PuddleWhiteScale = 1.35f;
        public static int PuddleLobes = 3;
        public static float PuddleLobeOffset = 0.62f;
        public static float PuddleLobeMin = 0.38f;
        public static float PuddleLobeMax = 0.55f;
        public static float PuddleDomeScale = 0.5f;
        /// <summary>Height of the yolk dome relative to its radius.</summary>
        public static float PuddleDomeHeight = 0.45f;
        public static float PuddleDomeDelay = 0.08f;
        public static float PuddleLift = 0.03f;
        public static float DropSpeedMin = 2.5f;
        public static float DropSpeedMax = 5.5f;
        public static float DropLiftMin = 4f;
        public static float DropLiftMax = 8f;
        public static float DropSizeMin = 0.10f;
        public static float DropSizeMax = 0.18f;
        public static float DropLife = 3f;
        /// <summary>A landed drop flattens to this shape: wide (X, Z) and thin (Y).</summary>
        public static float SplatWide = 2.4f;
        public static float SplatThin = 0.16f;

        // ---- Effect details: puffs, stars, sparks, rings ----

        public static float PuffSizeMin = 0.55f;
        public static float PuffSizeMax = 0.85f;
        public static float PuffPush = 1.4f;
        public static float PuffRise = 1.2f;
        public static float PuffDrag = 3f;
        /// <summary>Fraction of a puff's life spent growing; it shrinks away for the rest.</summary>
        public static float PuffGrowPart = 0.45f;
        public static float DustLife = 0.4f;
        public static float DustSizeMin = 0.3f;
        public static float DustSizeMax = 0.5f;
        public static float DustBack = 0.6f;
        public static float DustRise = 0.5f;
        public static float DustScatter = 0.3f;
        /// <summary>Fraction of a star's life spent growing, and how far it overshoots.</summary>
        public static float StarGrowPart = 0.35f;
        public static float StarOvershoot = 1.1f;
        public static float StarCoreScale = 0.6f;
        public static float StarCoreRoll = 22f;
        public static float StarRollRange = 25f;
        /// <summary>The core star sits this many meters closer to the camera, so it draws on top.</summary>
        public static float StarCoreOffset = 0.15f;
        /// <summary>Crush star height above the egg's middle, as a fraction of the egg's radius.</summary>
        public static float CrushStarLift = 0.3f;
        /// <summary>Hits only get a bright core when stronger than this.</summary>
        public static float HitStarCoreAbove = 0.45f;
        public static float HitStarHeight = 0.8f;
        public static int CrushSparks = 6;
        public static int HitSparksBase = 3;
        public static float HitSparksPerIntensity = 5f;
        public static float SparkSizeMin = 0.07f;
        public static float SparkSizeMax = 0.12f;
        public static float SparkLiftMin = 1f;
        public static float SparkLiftMax = 4f;
        public static float SparkLifeJitter = 0.2f;
        /// <summary>Sparks fall slower than other things, as a fraction of Gravity.</summary>
        public static float SparkGravity = 0.5f;
        /// <summary>Spark shape: width and length along its flight.</summary>
        public static float SparkWidth = 0.55f;
        public static float SparkLength = 2.4f;
        public static float WallPuffPush = 1.6f;
        public static float WallPuffRise = 0.8f;
        public static float WallPuffSizeMin = 0.4f;
        public static float WallPuffSizeMax = 0.8f;
        public static float WallPuffHeight = 0.5f;
        public static int WallSparksBase = 2;
        public static float WallSparksPerIntensity = 4f;
        public static float WallSparkSpeed = 0.8f;
        public static int SparkleCount = 6;
        public static float SparkleRiseMin = 1.2f;
        public static float SparkleRiseMax = 2.4f;
        public static float SparkleSizeMin = 0.07f;
        public static float SparkleSizeMax = 0.12f;

        // ---- More egg details ----

        /// <summary>Squash and stretch never go past this much (0.6 is 60 percent).</summary>
        public static float SquashClamp = 0.6f;
        /// <summary>How much the sides swell when the squash axis shrinks (0.5 keeps the volume).</summary>
        public static float SquashVolume = 0.5f;
        /// <summary>A wind-up counts above this fraction.</summary>
        public static float WindupMin = 0.02f;
        public static float WindupJitterHzX = 83f;
        public static float WindupJitterHzZ = 97f;
        public static float StunWobbleMult = 1.5f;
        /// <summary>How fast the dash stretch turns toward the direction of travel (0..1 per frame).</summary>
        public static float DashYawBlend = 0.5f;
        public static float DustMinSpeed = 2f;
        /// <summary>Dust appears this far behind the egg, as a fraction of its radius.</summary>
        public static float DustOffset = 0.6f;
        public static float LaneMinLength = 0.5f;
        /// <summary>The lane fades in over this fraction of the wind-up (0.5 means by halfway).</summary>
        public static float LaneFadeInPart = 0.5f;
        /// <summary>A newly cracked shell pops by this share of PulseKick.</summary>
        public static float CrackPulse = 0.6f;
        public static float RibbonMinSpeed = 1f;
        public static float HaloStarSpin = 120f;
        /// <summary>The dizzy stars' orbit is flattened, to look right from a high camera.</summary>
        public static float HaloFlatten = 0.5f;

        // ---- Feedback strength ----

        public static float HitShake = 0.55f;
        public static float HitKick = 0.12f;
        public static float WallShake = 0.4f;
        public static float CrushShake = 0.75f;
        public static float PlayerCrushShake = 1f;
        public static float DashShake = 0.1f;
        public static float DashKick = 0.16f;
        public static float ShockwaveShake = 0.5f;
        /// <summary>Shake is stronger when the player is the one who got hurt.</summary>
        public static float PlayerHurtShakeMult = 1.3f;
        /// <summary>A crush shoves the camera this many times harder than a hit does.</summary>
        public static float CrushKickMult = 2f;
        /// <summary>Strength of the happy pop when an egg is launched or healed.</summary>
        public static float LaunchPulse = 0.5f;
        public static float HealPulse = 1f;
        public static int DashDustPuffs = 2;
        /// <summary>Hit-stop for the weakest and strongest damaging hit, in seconds.</summary>
        public static float HitStopMin = 0.05f;
        public static float HitStopMax = 0.08f;
        public static float CrushStop = 0.10f;
        public static float ChainStop = 0.04f;
        public static float WallStop = 0.05f;
        /// <summary>Hits weaker than this do not freeze the game.</summary>
        public static float MinStopIntensity = 0.15f;
    }
}
