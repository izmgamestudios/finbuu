// unity/FinbuuClient/Assets/Finbuu/Core/Model/StreetLayout.cs
// C# port of layout() in public/js/world.js: the server owns the street plan (seed.street), the client only resolves
// x/width/height per building. Units are the web client's world pixels; the Unity layer converts (WorldScale).
using System;
using System.Collections.Generic;
using System.Linq;

namespace Finbuu.Core.Model
{
    public sealed class Building
    {
        public string Kind;        // home, guide, plaza, lot, oss, demoday, grants, locked, gamfed, parking, terminal, custom
        public string Id;          // 'lot3' for lots, street item id otherwise
        public double X, W, H;     // world px; H measured up from Ground
        public int Floors;
        public int Seed;
        public Lot Lot;            // lots only
        public double Cash;        // lots only: sum of tenant cash (drives the height)
        public BiText Label;
        public string Icon, Color;
        public double CenterX => X + W / 2;
    }

    public static class StreetLayout
    {
        public const double WorldH = 540, Ground = 460, Feet = 478;
        public const double DefaultLotsX = 720, LotW = 200, LotGap = 44;
        public const double GroundH = 86, FloorH = 48, RoofH = 12;
        public const int MaxFloors = 6;
        public const double AptGroundH = 62, AptFloorH = 40; public const int AptMaxDrawn = 9;
        public const int GamfedFloors = 10; public const double GamfedFloorH = 36;
        public const int DdMin = 3, DdMax = 12; public const double DdFloorH = 36, DdSignH = 96;
        public const double DefaultEndSpan = 3000;

        public static double AptHeight(int flats) => AptGroundH + Math.Min(AptMaxDrawn, Math.Max(1, flats)) * AptFloorH + RoofH;
        public static double HeightOf(int floors) => GroundH + floors * FloorH + RoofH;
        // 1 floor under 250, then one floor per doubling (500, 1k, 2k, 4k, 8k+)
        public static int FloorsFor(double cash) => Math.Max(1, Math.Min(MaxFloors, 1 + (int)Math.Floor(Math.Log(Math.Max(1, cash) / 250, 2))));

        public static double LotX(StreetDesc street, int i) => (street?.LotsX ?? DefaultLotsX) + i * (LotW + LotGap);
        public static double WorldWidth(StreetDesc street, int lots) => LotX(street, lots) + (street?.EndSpan ?? DefaultEndSpan);

        private static double DdHeight(int projects)
        {
            var floors = Math.Max(DdMin, Math.Min(DdMax, projects));
            var fh = Math.Max(22, Math.Min(DdFloorH, Math.Floor(264.0 / floors)));
            return GroundH + floors * fh + RoofH + DdSignH;
        }

        private static readonly Dictionary<string, int> Seeds = new Dictionary<string, int>
        { ["home"] = 900, ["guide"] = 901, ["plaza"] = 902, ["oss"] = 907, ["demoday"] = 904, ["grants"] = 908, ["locked"] = 903, ["gamfed"] = 909, ["parking"] = 905, ["terminal"] = 906 };

        private static int SeedOf(string id) => Seeds.TryGetValue(id, out var s) ? s : 1000 + id.Sum(c => (int)c) % 800;

        public static List<Building> Build(Seed seed, Snapshot state)
        {
            var street = seed?.Street;
            var lots = state?.Lots ?? new List<Lot>();
            var flats = state?.Flats?.Count ?? 1;
            var projects = seed?.Projects?.Count ?? 0;
            var list = new List<Building>();

            Building Make(StreetItem it, double x)
            {
                double h;
                if (it.Id == "demoday") h = DdHeight(projects);
                else if (it.HMode == "apt") h = AptHeight(flats);
                else if (it.HMode == "h") h = it.H ?? HeightOf(3);
                else h = HeightOf(it.Floors ?? 3);
                return new Building { Kind = it.Kind, Id = it.Id, Seed = SeedOf(it.Id), X = x, W = it.W, H = h, Floors = it.Floors ?? 0, Label = it.Label, Icon = it.Icon, Color = it.Color };
            }

            if (street != null) foreach (var it in street.Start) list.Add(Make(it, it.X ?? 0));
            foreach (var lot in lots)
            {
                double cash = 0;
                foreach (var cid in lot.CompanyIds) if (state.Companies.TryGetValue(cid, out var c)) cash += c.Cash;
                var floors = lot.CompanyIds.Count > 0 ? FloorsFor(cash) : 1;
                list.Add(new Building { Kind = "lot", Id = "lot" + lot.Id, Seed = lot.Id + 1, Lot = lot, Cash = cash, Floors = floors, X = LotX(street, lot.Id), W = LotW, H = HeightOf(floors) });
            }
            var L = LotX(street, lots.Count > 0 ? lots.Count : 12);
            if (street != null) foreach (var it in street.End) list.Add(Make(it, L + (it.Dx ?? 0)));
            return list.OrderBy(b => b.X).ToList();
        }

        // Building whose footprint contains x (the player is "in front of" it), or null on the sidewalk gaps
        public static Building At(IReadOnlyList<Building> buildings, double x)
        {
            foreach (var b in buildings) if (x >= b.X && x <= b.X + b.W) return b;
            return null;
        }
    }
}
