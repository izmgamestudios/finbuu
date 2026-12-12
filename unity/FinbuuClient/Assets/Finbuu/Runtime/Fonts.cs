// unity/FinbuuClient/Assets/Finbuu/Runtime/Fonts.cs
// One TMP font for all text. Uses TMP_Settings' default font when TMP Essentials are imported; otherwise builds a
// dynamic SDF font asset from Unity's built-in LegacyRuntime.ttf at runtime, so labels never render invisible
// on a fresh project (Turkish glyphs ğüşıöç are covered by the dynamic atlas).
using TMPro;
using UnityEngine;

namespace Finbuu.Runtime
{
    public static class Fonts
    {
        private static TMP_FontAsset _main;

        public static TMP_FontAsset Main
        {
            get
            {
                if (_main != null) return _main;
                var settingsFont = TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;
                if (settingsFont != null) return _main = settingsFont;
                var legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _main = TMP_FontAsset.CreateFontAsset(legacy, 64, 6, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                _main.name = "Finbuu Dynamic (LegacyRuntime)";
                return _main;
            }
        }

        // World-space label (building signs, player names). Size is in world units.
        public static TextMeshPro WorldLabel(Transform parent, string name, string text, float size, Color color, Vector2 pos, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var t = go.AddComponent<TextMeshPro>();
            t.font = Main;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(4f, 0.5f);
            t.sortingOrder = order;
            return t;
        }
    }
}
