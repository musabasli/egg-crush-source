using UnityEngine;

// Used by the view and the game loop.
//
// Names of every art, model and sound asset the game loads at runtime. The files live under
// Assets/Game/Resources/EasterGame/. Any of them can be missing (for example while an asset is
// still being made), so every loader may return null and the code
// that asks must cope: no sound, a procedural stand-in, or a plain colored panel.

namespace EasterGame
{
    /// <summary>The asset manifest: resource paths and loaders that return null when a file is missing.</summary>
    public static class GameAssets
    {
        public const string ArtFolder = "EasterGame/Art/";
        public const string ModelFolder = "EasterGame/Models/";
        public const string AudioFolder = "EasterGame/Audio/";

        // ---- Art (Texture2D) ----

        /// <summary>Main menu background painting, 16:9, no text. The upper third is open sky for the logo.</summary>
        public const string MenuBackground = ArtFolder + "MenuBackground";

        /// <summary>The "EGG CRUSH" logo, about 3:2, with a transparent background.</summary>
        public const string Logo = ArtFolder + "Logo";

        // ---- Models (GameObject) ----

        /// <summary>
        /// The carrot hammer of the Carrot Smash ability. Model space: the grip end of the handle is at the
        /// local origin, the handle runs along local +Z, and the whole hammer is 1 unit long (z from 0 to 1)
        /// with the carrot head at the far end. The carrot's long axis lies along local X: the blunt striking
        /// face points to local -X and the leaves to local +X. Up is +Y. The head is about 0.85 wide (x from
        /// -0.37 to 0.47) and 0.42 thick, and it covers z from about 0.5 to 1.
        /// To swing it flat around an egg: place it at the egg, rotate it around Y so local +Z points along
        /// the hammer direction (Egg.AbilityAngle), and scale it uniformly by the swing radius. When the swing
        /// moves the head toward its local +X side, give the model a negative X scale so the blunt face leads.
        /// </summary>
        public const string CarrotHammer = ModelFolder + "CarrotHammer";

        // ---- Sounds (AudioClip, by name under AudioFolder) ----

        /// <summary>Sound effect clip names. Several variants of one sound share a prefix and end in _1, _2, ...</summary>
        public static class Sfx
        {
            /// <summary>An egg is crushed: the crunchy shell crack. The most important sound in the game.</summary>
            public static readonly string[] Crack = { "crack_1", "crack_2", "crack_3" };
            /// <summary>The wet yolk splat that follows a crack.</summary>
            public static readonly string[] Splat = { "splat_1", "splat_2" };
            /// <summary>Two eggs bump without much damage.</summary>
            public static readonly string[] HitLight = { "hit_light_1", "hit_light_2" };
            /// <summary>A hard damaging impact between eggs.</summary>
            public static readonly string[] HitHeavy = { "hit_heavy_1", "hit_heavy_2" };
            /// <summary>An egg slams into the rim.</summary>
            public const string Wall = "wall_1";
            /// <summary>The player dashes.</summary>
            public const string Dash = "dash_1";
            /// <summary>The carrot hammer swings.</summary>
            public const string AbilitySwing = "ability_swing";
            /// <summary>The carrot hammer lands on an egg.</summary>
            public const string AbilityHit = "ability_hit";
            /// <summary>The ability has finished cooling down.</summary>
            public const string AbilityReady = "ability_ready";
            /// <summary>A charger winds up its dash.</summary>
            public const string ChargeWarn = "charge_warn";
            /// <summary>The player loses shell.</summary>
            public const string PlayerHurt = "player_hurt";
            /// <summary>The player regains shell.</summary>
            public const string Heal = "heal_1";
            /// <summary>Any menu button.</summary>
            public const string UiClick = "ui_click";
            /// <summary>An upgrade card is chosen.</summary>
            public const string UiPick = "ui_pick";
            public const string WaveStart = "wave_start";
            public const string WaveClear = "wave_clear";
            public const string GameOver = "game_over";
        }

        /// <summary>The one looping music track, used in the menu and in play.</summary>
        public const string Music = "music_loop";

        // ---- Loaders ----

        /// <summary>Load a texture by one of the paths above. Null if it is missing.</summary>
        public static Texture2D LoadTexture(string path)
        {
            return Resources.Load<Texture2D>(path);
        }

        /// <summary>Load a model by one of the paths above. Null if it is missing.</summary>
        public static GameObject LoadModel(string path)
        {
            return Resources.Load<GameObject>(path);
        }

        /// <summary>Load a sound by clip name (for example Sfx.Dash or Music). Null if it is missing.</summary>
        public static AudioClip LoadClip(string clipName)
        {
            return Resources.Load<AudioClip>(AudioFolder + clipName);
        }
    }
}
