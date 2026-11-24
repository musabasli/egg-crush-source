using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EasterGame
{
    /// <summary>
    /// The one camera: fixed, high, three-quarter view of the whole arena. It fits the rim circle
    /// to the screen for any aspect ratio (and refits when the aspect changes), and adds trauma
    /// shake and directional kicks on top. The view never moves otherwise.
    /// </summary>
    public sealed class CameraRig
    {
        private const int FitSamples = 48;

        private readonly Camera cam;
        private readonly Transform camT;
        private readonly Vector2[] ringDirs = new Vector2[FitSamples];
        private float arenaRadius;
        private float lastAspect = -1f;
        private Vector3 basePos;
        private Quaternion baseRot = Quaternion.identity;
        private float trauma;
        private float noiseT;
        private Spring kickX;
        private Spring kickZ;

        public Camera Camera
        {
            get { return cam; }
        }

        public CameraRig(Transform parent, float radius)
        {
            arenaRadius = radius;
            for (int i = 0; i < FitSamples; i++)
            {
                float a = (float)i / FitSamples * Mathf.PI * 2f;
                ringDirs[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }

            GameObject go = new GameObject("Camera");
            go.transform.SetParent(parent, false);
            go.tag = "MainCamera";
            camT = go.transform;
            cam = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Sky;
            cam.orthographic = false;
            cam.allowHDR = true;
            cam.allowMSAA = false;

            // A camera made in code starts with post-processing off, so switch it on here.
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            data.antialiasingQuality = AntialiasingQuality.Medium;
            data.renderShadows = false;
            data.volumeLayerMask = 1;

            Refit();
            camT.SetPositionAndRotation(basePos, baseRot);
        }

        /// <summary>The arena radius changed: fit again.</summary>
        public void SetArenaRadius(float radius)
        {
            arenaRadius = radius;
            Refit();
        }

        /// <summary>Call every frame (late). Refits on aspect change, then applies shake and kick.</summary>
        public void Tick(float unscaledDt)
        {
            if (Mathf.Abs(cam.aspect - lastAspect) > 0.002f)
            {
                Refit();
            }

            trauma = Mathf.Max(0f, trauma - ViewTuning.ShakeDecay * unscaledDt);
            noiseT += unscaledDt * ViewTuning.ShakeFrequency;
            kickX.Step(0f, ViewTuning.KickStiffness, ViewTuning.KickDamping, unscaledDt);
            kickZ.Step(0f, ViewTuning.KickStiffness, ViewTuning.KickDamping, unscaledDt);

            float s = trauma * trauma;
            float nx = Mathf.PerlinNoise(noiseT, 0.37f) * 2f - 1f;
            float ny = Mathf.PerlinNoise(0.91f, noiseT) * 2f - 1f;
            float nr = Mathf.PerlinNoise(noiseT, 7.3f) * 2f - 1f;
            Vector3 right = baseRot * Vector3.right;
            Vector3 up = baseRot * Vector3.up;
            Vector3 pos = basePos
                + right * (nx * s * ViewTuning.ShakeMaxOffset)
                + up * (ny * s * ViewTuning.ShakeMaxOffset)
                + new Vector3(kickX.Value, 0f, kickZ.Value);
            camT.SetPositionAndRotation(pos, baseRot * Quaternion.Euler(0f, 0f, nr * s * ViewTuning.ShakeMaxRollDeg));
        }

        /// <summary>Add camera shake (0..1, adds up and is capped at 1). Decays on its own, in real time.</summary>
        public void Shake(float amount)
        {
            trauma = Mathf.Min(1f, trauma + Mathf.Max(0f, amount));
        }

        /// <summary>Shove the camera along a direction on the arena plane; it springs back.</summary>
        public void Kick(Vector2 direction, float meters)
        {
            kickX.Value += direction.x * meters;
            kickZ.Value += direction.y * meters;
        }

        /// <summary>
        /// The arena-plane point under a screen pixel. Uses the unshaken camera pose, so steering
        /// does not jitter while the screen shakes. False if the pixel looks above the horizon.
        /// </summary>
        public bool ScreenToArena(Vector2 screenPixels, out Vector2 arenaPoint)
        {
            float w = Mathf.Max(1f, cam.pixelWidth);
            float h = Mathf.Max(1f, cam.pixelHeight);
            float nx = screenPixels.x / w * 2f - 1f;
            float ny = screenPixels.y / h * 2f - 1f;
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float aspect = cam.aspect > 0.1f ? cam.aspect : w / h;
            Vector3 dir = baseRot * new Vector3(nx * tanV * aspect, ny * tanV, 1f);
            if (dir.y > -0.0001f)
            {
                arenaPoint = Vector2.zero;
                return false;
            }

            float t = (ViewTuning.PointerPlaneHeight - basePos.y) / dir.y;
            Vector3 hit = basePos + dir * t;
            arenaPoint = SimMath.ToSim(hit);
            return true;
        }

        private void Refit()
        {
            float aspect = cam.aspect;
            if (!(aspect > 0.1f))
            {
                aspect = 16f / 9f;
            }

            lastAspect = cam.aspect;
            float k = Mathf.InverseLerp(ViewTuning.CamPortraitAspect, ViewTuning.CamLandscapeAspect, aspect);
            float vFov = Mathf.Lerp(ViewTuning.CamFovPortrait, ViewTuning.CamFovLandscape, k);
            cam.fieldOfView = vFov;
            float tanV = Mathf.Tan(vFov * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * aspect;

            float el = ViewTuning.CamElevationDeg * Mathf.Deg2Rad;
            Vector3 fwd = new Vector3(0f, -Mathf.Sin(el), Mathf.Cos(el));
            Vector3 up = new Vector3(0f, Mathf.Cos(el), Mathf.Sin(el));
            Vector3 target = new Vector3(0f, 0f, ViewTuning.CamTargetZ);

            float ringR = arenaRadius + ViewTuning.RimThickness + ViewTuning.CamFitPad;
            float rimTop = ViewTuning.BowlDepth + ViewTuning.RimHeight;

            // Sideways: the widest rim points decide how far back the camera must be.
            float dx = 0f;
            for (int i = 0; i < FitSamples; i++)
            {
                Vector3 p = new Vector3(ringDirs[i].x * ringR, rimTop, ringDirs[i].y * ringR - target.z);
                dx = Mathf.Max(dx, Mathf.Abs(p.x) * ViewTuning.CamFitMarginX / tanH - Vector3.Dot(p, fwd));
            }

            // Up and down: fit the far and near rim points between two limits, and center them between those.
            // The far (top) limit leaves extra room for the HUD on wide screens (CamFitTopInset, fades out for portrait).
            Vector3 far = new Vector3(0f, rimTop, ringR - target.z);
            Vector3 near = new Vector3(0f, rimTop, -ringR - target.z);
            float yA = Vector3.Dot(far, up);
            float zA = Vector3.Dot(far, fwd);
            float yB = Vector3.Dot(near, up);
            float zB = Vector3.Dot(near, fwd);
            float limitNear = tanV / ViewTuning.CamFitMarginY;
            float limitFar = tanV * (1f / ViewTuning.CamFitMarginY - 2f * ViewTuning.CamFitTopInset * k);
            float dy = (yA - yB - limitFar * zA - limitNear * zB) / (limitFar + limitNear);

            float d = Mathf.Max(dx, dy);
            float mid = (limitFar - limitNear) * 0.5f;
            float halfSpan = (yA - yB - mid * (zA - zB)) / (zA + zB + 2f * d);
            float shift = yA - (mid + halfSpan) * (zA + d);
            basePos = target + up * shift - fwd * d;
            baseRot = Quaternion.LookRotation(fwd, Vector3.up);
            cam.nearClipPlane = Mathf.Max(ViewTuning.CamMinNear, (d + zB) * ViewTuning.CamNearFraction);
            cam.farClipPlane = d * ViewTuning.CamFarFactor + ViewTuning.CamFarPad;
        }
    }
}
