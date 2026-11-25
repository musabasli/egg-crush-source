using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EasterGame
{
    /// <summary>How important a sound is when all voices are busy. A more important sound may take over a voice.</summary>
    public static class SoundPriority
    {
        public const int Low = 10;
        public const int Normal = 40;
        public const int High = 70;
        public const int Ui = 80;

        /// <summary>The shell crack, the most important sound in the game: it is never dropped.</summary>
        public const int Crack = 100;
    }

    /// <summary>
    /// Bookkeeping for a fixed number of sound voices, without any audio code, so it can be tested. A voice is
    /// busy until a given time. When every voice is busy, a new sound may take over the least important (and
    /// then the oldest) voice that is less important than itself. A sound that is allowed to take over voices of
    /// its own importance as well (the crack) always finds a voice.
    /// </summary>
    public sealed class VoicePool
    {
        private readonly float[] busyUntil;
        private readonly int[] priority;
        private readonly float[] startedAt;

        public VoicePool(int count)
        {
            busyUntil = new float[count];
            priority = new int[count];
            startedAt = new float[count];
            for (int i = 0; i < count; i++)
            {
                busyUntil[i] = -1f;
                priority[i] = -1;
            }
        }

        public int Count
        {
            get { return busyUntil.Length; }
        }

        /// <summary>How many voices are busy at the given time.</summary>
        public int BusyCount(float now)
        {
            int busy = 0;
            for (int i = 0; i < busyUntil.Length; i++)
            {
                if (busyUntil[i] > now)
                {
                    busy++;
                }
            }

            return busy;
        }

        /// <summary>
        /// Claim a voice for a sound of the given priority that lasts duration seconds. Returns the voice, or -1
        /// if all voices are busy with sounds that this one may not take over.
        /// </summary>
        public int Acquire(int newPriority, float now, float duration, bool mayTakeEqual)
        {
            for (int i = 0; i < busyUntil.Length; i++)
            {
                if (busyUntil[i] <= now)
                {
                    Claim(i, newPriority, now, duration);
                    return i;
                }
            }

            int victim = -1;
            for (int i = 0; i < busyUntil.Length; i++)
            {
                int p = priority[i];
                bool allowed = p < newPriority || (mayTakeEqual && p == newPriority);
                if (!allowed)
                {
                    continue;
                }

                if (victim < 0 || p < priority[victim] || (p == priority[victim] && startedAt[i] < startedAt[victim]))
                {
                    victim = i;
                }
            }

            if (victim < 0)
            {
                return -1;
            }

            Claim(victim, newPriority, now, duration);
            return victim;
        }

        private void Claim(int voice, int newPriority, float now, float duration)
        {
            busyUntil[voice] = now + Mathf.Max(0.02f, duration);
            priority[voice] = newPriority;
            startedAt[voice] = now;
        }
    }

    /// <summary>
    /// Rate limiting for sounds, without any audio code, so it can be tested. Each kind of sound has a channel and
    /// a smallest gap: a pile-up of identical hits plays one sound, not a machine gun.
    /// </summary>
    public sealed class SoundGate
    {
        private readonly float[] lastTime;

        public SoundGate(int channels)
        {
            lastTime = new float[channels];
            for (int i = 0; i < channels; i++)
            {
                lastTime[i] = -100f;
            }
        }

        /// <summary>True if at least minInterval seconds have passed on this channel. Marks the time when it says yes.</summary>
        public bool Allow(int channel, float now, float minInterval)
        {
            if (now - lastTime[channel] < minInterval)
            {
                return false;
            }

            lastTime[channel] = now;
            return true;
        }
    }

    /// <summary>
    /// All the sound of the game: pooled voices with a cap, one music loop, and the cues that follow the sim's
    /// events. It is plain C# (no MonoBehaviour of its own): the AudioSources sit on a GameObject under the parent
    /// it is created with, and GameHud ticks it. Clips are loaded once through GameAssets and any of them may be
    /// missing, in which case that sound is simply silent.
    ///
    /// Nothing plays until the first click, tap or key press (browsers block sound before that), and the two menu
    /// switches (GameSettings) apply at once. Playing a sound allocates nothing.
    /// </summary>
    public sealed class AudioDirector : IDisposable
    {
        /// <summary>How many sound effects can play at once.</summary>
        public const int VoiceCount = 16;

        private const int PendingCapacity = 12;

        // ---- Loudness ----
        //
        // The shell crack is the clearest sound in the game. Loudest 100 ms of each file in dBFS (all files are
        // peak normalized): crack -15.3 to -16.9, splat -18, heavy hit -17, light hit -20 and -28, wall -18.7,
        // ability hit -13.5, swing -19, dash -20, other cues -17 to -26, music -17.
        // A sound plays at its file loudness plus its gain in dB. The weakest crack at its lowest gain (0.9) plays
        // at -17.8. With the gains below, every other effect at its highest gain plays at -19.4 or lower, so no
        // effect is louder than a crack, and no gain is above the lowest crack gain. The music, after MusicVolume
        // and MusicTrim, peaks at about -26 and is mostly near -33.
        private const float CrackGainSmall = 0.9f;
        private const float CrackGainBig = 1f;
        private const float HeavyHitGain = 0.6f;
        private const float LightHitGain = 0.9f;
        private const float WallGain = 0.8f;
        private const float AbilityHitGain = 0.45f;
        private const float SwingGain = 0.8f;
        private const float PickGain = 0.7f;
        private const float GameOverGain = 0.7f;
        private const float GuardGain = 0.8f;
        /// <summary>The guard tap is the light hit sound played this much higher.</summary>
        private const float GuardPitch = 1.7f;

        /// <summary>A heavy hit that comes in the same step as a crush (the killing blow) is pulled down to this share.</summary>
        private const float HeavyHitUnderCrack = 0.5f;

        /// <summary>Extra gain on the music loop, on top of GameTuning.MusicVolume, so that it stays under the effects.</summary>
        private const float MusicTrim = 0.7f;

        // A burst is the crushes that come within CrackBurstWindow seconds of the first one (a hammer swing or a
        // shockwave can break several eggs at once). They ripple: the first crack is immediate and at full gain, the
        // k-th starts k times CrackBurstSpacing later, through the delayed queue, at CrackBurstFalloff to the power k
        // but never under CrackBurstFloor. Each splat keeps its offset after its crack. Mixed from the real files
        // with the pitch spread of OnCrushed (60 fps, 250 random bursts), the median peak of the sum for two, three
        // and five cracks with their splats is 0.80, 0.83 and 0.85 (95th percentile 0.91, 0.97, 1.02; worst 1.17,
        // 1.15, 1.13), against 1.22, 1.63 and 2.44 when they all start together. The loudest 100 ms of the burst is
        // 2.4, 3.1 and 3.4 dB above a single kill. Five cracks and five splats need 9 of the PendingCapacity slots.
        private const float CrackBurstWindow = 0.05f;
        private const float CrackBurstSpacing = 0.035f;
        private const float CrackBurstFalloff = 0.8f;
        private const float CrackBurstFloor = 0.4f;

        private enum Channel
        {
            Hit,
            AbilityHit,
            Wall,
            Hurt,
            Heal,
            Warn,
            Count
        }

        private struct Pending
        {
            public bool Active;
            public AudioClip Clip;
            public float Volume;
            public float Pitch;
            public int Priority;
            public bool MayTakeEqual;
            public float Delay;
        }

        private readonly GameObject root;
        private readonly AudioSource[] voices;
        private readonly AudioSource musicSource;
        private readonly VoicePool pool;
        private readonly Pending[] pending = new Pending[PendingCapacity];
        private readonly SoundGate gate = new SoundGate((int)Channel.Count);

        private readonly AudioClip[] crack;
        private readonly AudioClip[] splat;
        private readonly AudioClip[] hitLight;
        private readonly AudioClip[] hitHeavy;
        private readonly AudioClip wall;
        private readonly AudioClip dash;
        private readonly AudioClip swing;
        private readonly AudioClip abilityHit;
        private readonly AudioClip abilityReady;
        private readonly AudioClip chargeWarn;
        private readonly AudioClip playerHurt;
        private readonly AudioClip heal;
        private readonly AudioClip uiClick;
        private readonly AudioClip uiPick;
        private readonly AudioClip waveStart;
        private readonly AudioClip waveClear;
        private readonly AudioClip gameOver;
        private readonly AudioClip musicClip;

        private IArenaSim sim;
        private GameRng rng;
        private float now;
        private bool unlocked;
        private bool ducked;
        private bool musicPlaying;
        private float musicLevel;
        private int lastCrack = -1;
        private int lastSplat = -1;
        private int lastHitLight = -1;
        private int lastHitHeavy = -1;
        private float lastCrushTime = -100f;
        private int streak;
        private int lastVoice = -1;
        private float crackBurstStart = -100f;
        private int crackBurstCount;
        private int heavyVoice = -1;
        private AudioClip heavyClip;
        private float heavyVolume;
        private int heavyTick = -1;
        private bool disposed;

        /// <summary>Tests switch this on: every decision is made and counted, but no AudioSource is touched.</summary>
        public bool DryRun;

        /// <summary>
        /// Watch the pointer and the keyboard for the first gesture. Tests switch this off so that a key pressed
        /// by the person running them cannot unlock the sound by accident.
        /// </summary>
        public bool PollGestures = true;

        /// <summary>Sounds that were started.</summary>
        public int PlayedCount { get; private set; }

        /// <summary>Sounds that found no free voice and were dropped.</summary>
        public int DroppedCount { get; private set; }

        /// <summary>Cracks that were started.</summary>
        public int CracksPlayed { get; private set; }

        /// <summary>Cracks that found no voice. This must stay zero.</summary>
        public int CracksDropped { get; private set; }

        /// <summary>Splats that were started.</summary>
        public int SplatsPlayed { get; private set; }

        /// <summary>The clip of the last sound that was started (for tests).</summary>
        public AudioClip LastClip { get; private set; }

        /// <summary>The pitch of the last sound that was started (for tests).</summary>
        public float LastPitch { get; private set; }

        /// <summary>The volume of the last sound that was started (for tests).</summary>
        public float LastVolume { get; private set; }

        /// <summary>Build the audio under parent. Clips come from GameAssets.</summary>
        public static AudioDirector Create(Transform parent)
        {
            return new AudioDirector(parent, GameAssets.LoadClip);
        }

        /// <summary>Same as Create, with another way to find clips by name (for tests).</summary>
        public static AudioDirector Create(Transform parent, Func<string, AudioClip> loader)
        {
            return new AudioDirector(parent, loader);
        }

        private AudioDirector(Transform parent, Func<string, AudioClip> loader)
        {
            rng = new GameRng(Environment.TickCount);
            pool = new VoicePool(VoiceCount);

            crack = LoadVariants(loader, GameAssets.Sfx.Crack);
            splat = LoadVariants(loader, GameAssets.Sfx.Splat);
            hitLight = LoadVariants(loader, GameAssets.Sfx.HitLight);
            hitHeavy = LoadVariants(loader, GameAssets.Sfx.HitHeavy);
            wall = loader(GameAssets.Sfx.Wall);
            dash = loader(GameAssets.Sfx.Dash);
            swing = loader(GameAssets.Sfx.AbilitySwing);
            abilityHit = loader(GameAssets.Sfx.AbilityHit);
            abilityReady = loader(GameAssets.Sfx.AbilityReady);
            chargeWarn = loader(GameAssets.Sfx.ChargeWarn);
            playerHurt = loader(GameAssets.Sfx.PlayerHurt);
            heal = loader(GameAssets.Sfx.Heal);
            uiClick = loader(GameAssets.Sfx.UiClick);
            uiPick = loader(GameAssets.Sfx.UiPick);
            waveStart = loader(GameAssets.Sfx.WaveStart);
            waveClear = loader(GameAssets.Sfx.WaveClear);
            gameOver = loader(GameAssets.Sfx.GameOver);
            musicClip = loader(GameAssets.Music);

            root = new GameObject("Audio");
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }

            voices = new AudioSource[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                voices[i] = NewSource(root, false);
            }

            musicSource = NewSource(root, true);
        }

        // ---- Switching on and off ----

        /// <summary>True once the player has clicked, tapped or pressed a key. Before that nothing plays.</summary>
        public bool Unlocked
        {
            get { return unlocked; }
        }

        /// <summary>Allow sound. Called by the first click, tap or key press.</summary>
        public void Unlock()
        {
            unlocked = true;
        }

        /// <summary>Make the music quieter (paused, picking an upgrade) or normal again.</summary>
        public void SetDucked(bool value)
        {
            ducked = value;
        }

        /// <summary>
        /// Apply the SOUND and MUSIC switches at once. Turning sound off stops every voice. Turning music off
        /// silences it immediately; turning it on fades it in again.
        /// </summary>
        public void ApplySettings()
        {
            if (!GameSettings.SoundOn)
            {
                for (int i = 0; i < pending.Length; i++)
                {
                    pending[i].Active = false;
                }

                if (!DryRun)
                {
                    for (int i = 0; i < voices.Length; i++)
                    {
                        if (voices[i] != null)
                        {
                            voices[i].Stop();
                        }
                    }
                }
            }

            if (!GameSettings.MusicOn)
            {
                musicLevel = 0f;
                StopMusic();
            }
        }

        // ---- Following the sim ----

        /// <summary>Start listening to the sim's events.</summary>
        public void Bind(IArenaSim simToWatch)
        {
            Unbind();
            sim = simToWatch;
            if (sim == null)
            {
                return;
            }

            sim.Hit += OnHit;
            sim.WallSlam += OnWallSlam;
            sim.Crushed += OnCrushed;
            sim.Dashed += OnDashed;
            sim.AbilityStarted += OnAbilityStarted;
            sim.Healed += OnHealed;
        }

        public void Unbind()
        {
            if (sim == null)
            {
                return;
            }

            sim.Hit -= OnHit;
            sim.WallSlam -= OnWallSlam;
            sim.Crushed -= OnCrushed;
            sim.Dashed -= OnDashed;
            sim.AbilityStarted -= OnAbilityStarted;
            sim.Healed -= OnHealed;
            sim = null;
        }

        // ---- Cues from the game loop ----

        public void PlayClick()
        {
            Play(uiClick, 0.8f, 1f + rng.Range(-0.03f, 0.03f), SoundPriority.Ui, 0f, false);
        }

        public void PlayPick()
        {
            Play(uiPick, PickGain, 1f, SoundPriority.Ui, 0f, false);
        }

        public void PlayWaveStart()
        {
            Play(waveStart, 0.8f, 1f, SoundPriority.High, 0f, false);
        }

        public void PlayWaveClear()
        {
            Play(waveClear, 0.9f, 1f, SoundPriority.High, 0f, false);
        }

        public void PlayGameOver()
        {
            Play(gameOver, GameOverGain, 1f, SoundPriority.Ui, 0f, false);
        }

        /// <summary>The ability has finished cooling down: a soft cue.</summary>
        public void PlayAbilityReady()
        {
            Play(abilityReady, 0.7f, 1f, SoundPriority.High, 0f, false);
        }

        /// <summary>A charger started its wind-up: the warning.</summary>
        public void PlayChargeWarn()
        {
            if (Gate(Channel.Warn, GameTuning.WarnMinInterval))
            {
                Play(chargeWarn, 0.8f, 1f + rng.Range(-0.04f, 0.04f), SoundPriority.High, 0f, false);
            }
        }

        // ---- Per frame ----

        /// <summary>Advance with real time: delayed sounds, the music fade, and the first gesture.</summary>
        public void Tick(float unscaledDeltaTime)
        {
            float dt = Mathf.Clamp(unscaledDeltaTime, 0f, 0.1f);
            now += dt;

            if (!unlocked && PollGestures && GestureThisFrame())
            {
                unlocked = true;
            }

            ServePending(dt);
            TickMusic(dt);
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            Unbind();
            if (root != null)
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(root);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        // ---- The sim's events ----

        private void OnCrushed(CrushEvent e)
        {
            PullHeavyHitUnderCrack();

            Egg victim = e.Victim;
            float radius = victim != null ? victim.Stats.Radius : 0.85f;

            // Bigger eggs crack deeper and a little louder.
            float size01 = Mathf.Clamp01((radius - 0.7f) / 0.6f);

            // Crushes close together climb in pitch a little, like a streak.
            if (now - lastCrushTime <= GameTuning.CrushStreakWindow)
            {
                streak = Mathf.Min(streak + 1, 6);
            }
            else
            {
                streak = 0;
            }

            lastCrushTime = now;

            float pitch = Mathf.Lerp(1.08f, 0.76f, size01) * (1f + streak * 0.025f) * (1f + rng.Range(-0.05f, 0.05f));
            float volume = Mathf.Lerp(CrackGainSmall, CrackGainBig, size01);
            float chainDelay = e.ChainDepth > 0 ? Mathf.Min(0.3f, 0.06f * e.ChainDepth) : 0f;

            // Crushes that come together ripple: the first at once and at full gain, the k-th a little later and softer.
            if (now - crackBurstStart > CrackBurstWindow)
            {
                crackBurstStart = now;
                crackBurstCount = 0;
            }

            int place = crackBurstCount++;
            float ripple = Mathf.Max(0f, crackBurstStart + place * CrackBurstSpacing - now);
            float burst = Mathf.Max(CrackBurstFloor, Mathf.Pow(CrackBurstFalloff, place));
            float delay = chainDelay + ripple;

            Play(Pick(crack, ref lastCrack), volume * burst, pitch, SoundPriority.Crack, delay, true);

            // The wet splat follows a few hundredths of a second after its own crack.
            Play(Pick(splat, ref lastSplat), volume * 0.85f * burst, pitch * rng.Range(0.92f, 1.02f), SoundPriority.Normal, delay + GameTuning.SplatDelay, false);
        }

        private void OnHit(HitEvent h)
        {
            if (h.ByAbility)
            {
                if (Gate(Channel.AbilityHit, GameTuning.AbilityHitMinInterval))
                {
                    Play(abilityHit, AbilityHitGain, 1f + rng.Range(-0.05f, 0.1f), SoundPriority.High, 0f, false);
                }

                return;
            }

            bool playerHurt = (h.A != null && h.A.Team == Team.Player && h.DamageToA > 0f)
                || (h.B != null && h.B.Team == Team.Player && h.DamageToB > 0f);
            if (playerHurt)
            {
                bool guarded = (h.GuardedA && h.A != null && h.A.Team == Team.Player)
                    || (h.GuardedB && h.B != null && h.B.Team == Team.Player);
                if (guarded)
                {
                    PlayGuard();
                }
                else
                {
                    PlayHurt();
                }
            }

            // Tiny bumps stay silent.
            if (!h.Damaging && h.Intensity01 < 0.2f)
            {
                return;
            }

            if (!Gate(Channel.Hit, GameTuning.HitMinInterval))
            {
                return;
            }

            bool heavy = h.Damaging && h.Intensity01 >= 0.45f;
            AudioClip clip = heavy ? Pick(hitHeavy, ref lastHitHeavy) : Pick(hitLight, ref lastHitLight);
            float volume = Mathf.Lerp(0.4f, 1f, h.Intensity01) * (heavy ? HeavyHitGain : LightHitGain);
            float pitch = 1f + rng.Range(-0.08f, 0.08f) - (heavy ? 0.05f : 0f);
            if (Play(clip, volume, pitch, SoundPriority.Low, 0f, false) && heavy)
            {
                // Remembered for OnCrushed: a crush in this same step makes this the killing blow.
                heavyVoice = lastVoice;
                heavyClip = clip;
                heavyVolume = volume;
                heavyTick = h.Tick;
            }
        }

        private void OnWallSlam(WallSlamEvent w)
        {
            if (w.Damage <= 0f && w.Intensity01 < 0.3f)
            {
                return;
            }

            if (Gate(Channel.Wall, GameTuning.WallMinInterval))
            {
                Play(wall, Mathf.Lerp(0.4f, 1f, w.Intensity01) * WallGain, 1f + rng.Range(-0.08f, 0.08f), SoundPriority.Low, 0f, false);
            }

            if (w.Damage > 0f && w.Egg != null && w.Egg.Team == Team.Player)
            {
                PlayHurt();
            }
        }

        private void OnDashed(DashEvent d)
        {
            if (d.Egg == null)
            {
                return;
            }

            // The player's dash is clear. A charger's dash is quieter and lower, its warning came first.
            bool player = d.Egg.Team == Team.Player;
            Play(dash, player ? 0.8f : 0.5f, (player ? 1f : 0.85f) + rng.Range(-0.04f, 0.04f), SoundPriority.Normal, 0f, false);
        }

        private void OnAbilityStarted(AbilityEvent a)
        {
            Play(swing, SwingGain, 1f + rng.Range(-0.03f, 0.03f), SoundPriority.High, 0f, false);
        }

        private void OnHealed(HealEvent h)
        {
            if (h.Egg != null && h.Egg.Team == Team.Player && h.Amount > 0.5f && Gate(Channel.Heal, GameTuning.HealMinInterval))
            {
                Play(heal, 0.7f, 1f + rng.Range(-0.03f, 0.03f), SoundPriority.Normal, 0f, false);
            }
        }

        private void PlayHurt()
        {
            if (Gate(Channel.Hurt, GameTuning.HurtMinInterval))
            {
                Play(playerHurt, 0.9f, 1f + rng.Range(-0.04f, 0.04f), SoundPriority.High, 0f, false);
            }
        }

        /// <summary>
        /// The player took the hit on its front guard: a light, high tap instead of the hurt sound. It shares the
        /// hurt sound's gate, so the two never pile up.
        /// </summary>
        private void PlayGuard()
        {
            if (Gate(Channel.Hurt, GameTuning.HurtMinInterval))
            {
                Play(Pick(hitLight, ref lastHitLight), GuardGain, GuardPitch + rng.Range(-0.05f, 0.05f), SoundPriority.High, 0f, false);
            }
        }

        // ---- Playing ----

        private bool Play(AudioClip clip, float volume, float pitch, int priority, float delay, bool mayTakeEqual)
        {
            if (clip == null || !unlocked || !GameSettings.SoundOn)
            {
                return false;
            }

            if (delay > 0.001f)
            {
                return Queue(clip, volume, pitch, priority, delay, mayTakeEqual);
            }

            return Start(clip, volume, pitch, priority, mayTakeEqual);
        }

        private bool Queue(AudioClip clip, float volume, float pitch, int priority, float delay, bool mayTakeEqual)
        {
            for (int i = 0; i < pending.Length; i++)
            {
                if (!pending[i].Active)
                {
                    pending[i].Active = true;
                    pending[i].Clip = clip;
                    pending[i].Volume = volume;
                    pending[i].Pitch = pitch;
                    pending[i].Priority = priority;
                    pending[i].MayTakeEqual = mayTakeEqual;
                    pending[i].Delay = delay;
                    return true;
                }
            }

            // No room to wait: play it now rather than lose it.
            return Start(clip, volume, pitch, priority, mayTakeEqual);
        }

        private bool Start(AudioClip clip, float volume, float pitch, int priority, bool mayTakeEqual)
        {
            float safePitch = Mathf.Clamp(pitch, 0.5f, 2f);
            float duration = clip.length / safePitch;
            int voice = pool.Acquire(priority, now, duration, mayTakeEqual);
            bool isCrack = priority == SoundPriority.Crack;
            if (voice < 0)
            {
                DroppedCount++;
                if (isCrack)
                {
                    CracksDropped++;
                }

                return false;
            }

            PlayedCount++;
            if (isCrack)
            {
                CracksPlayed++;
            }
            else if (IsSplat(clip))
            {
                SplatsPlayed++;
            }

            lastVoice = voice;
            LastClip = clip;
            LastPitch = safePitch;
            LastVolume = volume * GameTuning.SfxVolume;

            if (!DryRun)
            {
                AudioSource source = voices[voice];
                if (source != null)
                {
                    source.Stop();
                    source.clip = clip;
                    source.volume = Mathf.Clamp01(volume * GameTuning.SfxVolume);
                    source.pitch = safePitch;
                    source.Play();
                }
            }

            return true;
        }

        private bool IsSplat(AudioClip clip)
        {
            for (int i = 0; i < splat.Length; i++)
            {
                if (splat[i] == clip)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// A heavy hit and a crush in the same step are one killing blow, and the heavy hit has already started when
        /// the crush arrives. Pull it down in place so that it does not sit on the crack. It is neither skipped nor
        /// counted again.
        /// </summary>
        private void PullHeavyHitUnderCrack()
        {
            int voice = heavyVoice;
            heavyVoice = -1;
            if (voice < 0 || DryRun || sim == null || heavyTick != sim.Tick)
            {
                return;
            }

            AudioSource source = voices[voice];
            if (source != null && source.clip == heavyClip)
            {
                source.volume = Mathf.Clamp01(heavyVolume * HeavyHitUnderCrack * GameTuning.SfxVolume);
            }
        }

        private void ServePending(float dt)
        {
            for (int i = 0; i < pending.Length; i++)
            {
                if (!pending[i].Active)
                {
                    continue;
                }

                pending[i].Delay -= dt;
                if (pending[i].Delay > 0f)
                {
                    continue;
                }

                pending[i].Active = false;
                if (GameSettings.SoundOn)
                {
                    Start(pending[i].Clip, pending[i].Volume, pending[i].Pitch, pending[i].Priority, pending[i].MayTakeEqual);
                }
            }
        }

        /// <summary>True if enough time has passed since the last sound of this kind. Marks the time when it says yes.</summary>
        private bool Gate(Channel channel, float minInterval)
        {
            return gate.Allow((int)channel, now, minInterval);
        }

        private AudioClip Pick(AudioClip[] clips, ref int last)
        {
            if (clips.Length == 0)
            {
                return null;
            }

            if (clips.Length == 1)
            {
                last = 0;
                return clips[0];
            }

            // Never the same variant twice in a row.
            int index = rng.Range(0, clips.Length - 1);
            if (last >= 0 && index >= last)
            {
                index++;
            }

            last = index;
            return clips[index];
        }

        // ---- Music ----

        private void TickMusic(float dt)
        {
            float target = 0f;
            if (unlocked && musicClip != null && GameSettings.MusicOn)
            {
                target = GameTuning.MusicVolume * (ducked ? GameTuning.MusicDuckFactor : 1f);
            }

            float fastest = Mathf.Max(0.01f, GameTuning.MusicVolume);
            float seconds = target > musicLevel ? GameTuning.MusicFadeInSeconds : GameTuning.MusicFadeOutSeconds;
            float previous = musicLevel;
            musicLevel = Mathf.MoveTowards(musicLevel, target, fastest / Mathf.Max(0.05f, seconds) * dt);

            if (musicLevel > 0.0005f && !musicPlaying)
            {
                musicPlaying = true;
                if (!DryRun && musicSource != null)
                {
                    musicSource.clip = musicClip;
                    musicSource.loop = true;
                    musicSource.volume = musicLevel * MusicTrim;
                    musicSource.Play();
                }
            }

            if (!musicPlaying)
            {
                return;
            }

            if (musicLevel != previous && !DryRun && musicSource != null)
            {
                musicSource.volume = musicLevel * MusicTrim;
            }

            if (target <= 0f && musicLevel <= 0.0005f)
            {
                StopMusic();
            }
        }

        private void StopMusic()
        {
            musicLevel = 0f;
            if (!musicPlaying)
            {
                return;
            }

            musicPlaying = false;
            if (!DryRun && musicSource != null)
            {
                musicSource.volume = 0f;
                musicSource.Stop();
            }
        }

        /// <summary>The current music volume, for tests.</summary>
        public float MusicLevel
        {
            get { return musicLevel; }
        }

        /// <summary>True while the music source is running, for tests.</summary>
        public bool MusicPlaying
        {
            get { return musicPlaying; }
        }

        // ---- Helpers ----

        private static bool GestureThisFrame()
        {
            Pointer pointer = Pointer.current;
            if (pointer != null && pointer.press.wasPressedThisFrame)
            {
                return true;
            }

            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.anyKey.wasPressedThisFrame;
        }

        private static AudioClip[] LoadVariants(Func<string, AudioClip> loader, string[] names)
        {
            int found = 0;
            AudioClip[] all = new AudioClip[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                all[i] = loader(names[i]);
                if (all[i] != null)
                {
                    found++;
                }
            }

            AudioClip[] loaded = new AudioClip[found];
            int next = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null)
                {
                    loaded[next++] = all[i];
                }
            }

            return loaded;
        }

        private static AudioSource NewSource(GameObject host, bool loop)
        {
            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.volume = 1f;
            return source;
        }
    }
}
