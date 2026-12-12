// unity/FinbuuClient/Assets/Finbuu/Core/Model/Locale.cs
// Reads the same public/locales/{tr,en}.json the web client uses (fetched from the server at runtime, so texts stay single-sourced).
// Mirrors i18next basics used by the server payloads: dotted keys, {{var}} interpolation, and params ending in "Key" are translated.
using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Finbuu.Core.Model
{
    public sealed class Locale
    {
        private static readonly Regex Var = new Regex(@"\{\{\s*(\w+)\s*\}\}", RegexOptions.Compiled);
        private JObject _doc = new JObject();
        public string Lang { get; private set; } = "tr";

        public void Load(string lang, string json)
        {
            Lang = lang;
            _doc = string.IsNullOrEmpty(json) ? new JObject() : JObject.Parse(json);
        }

        public bool Has(string key) => Lookup(key) != null;

        public string T(string key, JObject args = null)
        {
            if (string.IsNullOrEmpty(key)) return "";
            var s = Lookup(key) ?? key;
            if (args == null) return s;
            var resolved = Resolve(args);
            return Var.Replace(s, m => resolved.TryGetValue(m.Groups[1].Value, out var v) ? Format(v) : m.Value);
        }

        // { companyKey: "npc.coffee" } -> also exposes { company: "<translated>" }, like resolve() in public/js/app.js
        public JObject Resolve(JObject p)
        {
            var o = (JObject)p.DeepClone();
            foreach (var prop in p.Properties())
                if (prop.Name.EndsWith("Key") && prop.Value.Type == JTokenType.String)
                    o[prop.Name.Substring(0, prop.Name.Length - 3)] = T((string)prop.Value);
            return o;
        }

        public string CompanyName(Company c) => c == null ? "" : !string.IsNullOrEmpty(c.Name) ? c.Name : T(c.NameKey);

        private string Lookup(string key)
        {
            JToken cur = _doc;
            foreach (var part in key.Split('.'))
            {
                if (!(cur is JObject o) || !o.TryGetValue(part, out cur)) return null;
            }
            return cur.Type == JTokenType.String ? (string)cur : null;
        }

        private static string Format(JToken v) =>
            v.Type == JTokenType.Float ? ((double)v).ToString("0.##", CultureInfo.InvariantCulture)
            : v.Type == JTokenType.Integer ? ((long)v).ToString(CultureInfo.InvariantCulture)
            : v.ToString();
    }
}
