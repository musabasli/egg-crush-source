using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;

// ANTI-CHEAT, CLIENT SIDE ONLY. HONEST LIMIT: a browser game without a server runs entirely on the player's
// machine, so a determined cheater who can read and patch the game's memory or code can always win. Nothing in
// this folder changes that. What it does is make casual cheating harder and noisy: a number found with a memory
// scanner does not look like the number on the screen, a saved best score cannot be edited by hand, the game
// notices game time running ahead of its clock, and a run that fails these checks is marked as tampered and never
// saves a best score. The only real defence against cheating is a server that checks results.
//
// What these checks cannot do, stated plainly:
// - A copied save is accepted anywhere. The checksum covers only the number, not the browser, the install or the
//   player, so a valid saved best can be copied to another browser or shared, and an old one can be put back.
// - The key can be recovered from the build. It is a constant in the compiled code, and the IL2CPP metadata that
//   ships with every build names the method that uses it, so anyone who reverse engineers the game can forge saves.
// - Slow motion cannot be detected. Every clock a web page can read (performance.now, Date.now, the frame time) can
//   be slowed by the page itself, and a slow device looks the same as a slowed one. The clock check only notices
//   game time running ahead of its own clock (extra frames pushed in from the page, for example). A tool that
//   speeds up the page's clocks speeds up that clock too, and speeding up gives no advantage in this game anyway.
//
// None of the classes here is a MonoBehaviour, so none of their methods can be reached by name through
// SendMessage from the web page that hosts the game.

namespace EasterGame
{
    /// <summary>
    /// A number that never sits in memory as itself. It is stored XOR a random key, the key changes on every write
    /// and on every Rekey, and a keyed check value is stored next to it. A memory scanner looking for "150" finds
    /// nothing, and a scan for "value that did not change" fails because Rekey changes the stored words even when
    /// the number stays the same. If the stored words are edited without recomputing the check, the next read
    /// notices and sets Tampered.
    /// </summary>
    public sealed class SecureInt
    {
        private int stored;
        private int key;
        private uint check;
        private readonly uint salt;
        private bool tampered;
        private GameRng rng;

        public SecureInt(int seed)
        {
            unchecked
            {
                rng = new GameRng(seed ^ Environment.TickCount ^ (int)Stopwatch.GetTimestamp());
                salt = rng.NextUInt();
            }

            Write(0);
        }

        /// <summary>The number. Reading it verifies the check value and sets Tampered on a mismatch.</summary>
        public int Value
        {
            get
            {
                int value = stored ^ key;
                if (Seal(value, key, salt) != check)
                {
                    tampered = true;
                }

                return value;
            }
        }

        /// <summary>True once a read found the stored words and the check value out of step. It stays true until Reset.</summary>
        public bool Tampered
        {
            get { return tampered; }
        }

        public void Set(int value)
        {
            Write(value);
        }

        public void Add(int delta)
        {
            Write(unchecked(Value + delta));
        }

        /// <summary>Store the same number under a new key. Call it now and then so the stored words keep changing.</summary>
        public void Rekey()
        {
            Write(Value);
        }

        /// <summary>Set a number and forget an earlier tamper mark. For the start of a new run.</summary>
        public void Reset(int value)
        {
            tampered = false;
            Write(value);
        }

        private void Write(int value)
        {
            unchecked
            {
                key = (int)rng.NextUInt();
                stored = value ^ key;
                check = Seal(value, key, salt);
            }
        }

        private static uint Seal(int value, int key, uint salt)
        {
            unchecked
            {
                uint h = salt ^ 0x9E3779B9u;
                h ^= (uint)value * 0x85EBCA6Bu;
                h = (h << 13) | (h >> 19);
                h *= 0xC2B2AE35u;
                h ^= (uint)key * 0x27D4EB2Fu;
                h = (h << 11) | (h >> 21);
                h *= 0x165667B1u;
                h ^= h >> 15;
                h *= 0x85EBCA77u;
                h ^= h >> 13;
                return h;
            }
        }
    }

    /// <summary>SipHash-2-4, a small keyed hash. It gives the saved best score its checksum.</summary>
    public static class KeyedHash
    {
        public static ulong SipHash24(ulong key0, ulong key1, byte[] data, int length)
        {
            unchecked
            {
                ulong v0 = key0 ^ 0x736f6d6570736575UL;
                ulong v1 = key1 ^ 0x646f72616e646f6dUL;
                ulong v2 = key0 ^ 0x6c7967656e657261UL;
                ulong v3 = key1 ^ 0x7465646279746573UL;

                int blocks = length / 8;
                for (int i = 0; i < blocks; i++)
                {
                    ulong m = Load64(data, i * 8);
                    v3 ^= m;
                    Round(ref v0, ref v1, ref v2, ref v3);
                    Round(ref v0, ref v1, ref v2, ref v3);
                    v0 ^= m;
                }

                ulong last = (ulong)length << 56;
                int rest = length & 7;
                int offset = blocks * 8;
                for (int i = 0; i < rest; i++)
                {
                    last |= (ulong)data[offset + i] << (8 * i);
                }

                v3 ^= last;
                Round(ref v0, ref v1, ref v2, ref v3);
                Round(ref v0, ref v1, ref v2, ref v3);
                v0 ^= last;

                v2 ^= 0xffUL;
                Round(ref v0, ref v1, ref v2, ref v3);
                Round(ref v0, ref v1, ref v2, ref v3);
                Round(ref v0, ref v1, ref v2, ref v3);
                Round(ref v0, ref v1, ref v2, ref v3);
                return v0 ^ v1 ^ v2 ^ v3;
            }
        }

        private static ulong Load64(byte[] data, int offset)
        {
            unchecked
            {
                ulong value = 0;
                for (int i = 0; i < 8; i++)
                {
                    value |= (ulong)data[offset + i] << (8 * i);
                }

                return value;
            }
        }

        private static ulong Rotl(ulong x, int bits)
        {
            return (x << bits) | (x >> (64 - bits));
        }

        private static void Round(ref ulong v0, ref ulong v1, ref ulong v2, ref ulong v3)
        {
            unchecked
            {
                v0 += v1;
                v1 = Rotl(v1, 13);
                v1 ^= v0;
                v0 = Rotl(v0, 32);
                v2 += v3;
                v3 = Rotl(v3, 16);
                v3 ^= v2;
                v0 += v3;
                v3 = Rotl(v3, 21);
                v3 ^= v0;
                v2 += v1;
                v1 = Rotl(v1, 17);
                v1 ^= v2;
                v2 = Rotl(v2, 32);
            }
        }
    }

    /// <summary>
    /// The text form of the saved best score: the number, a dot, and a 64 bit keyed checksum in hex, for example
    /// "1250.3f9a0c52b1d4e687". A save that fails the check (edited by hand, cut short, copied from another
    /// number) is ignored. The key lives in the game code, so this stops editing the save, not reading the code.
    /// </summary>
    public static class SaveCodec
    {
        private const string Magic = "EGGCRUSH";
        private const int Version = 1;

        /// <summary>The largest best score the game accepts from a save.</summary>
        public const int MaxBest = 100000000;

        public static string Encode(int best)
        {
            int value = Math.Max(0, Math.Min(MaxBest, best));
            return value.ToString(CultureInfo.InvariantCulture) + "." + Tag(value).ToString("x16", CultureInfo.InvariantCulture);
        }

        public static bool TryDecode(string text, out int best)
        {
            best = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 40)
            {
                return false;
            }

            int dot = text.IndexOf('.');
            if (dot <= 0 || dot != text.LastIndexOf('.'))
            {
                return false;
            }

            string numberText = text.Substring(0, dot);
            string tagText = text.Substring(dot + 1);
            if (tagText.Length != 16)
            {
                return false;
            }

            int value;
            if (!int.TryParse(numberText, NumberStyles.None, CultureInfo.InvariantCulture, out value) || value < 0 || value > MaxBest)
            {
                return false;
            }

            ulong tag;
            if (!ulong.TryParse(tagText, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out tag))
            {
                return false;
            }

            if (tag != Tag(value))
            {
                return false;
            }

            best = value;
            return true;
        }

        private static ulong Tag(int value)
        {
            string payload = Magic + "|" + Version.ToString(CultureInfo.InvariantCulture) + "|" + value.ToString(CultureInfo.InvariantCulture);
            byte[] bytes = Encoding.UTF8.GetBytes(payload);

            // Each key is written as two halves and a mask, but these are constant expressions: the C# compiler folds
            // each one into a single 64 bit literal, so the build holds the key as plainly as if it were written out.
            // This hides nothing from someone who reads the compiled code (see the note at the top of this file).
            ulong key0 = ((ulong)0x6E5C3B1Au << 32 | 0x9D2F4A07u) ^ 0xA1B2C3D4E5F60718UL;
            ulong key1 = ((ulong)0x1F83D9ABu << 32 | 0xFB41BD6Bu) ^ 0x5BE0CD19137E2179UL;
            return KeyedHash.SipHash24(key0, key1, bytes, bytes.Length);
        }
    }
}
