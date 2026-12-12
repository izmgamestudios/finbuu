// unity/FinbuuClient/Assets/Finbuu/Runtime/StreetView.cs
// Draws the street from GameSession.Buildings: sky, skyline, road, sidewalk, buildings with windows and signs.
// Buildings are keyed by id and only rebuilt when their footprint/height/tenants change (state arrives up to 5x/s).
using System.Collections.Generic;
using System.Linq;
using Finbuu.Core.Model;
using TMPro;
using UnityEngine;

namespace Finbuu.Runtime
{
    public sealed class StreetView : MonoBehaviour
    {
        private sealed class Entry
        {
            public GameObject Root;
            public string Signature;
            public float TargetH, CurrentH;
            public Transform Body;          // scaled vertically for the grow/shrink animation
            public TextMeshPro Sign, Sub;
        }

        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        private GameSession _session;
        private Locale _locale;
        private Transform _ground;
        private float _builtWidth = -1;

        public void Init(GameSession session, Locale locale)
        {
            _session = session;
            _locale = locale;
        }

        public void Refresh()
        {
            if (_session?.Seed == null) return;
            var width = WorldScale.Len(_session.WorldMax);
            if (!Mathf.Approximately(width, _builtWidth)) BuildGround(width);

            var seen = new HashSet<string>();
            foreach (var b in _session.Buildings)
            {
                seen.Add(b.Id);
                var sig = Signature(b);
                if (_entries.TryGetValue(b.Id, out var e) && e.Signature == sig)
                {
                    e.TargetH = WorldScale.Len(b.H);
                    UpdateSign(e, b);
                    continue;
                }
                if (e != null) Destroy(e.Root);
                _entries[b.Id] = Create(b, sig, e?.CurrentH);
            }
            foreach (var id in _entries.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                Destroy(_entries[id].Root);
                _entries.Remove(id);
            }
        }

        // Height animates toward the server value: the "building grows with cash" moment should be visible, not a pop.
        private void Update()
        {
            foreach (var e in _entries.Values)
            {
                if (Mathf.Approximately(e.CurrentH, e.TargetH)) continue;
                e.CurrentH = Mathf.MoveTowards(e.CurrentH, e.TargetH, Time.deltaTime * 1.5f);
                var full = Mathf.Max(0.01f, e.TargetH);
                e.Body.localScale = new Vector3(1, e.CurrentH / full, 1);
                if (e.Sign != null) e.Sign.transform.localPosition = new Vector3(0, e.CurrentH + 0.18f, 0);
                if (e.Sub != null) e.Sub.transform.localPosition = new Vector3(0, e.CurrentH + 0.42f, 0);
            }
        }

        private static string Signature(Building b) =>
            b.Kind == "lot" ? $"lot|{b.X}|{b.Floors}|{string.Join(",", b.Lot.CompanyIds)}" : $"{b.Kind}|{b.X}|{b.W}|{b.H}|{b.Color}";

        private void BuildGround(float width)
        {
            if (_ground != null) Destroy(_ground.gameObject);
            _builtWidth = width;
            _ground = new GameObject("Ground").transform;
            _ground.SetParent(transform, false);
            var margin = 20f;
            var total = width + margin * 2;
            var cx = width / 2;
            // distant skyline (parallax handled by CameraRig moving this layer slower)
            var sky = new GameObject("Skyline").transform;
            sky.SetParent(_ground, false);
            sky.gameObject.AddComponent<Parallax>().Factor = 0.5f;
            for (var x = -margin; x < width + margin; x += 0.9f)
            {
                var h = 0.6f + Palette.Hash((int)(x * 10), 77) * 1.6f;
                SpriteFactory.Rect(sky, "Silhouette", new Color(0.72f, 0.80f, 0.88f), new Vector2(x, 0), new Vector2(0.85f, h), -50);
            }
            // road + sidewalk + kerb (sidewalk is where everyone walks: FEET line)
            SpriteFactory.Rect(_ground, "Road", new Color(0.33f, 0.35f, 0.40f), new Vector2(cx, -0.80f - 2f), new Vector2(total, 2f), -20);
            SpriteFactory.Rect(_ground, "Sidewalk", new Color(0.83f, 0.80f, 0.74f), new Vector2(cx, -0.30f), new Vector2(total, 0.30f), -19);
            SpriteFactory.Rect(_ground, "Kerb", new Color(0.62f, 0.60f, 0.56f), new Vector2(cx, -0.36f), new Vector2(total, 0.06f), -18);
            for (var x = -margin; x < width + margin; x += 1.2f)
                SpriteFactory.Rect(_ground, "LaneMark", new Color(0.95f, 0.95f, 0.85f, 0.8f), new Vector2(x, -1.35f), new Vector2(0.5f, 0.05f), -17);
            // trees and lamps between buildings, deterministic
            for (var x = 0f; x < width; x += 2.6f)
            {
                var r = Palette.Hash((int)(x * 10), 13);
                if (r < 0.5f) Tree(_ground, x + r);
                else Lamp(_ground, x + r);
            }
        }

        private static void Tree(Transform parent, float x)
        {
            SpriteFactory.Rect(parent, "Trunk", new Color(0.45f, 0.32f, 0.22f), new Vector2(x, -0.32f), new Vector2(0.08f, 0.5f), 2);
            SpriteFactory.Dot(parent, "Leaves", new Color(0.36f, 0.66f, 0.42f), new Vector2(x, 0.32f), 0.55f, 3);
        }

        private static void Lamp(Transform parent, float x)
        {
            SpriteFactory.Rect(parent, "Pole", new Color(0.3f, 0.32f, 0.36f), new Vector2(x, -0.32f), new Vector2(0.04f, 1.1f), 2);
            SpriteFactory.Dot(parent, "Bulb", new Color(1f, 0.92f, 0.6f), new Vector2(x, 0.8f), 0.12f, 3);
        }

        private Entry Create(Building b, string sig, float? fromH)
        {
            var root = new GameObject("B:" + b.Id);
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(WorldScale.X(b.CenterX), 0, 0);
            var w = WorldScale.Len(b.W);
            var h = WorldScale.Len(b.H);
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);

            var facade = FacadeColor(b);
            SpriteFactory.Rect(body, "Facade", facade, Vector2.zero, new Vector2(w, h), 0);
            SpriteFactory.Rect(body, "Roof", Palette.Hex(Palette.Roof[b.Seed % Palette.Roof.Length]), new Vector2(0, h - 0.12f), new Vector2(w + 0.08f, 0.12f), 1);
            if (b.Kind == "lot") DrawLot(body, b, w, h);
            else DrawFloors(body, b, w, h);

            var e = new Entry { Root = root, Signature = sig, Body = body, TargetH = h, CurrentH = fromH ?? h };
            e.Body.localScale = new Vector3(1, Mathf.Clamp01(e.CurrentH / Mathf.Max(0.01f, h)), 1);
            e.Sign = Fonts.WorldLabel(root.transform, "Sign", "", 0.9f, new Color(0.15f, 0.17f, 0.22f), new Vector2(0, e.CurrentH + 0.18f), 20);
            e.Sub = Fonts.WorldLabel(root.transform, "Sub", "", 0.7f, new Color(0.25f, 0.45f, 0.30f), new Vector2(0, e.CurrentH + 0.42f), 20);
            UpdateSign(e, b);
            return e;
        }

        private Color FacadeColor(Building b)
        {
            if (!string.IsNullOrEmpty(b.Color)) return Color.Lerp(Palette.Hex(b.Color), Color.white, 0.55f);
            if (b.Kind == "lot" && b.Lot.CompanyIds.Count == 0) return new Color(0.86f, 0.86f, 0.84f);
            return Palette.Hex(Palette.Body[b.Seed % Palette.Body.Length]);
        }

        // Ground floor = shop window with counter; upper floors = windows lit by a stable hash
        private static void DrawLot(Transform body, Building b, float w, float h)
        {
            var gh = WorldScale.Len(StreetLayout.GroundH);
            var empty = b.Lot.CompanyIds.Count == 0;
            SpriteFactory.Rect(body, "ShopWindow", empty ? new Color(0.70f, 0.72f, 0.74f) : new Color(0.98f, 0.93f, 0.80f), new Vector2(-w * 0.12f, 0.06f), new Vector2(w * 0.62f, gh * 0.62f), 1);
            SpriteFactory.Rect(body, "Door", new Color(0.45f, 0.33f, 0.25f), new Vector2(w * 0.32f, 0f), new Vector2(w * 0.18f, gh * 0.72f), 1);
            if (!empty) SpriteFactory.Rect(body, "Awning", b.Lot.Type == "coworking" ? new Color(0.36f, 0.62f, 0.86f) : new Color(0.90f, 0.42f, 0.38f), new Vector2(-w * 0.12f, gh * 0.70f), new Vector2(w * 0.7f, 0.08f), 2);
            for (var f = 0; f < b.Floors; f++)
            {
                var y = gh + f * WorldScale.Len(StreetLayout.FloorH) + 0.1f;
                for (var i = 0; i < 4; i++)
                {
                    var lit = Palette.Hash(b.Seed, f, i) > 0.45f;
                    SpriteFactory.Rect(body, "Window", lit ? new Color(1f, 0.90f, 0.62f) : new Color(0.55f, 0.66f, 0.78f), new Vector2(-w / 2 + w * (0.14f + i * 0.24f), y), new Vector2(w * 0.14f, 0.26f), 1);
                }
            }
        }

        private static void DrawFloors(Transform body, Building b, float w, float h)
        {
            var rows = Mathf.Max(1, Mathf.FloorToInt((h - 0.5f) / 0.45f));
            var cols = Mathf.Max(2, Mathf.FloorToInt(w / 0.5f));
            for (var r = 0; r < rows; r++)
            for (var c = 0; c < cols; c++)
            {
                var lit = Palette.Hash(b.Seed, r, c) > 0.5f;
                SpriteFactory.Rect(body, "Window", lit ? new Color(1f, 0.90f, 0.62f) : new Color(0.58f, 0.68f, 0.80f), new Vector2(-w / 2 + (c + 0.5f) * (w / cols), 0.45f + r * 0.45f), new Vector2(w / cols * 0.5f, 0.24f), 1);
            }
            SpriteFactory.Rect(body, "Entrance", new Color(0.40f, 0.30f, 0.24f), new Vector2(0, 0), new Vector2(Mathf.Min(0.5f, w * 0.25f), 0.6f), 2);
        }

        private void UpdateSign(Entry e, Building b)
        {
            string title, sub = "";
            if (b.Kind == "lot")
            {
                var s = _session.State;
                var c = _session.FirstCompanyAt(b.Lot);
                title = c == null ? _locale.T("ui.emptyLot") + $" · {b.Lot.Size} m²" : _locale.CompanyName(c) + (b.Lot.CompanyIds.Count > 1 ? $" +{b.Lot.CompanyIds.Count - 1}" : "");
                if (c != null) sub = Money.Format(b.Cash, _locale.Lang, _session.Seed.Economy?.Rate ?? 1);
                if (s != null && _session.MyCompanyAt(b.Lot) != null) title = "★ " + title;
            }
            else
            {
                var label = b.Label?.Get(_locale.Lang);
                title = !string.IsNullOrEmpty(label) ? label : KindTitle(b.Kind);
                if (!string.IsNullOrEmpty(b.Icon)) title = b.Icon + " " + title;
            }
            if (e.Sign.text != title) e.Sign.text = title;
            if (e.Sub.text != sub) e.Sub.text = sub;
        }

        private string KindTitle(string kind)
        {
            switch (kind)
            {
                case "home": return _locale.Lang == "en" ? "Home" : "Ev";
                case "guide": return _locale.Lang == "en" ? "Guide" : "Kılavuz";
                case "plaza": return "Plaza";
                case "oss": return _locale.Lang == "en" ? "Open Source" : "Açık Kaynak";
                case "demoday": return "Demo Day";
                case "grants": return _locale.Lang == "en" ? "Grants" : "Hibeler";
                case "locked": return "🔒";
                case "gamfed": return "GamFed";
                case "parking": return _locale.Lang == "en" ? "Parking" : "Otopark";
                case "terminal": return _locale.Lang == "en" ? "Bus Terminal" : "Otogar";
                default: return kind;
            }
        }
    }

    // Moves a background layer with a fraction of the camera's x movement (depth illusion).
    public sealed class Parallax : MonoBehaviour
    {
        public float Factor = 0.5f;
        private Camera _cam;

        private void LateUpdate()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;
            transform.localPosition = new Vector3(_cam.transform.position.x * Factor, 0, 0);
        }
    }
}
