// unity/FinbuuClient/Assets/Finbuu/Core/Model/GameSession.cs
// Engine-free game session: wires SocketIoClient events into typed state and exposes the actions the Unity client sends.
// Server stays authoritative (economy, NPCs, rooms); this class only mirrors what it broadcasts.
using System;
using System.Collections.Generic;
using Finbuu.Core.Net;
using Newtonsoft.Json.Linq;

namespace Finbuu.Core.Model
{
    public sealed class RemotePos { public double X; public int Dir; public double ReceivedAt; }

    public sealed class GameSession : IDisposable
    {
        public readonly SocketIoClient Socket;
        public Seed Seed { get; private set; }
        public Snapshot State { get; private set; }
        public JoinInfo Join { get; private set; }
        public List<Building> Buildings { get; private set; } = new List<Building>();
        public readonly Dictionary<string, RemotePos> Positions = new Dictionary<string, RemotePos>();   // latest posBatch per player
        public string MyId => Socket.Sid;
        public Player Me => State != null && MyId != null && State.Players.TryGetValue(MyId, out var p) ? p : null;
        public bool InRoom => Join != null && State != null;

        public event Action SeedChanged;
        public event Action Joined;
        public event Action StateChanged;
        public event Action<string> Toast;                  // translation key
        public event Action<string, JToken> Notice;          // questDone, levelUp, badge, streak, chest, ... (raw payload)

        public Func<double> Clock = () => Environment.TickCount / 1000.0;   // seconds; Unity passes Time.realtimeSinceStartup

        public GameSession(SocketIoClient socket)
        {
            Socket = socket;
            socket.On("seed", d => { Seed = d.ToObject<Seed>(); Rebuild(); SeedChanged?.Invoke(); });
            socket.On("joined", d => { Join = d.ToObject<JoinInfo>(); Joined?.Invoke(); });
            socket.On("state", d => { State = d.ToObject<Snapshot>(); PrunePositions(); Rebuild(); StateChanged?.Invoke(); });
            socket.On("posBatch", ApplyPosBatch);
            socket.On("toast", d => Toast?.Invoke(d?.Type == JTokenType.String ? (string)d : d?.ToString()));
            foreach (var evt in new[] { "questDone", "levelUp", "badge", "streak", "chest", "seasonMilestone", "classDone", "announce" })
            {
                var name = evt;
                socket.On(name, d => Notice?.Invoke(name, d));
            }
        }

        private void Rebuild() { if (Seed != null) Buildings = StreetLayout.Build(Seed, State); }

        // posBatch: [[id, x, dir], ...] every 100 ms (volatile)
        private void ApplyPosBatch(JToken d)
        {
            if (!(d is JArray arr)) return;
            var now = Clock();
            foreach (var row in arr)
            {
                if (!(row is JArray r) || r.Count < 3) continue;
                var id = (string)r[0];
                if (id == MyId) continue;   // own position is client-predicted
                if (!Positions.TryGetValue(id, out var p)) Positions[id] = p = new RemotePos();
                p.X = (double)r[1]; p.Dir = (int)r[2]; p.ReceivedAt = now;
            }
        }

        private void PrunePositions()
        {
            var gone = new List<string>();
            foreach (var id in Positions.Keys) if (!State.Players.ContainsKey(id)) gone.Add(id);
            foreach (var id in gone) Positions.Remove(id);
        }

        public double WorldMax => StreetLayout.WorldWidth(Seed?.Street, State?.Lots.Count ?? 12);

        // ---------- lobby ----------
        public void StartSolo(string name, string city = "istanbul") => Socket.Emit("startSolo", new JObject { ["name"] = name, ["city"] = city });
        public void CreateRoom(string name, string pin, string city = "istanbul") => Socket.Emit("createRoom", new JObject { ["name"] = name, ["pin"] = pin, ["city"] = city, ["listed"] = false });
        public void JoinRoom(string roomId, string pin, string name) => Socket.Emit("joinRoom", new JObject { ["roomId"] = roomId, ["pin"] = pin, ["name"] = name });
        public void Resume(string roomId, string token) => Socket.Emit("resume", new JObject { ["roomId"] = roomId, ["token"] = token });
        public void ResetRoom() { Join = null; State = null; Positions.Clear(); Rebuild(); }

        // ---------- street ----------
        public void Move(double x, int dir) => Socket.Emit("move", new JObject { ["x"] = Math.Round(x), ["dir"] = dir < 0 ? -1 : 1 });
        public void Click(string cid, string pid = null) => Socket.Emit("click", new JObject { ["cid"] = cid, ["pid"] = pid });
        public void Buy(string cid, string pid = null) => Socket.Emit("buy", new JObject { ["cid"] = cid, ["pid"] = pid });
        public void Work(string cid) => Socket.Emit("work", new JObject { ["cid"] = cid });
        public void Invest(string cid, int amount) => Socket.Emit("invest", new JObject { ["cid"] = cid, ["amount"] = amount });
        public void Withdraw(string cid) => Socket.Emit("withdraw", new JObject { ["cid"] = cid });
        public void Found(int lotId, string workspace, string name, int templateIdx) =>
            Socket.Emit("found", new JObject { ["lotId"] = lotId, ["workspace"] = workspace, ["name"] = name, ["templateIdx"] = templateIdx, ["ownership"] = "rent" });
        public void SetSpeed(double speed) => Socket.Emit("setSpeed", new JObject { ["speed"] = speed });
        public void Emoji(string e) => Socket.Emit("emoji", new JObject { ["e"] = e });

        // ---------- queries ----------
        public Company MyCompanyAt(Lot lot)
        {
            if (lot == null || State == null || MyId == null) return null;
            foreach (var cid in lot.CompanyIds)
                if (State.Companies.TryGetValue(cid, out var c) && (c.Founders.Contains(MyId) || c.Employees.Contains(MyId))) return c;
            return null;
        }

        public Company FirstCompanyAt(Lot lot)
        {
            if (lot == null || State == null) return null;
            foreach (var cid in lot.CompanyIds) if (State.Companies.TryGetValue(cid, out var c)) return c;
            return null;
        }

        public void Dispose() => Socket.Dispose();
    }
}
