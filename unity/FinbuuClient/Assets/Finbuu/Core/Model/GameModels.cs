// unity/FinbuuClient/Assets/Finbuu/Core/Model/GameModels.cs
// Typed views of the server payloads ('seed', 'joined', 'state'). Only the fields the Unity client reads today;
// unknown fields are ignored, so the server can evolve without breaking the client.
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Finbuu.Core.Model
{
    public sealed class Seed
    {
        [JsonProperty("startCoins")] public double StartCoins;
        [JsonProperty("tickSeconds")] public double TickSeconds;
        [JsonProperty("busStops")] public List<double> BusStops = new List<double>();
        [JsonProperty("street")] public StreetDesc Street;
        [JsonProperty("projects")] public JArray Projects;
        [JsonProperty("templates")] public List<Template> Templates = new List<Template>();
        [JsonProperty("economy")] public EconomyInfo Economy = new EconomyInfo();
    }

    public sealed class EconomyInfo
    {
        [JsonProperty("rate")] public double Rate = 1;   // ₺ per coin (Turkish UI shows ₺, other languages show coins)
    }

    public sealed class Template
    {
        [JsonProperty("key")] public string Key;
        [JsonProperty("price")] public double Price;
        [JsonProperty("sector")] public string Sector;
    }

    public sealed class StreetDesc
    {
        [JsonProperty("lotsX")] public double LotsX;
        [JsonProperty("endSpan")] public double EndSpan;
        [JsonProperty("start")] public List<StreetItem> Start = new List<StreetItem>();
        [JsonProperty("end")] public List<StreetItem> End = new List<StreetItem>();
    }

    public sealed class StreetItem
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("zone")] public string Zone;
        [JsonProperty("x")] public double? X;
        [JsonProperty("dx")] public double? Dx;
        [JsonProperty("w")] public double W;
        [JsonProperty("hmode")] public string HMode;
        [JsonProperty("floors")] public int? Floors;
        [JsonProperty("h")] public double? H;
        [JsonProperty("label")] public BiText Label;
        [JsonProperty("icon")] public string Icon;
        [JsonProperty("color")] public string Color;
    }

    public sealed class BiText
    {
        [JsonProperty("tr")] public string Tr;
        [JsonProperty("en")] public string En;
        public string Get(string lang) => lang == "en" && !string.IsNullOrEmpty(En) ? En : Tr;
    }

    public sealed class JoinInfo
    {
        [JsonProperty("roomId")] public string RoomId;
        [JsonProperty("mode")] public string Mode;
        [JsonProperty("pin")] public string Pin;
        [JsonProperty("city")] public string City;
        [JsonProperty("token")] public string Token;
        [JsonProperty("resumed")] public bool Resumed;
    }

    public sealed class Snapshot
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("mode")] public string Mode;
        [JsonProperty("day")] public int Day;
        [JsonProperty("calendar")] public Calendar Calendar;
        [JsonProperty("players")] public Dictionary<string, Player> Players = new Dictionary<string, Player>();
        [JsonProperty("companies")] public Dictionary<string, Company> Companies = new Dictionary<string, Company>();
        [JsonProperty("lots")] public List<Lot> Lots = new List<Lot>();
        [JsonProperty("flats")] public JArray Flats;
        [JsonProperty("speed")] public double Speed = 1;
        [JsonProperty("ownerId")] public string OwnerId;
        [JsonProperty("serverNow")] public long ServerNow;
        [JsonProperty("tickAt")] public long TickAt;
        [JsonProperty("log")] public List<LogEntry> Log = new List<LogEntry>();
    }

    public sealed class Calendar
    {
        [JsonProperty("day")] public int Day;
        [JsonProperty("month")] public int Month;
        [JsonProperty("year")] public int Year;
        [JsonProperty("quarter")] public int Quarter;
        [JsonProperty("monthKey")] public string MonthKey;
    }

    public sealed class Player
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("coins")] public double Coins;
        [JsonProperty("role")] public string Role;
        [JsonProperty("stats")] public PlayerStats Stats = new PlayerStats();
        [JsonProperty("x")] public double X;
        [JsonProperty("dir")] public int Dir = 1;
        [JsonProperty("avatar")] public int Avatar;
        [JsonProperty("team")] public string Team;
        [JsonProperty("loc")] public string Loc;
        [JsonProperty("afk")] public bool Afk;
        [JsonProperty("drive")] public string Drive;
        [JsonProperty("streak")] public int Streak;
    }

    public sealed class PlayerStats
    {
        [JsonProperty("xp")] public double Xp;
        [JsonProperty("level")] public int Level = 1;
        [JsonProperty("knowledge")] public double Knowledge;
        [JsonProperty("performance")] public double Performance = 1;
    }

    public sealed class Company
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("nameKey")] public string NameKey;
        [JsonProperty("workspace")] public string Workspace;
        [JsonProperty("lotId")] public int? LotId;
        [JsonProperty("founders")] public List<string> Founders = new List<string>();
        [JsonProperty("employees")] public List<string> Employees = new List<string>();
        [JsonProperty("cash")] public double Cash;
        [JsonProperty("sales")] public long Sales;
        [JsonProperty("isNpc")] public bool IsNpc;
        [JsonProperty("status")] public string Status;
        [JsonProperty("products")] public List<Product> Products = new List<Product>();
    }

    public sealed class Product
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("nameKey")] public string NameKey;
        [JsonProperty("price")] public double Price;
        [JsonProperty("discount")] public double Discount;
    }

    public sealed class Lot
    {
        [JsonProperty("id")] public int Id;
        [JsonProperty("type")] public string Type;
        [JsonProperty("size")] public int Size;
        [JsonProperty("companyIds")] public List<string> CompanyIds = new List<string>();
        [JsonProperty("owner")] public string Owner;
        [JsonProperty("rent")] public double Rent;
        [JsonProperty("price")] public double Price;
    }

    public sealed class LogEntry
    {
        [JsonProperty("at")] public long At;
        [JsonProperty("day")] public int Day;
        [JsonProperty("key")] public string Key;
        [JsonProperty("params")] public JObject Params;
    }
}
