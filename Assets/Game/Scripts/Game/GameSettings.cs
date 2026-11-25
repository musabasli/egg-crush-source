using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// The two sound switches of the menus (sound effects and music). They are saved with PlayerPrefs and every
    /// PlayerPrefs call is guarded, because storage can be blocked inside a browser iframe and must never break
    /// the game. A change takes effect at once: the audio director reads these values every frame.
    /// </summary>
    public static class GameSettings
    {
        public const string SoundKey = "EasterGame.SoundOn";
        public const string MusicKey = "EasterGame.MusicOn";

        private static bool soundOn = true;
        private static bool musicOn = true;
        private static bool loaded;

        /// <summary>False in tests: nothing is read from or written to PlayerPrefs.</summary>
        public static bool Persist = true;

        public static bool SoundOn
        {
            get
            {
                EnsureLoaded();
                return soundOn;
            }

            set
            {
                EnsureLoaded();
                if (soundOn == value)
                {
                    return;
                }

                soundOn = value;
                Store(SoundKey, value);
            }
        }

        public static bool MusicOn
        {
            get
            {
                EnsureLoaded();
                return musicOn;
            }

            set
            {
                EnsureLoaded();
                if (musicOn == value)
                {
                    return;
                }

                musicOn = value;
                Store(MusicKey, value);
            }
        }

        /// <summary>Read the saved switches. Missing or unreadable values mean "on".</summary>
        public static void Load()
        {
            loaded = true;
            soundOn = true;
            musicOn = true;
            if (!Persist)
            {
                return;
            }

            try
            {
                soundOn = ReadFlag(SoundKey);
                musicOn = ReadFlag(MusicKey);
            }
            catch (Exception)
            {
                soundOn = true;
                musicOn = true;
            }
        }

        /// <summary>Both switches on, without touching PlayerPrefs. For tests.</summary>
        public static void RestoreDefaults()
        {
            loaded = true;
            soundOn = true;
            musicOn = true;
        }

        private static void EnsureLoaded()
        {
            if (!loaded)
            {
                Load();
            }
        }

        private static void Store(string key, bool value)
        {
            if (!Persist)
            {
                return;
            }

            try
            {
                WriteFlag(key, value);
            }
            catch (Exception)
            {
                // Storage is unavailable. The switch still works for this session.
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ReadFlag(string key)
        {
            return PlayerPrefs.GetInt(key, 1) != 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WriteFlag(string key, bool value)
        {
            PlayerPrefs.SetInt(key, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
