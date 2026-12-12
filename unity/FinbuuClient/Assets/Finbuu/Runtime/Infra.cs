// unity/FinbuuClient/Assets/Finbuu/Runtime/Infra.cs
// Small runtime helpers: main-thread dispatch for socket callbacks, procedural sprites, world/pixel mapping, money formatting.
using System;
using System.Collections.Concurrent;
using System.Globalization;
using Finbuu.Core.Model;
using UnityEngine;

namespace Finbuu.Runtime
{
    // Socket frames arrive on a worker thread; Unity objects may only be touched on the main thread.
    public sealed class MainThreadDispatcher : MonoBehaviour
    {
        private readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();
        public void Enqueue(Action a) => _queue.Enqueue(a);

        private void Update()
        {
            var budget = 256;   // never stall a frame on a burst
            while (budget-- > 0 && _queue.TryDequeue(out var a))
            {
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }

    // The web client draws in "world px" (540 px tall, ground line at y = 460). Unity: 1 unit = 100 px, ground at y = 0.
    public static class WorldScale
    {
        public const float PxPerUnit = 100f;
        public static float X(double px) => (float)(px / PxPerUnit);
        public static float Len(double px) => (float)(px / PxPerUnit);
        public static float Y(double px) => (float)((StreetLayout.Ground - px) / PxPerUnit);   // web y grows downward
        public static double ToPx(float x) => x * PxPerUnit;
        public static readonly float FeetY = Y(StreetLayout.Feet);
    }

    public static class SpriteFactory
    {
        private static Sprite _square, _circle;

        // 1x1 unit white square, pivot bottom-centre: scale = (width, height) in units, position = foot point
        public static Sprite Square
        {
            get
            {
                if (_square != null) return _square;
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "FinbuuSquare" };
                var px = new Color32[16];
                for (var i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px); tex.Apply(false, true);
                return _square = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0f), 4f);
            }
        }

        public static Sprite Circle
        {
            get
            {
                if (_circle != null) return _circle;
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "FinbuuCircle" };
                var px = new Color32[n * n];
                var r = n / 2f - 0.5f;
                for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var d = Mathf.Sqrt((x - r) * (x - r) + (y - r) * (y - r));
                    var a = Mathf.Clamp01(r - d + 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
                tex.SetPixels32(px); tex.Apply(false, true);
                return _circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            }
        }

        public static SpriteRenderer Rect(Transform parent, string name, Color color, Vector2 pos, Vector2 size, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(size.x, size.y, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Square; sr.color = color; sr.sortingOrder = order;
            return sr;
        }

        public static SpriteRenderer Dot(Transform parent, string name, Color color, Vector2 pos, float diameter, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(diameter, diameter, 1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Circle; sr.color = color; sr.sortingOrder = order;
            return sr;
        }
    }

    public static class Palette
    {
        public static Color Hex(string hex, Color fallback = default)
        {
            return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
        }

        // Same deterministic outfit as lookFor() in public/js/world.js, so a player looks alike on web and Unity
        private static readonly string[] Skin = { "#f1c7a5", "#e0ac83", "#c68c5d", "#8d5a3b", "#f6d7bf" };
        private static readonly string[] Hair = { "#2b2118", "#5a3a22", "#a86b32", "#d9b26a", "#7a7a7a", "#1d1d1d" };
        private static readonly string[] Shirt = { "#4f8ff7", "#ef6f6c", "#5cc08a", "#f2b84b", "#9b7be0", "#4cc3c9", "#f28fb1", "#8aa1b8" };
        private static readonly string[] Pants = { "#34405a", "#4a4a4a", "#5b4a3a", "#2f5d7c" };
        public static readonly string[] Body = { "#e8c9a6", "#d9b48f", "#efd8bd", "#e3bfa0", "#d6c2a8", "#e9cfb0" };
        public static readonly string[] Roof = { "#9c6b4e", "#8a5d44", "#a5785a" };

        public struct Look { public Color Skin, Hair, Shirt, Pants; }

        public static Look LookFor(int n)
        {
            var k = Math.Abs(n);
            return new Look { Skin = Hex(Skin[k % 5]), Hair = Hex(Hair[(k * 7 + 3) % 6]), Shirt = Hex(Shirt[(k * 3 + 1) % 8]), Pants = Hex(Pants[(k * 5 + 2) % 4]) };
        }

        // Deterministic 0..1 hash, port of hash() in world.js (window lights, facade colours stay stable)
        public static float Hash(params int[] nums)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (var n in nums) { h ^= (uint)n * 2654435761u; h *= 16777619u; }
                h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
                return h / 4294967296f;
            }
        }
    }

    public static class Money
    {
        private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public static string Format(double coins, string lang, double rate, bool compact = true)
        {
            if (double.IsNaN(coins) || double.IsInfinity(coins)) return "—";
            if (lang != "tr")
            {
                var a = Math.Abs(coins);
                var v = compact && a >= 10000 ? (a / 1000).ToString("0.0", CultureInfo.InvariantCulture) + "k" : Math.Round(a).ToString("N0", CultureInfo.InvariantCulture);
                return (coins < 0 ? "−" : "") + v + "c";
            }
            var tl = coins * rate;
            if (compact && Math.Abs(tl) >= 1_000_000) return (tl / 1_000_000).ToString("0.#", Tr) + " Mn ₺";
            if (compact && Math.Abs(tl) >= 100_000) return (tl / 1_000).ToString("0", Tr) + " B ₺";
            return "₺" + Math.Round(tl).ToString("N0", Tr);
        }
    }
}
