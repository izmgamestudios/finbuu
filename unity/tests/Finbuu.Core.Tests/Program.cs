// unity/tests/Finbuu.Core.Tests/Program.cs
// End-to-end check of the Unity Core layer against a running Finbuu server:
//   dotnet run --project unity/tests/Finbuu.Core.Tests -- http://localhost:3000
// Exercises: Engine.IO handshake, seed, startSolo -> joined -> state, street layout, acks, found + click economy, posBatch from a 2nd client, packet codec.
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Finbuu.Core.Model;
using Finbuu.Core.Net;
using Newtonsoft.Json.Linq;

internal static class Program
{
    private static int _fail;

    private static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  PASS " : "  FAIL ") + what);
        if (!ok) _fail++;
    }

    private static async Task<bool> Until(Func<bool> cond, int ms = 5000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < end) { if (cond()) return true; await Task.Delay(25); }
        return cond();
    }

    private static async Task<int> Main(string[] args)
    {
        var url = args.Length > 0 ? args[0] : "http://localhost:3000";
        Console.WriteLine("Codec");
        CodecTests();

        // All callbacks run on one pump thread, like Unity's main thread.
        var queue = new BlockingCollection<Action>();
        var pump = new Thread(() => { foreach (var a in queue.GetConsumingEnumerable()) a(); }) { IsBackground = true };
        pump.Start();
        void Dispatch(Action a) => queue.Add(a);

        Console.WriteLine("Session A (" + url + ")");
        var a = new GameSession(new SocketIoClient(Dispatch));
        string lastToast = null;
        a.Toast += k => lastToast = k;
        a.Socket.Error += e => Console.WriteLine("  socket error: " + e.Message);
        await a.Socket.ConnectAsync(url);
        Check(await Until(() => a.Socket.IsConnected), "socket.io namespace connected (sid " + a.MyId + ")");
        Check(await Until(() => a.Seed != null), "seed received");
        Check(a.Seed?.Street?.Start.Any(s => s.Id == "home") == true, "seed.street has the home building");
        Check(a.Seed?.Templates.Count > 0, "seed.templates parsed (" + a.Seed?.Templates.Count + ")");

        var t0 = await a.Socket.EmitWithAckAsync("latency");
        Check(t0 != null && t0.Type == JTokenType.Integer, "ack round trip (latency -> server time)");

        a.CreateRoom("UnityA", "1234");
        Check(await Until(() => a.Join != null), "joined room " + a.Join?.RoomId + " (mode " + a.Join?.Mode + ")");
        Check(await Until(() => a.Me != null), "state contains me");
        Check(a.State?.Lots.Count == 12, "12 lots in state");
        Check(a.Buildings.Count >= 12 + 3, "layout built " + a.Buildings.Count + " buildings");
        var lot0 = a.Buildings.First(b => b.Kind == "lot");
        Check(Math.Abs(lot0.X - a.Seed.Street.LotsX) < 0.01, "first lot at seed.street.lotsX (" + lot0.X + ")");
        Check(a.Buildings.Zip(a.Buildings.Skip(1), (p, n) => p.X + p.W <= n.X + 0.01).All(x => x), "buildings do not overlap");
        Check(a.WorldMax > lot0.X, "world width " + a.WorldMax);

        // economy loop: found a company on a free shop lot, then sell (click) and watch the cash grow
        var free = a.State.Lots.First(l => l.Type == "shop" && l.CompanyIds.Count == 0);
        var coinsBefore = a.Me.Coins;
        a.Found(free.Id, "shop", "Unity Kafe", 0);
        Check(await Until(() => a.State.Lots[free.Id].CompanyIds.Count == 1), "found: company on lot " + free.Id + (lastToast != null ? " (toast " + lastToast + ")" : ""));
        var cid = a.State.Lots[free.Id].CompanyIds.FirstOrDefault();
        var mine = cid != null ? a.State.Companies[cid] : null;
        Check(mine != null && mine.Founders.Contains(a.MyId), "I am the founder");
        Check(a.Me.Coins < coinsBefore, "deposit paid (" + coinsBefore + " -> " + a.Me.Coins + ")");
        // count sales, not cash: a day tick (rent, salaries) can land between snapshots and lower the cash
        var salesBefore = mine?.Sales ?? 0;
        for (var i = 0; i < 3; i++) { a.Click(cid); await Task.Delay(150); }
        Check(await Until(() => a.State.Companies[cid].Sales >= salesBefore + 3), "click sells: sales " + salesBefore + " -> " + a.State.Companies[cid].Sales);
        var loc = new Locale();
        loc.Load("tr", System.IO.File.ReadAllText(System.IO.Path.Combine(FindRepo(), "public/locales/tr.json")));
        var npc = a.State.Companies.Values.First(c => c.IsNpc);
        Check(loc.CompanyName(npc) != npc.NameKey, "locale resolves NPC name: " + loc.CompanyName(npc));
        var log = a.State.Log.FirstOrDefault(l => l.Params != null && l.Params.Count > 0);
        Check(log != null && !loc.T(log.Key, log.Params).Contains("{{"), "log line interpolated: " + (log != null ? loc.T(log.Key, log.Params) : "-"));

        Console.WriteLine("Session B joins A's room");
        var b = new GameSession(new SocketIoClient(Dispatch));
        await b.Socket.ConnectAsync(url);
        await Until(() => b.Socket.IsConnected && b.Seed != null);
        b.JoinRoom(a.Join.RoomId, "1234", "UnityB");
        Check(await Until(() => b.Me != null), "B joined with pin");
        Check(await Until(() => a.State.Players.Count == 2), "A sees 2 players");
        var target = a.Me.X + 120;
        for (var i = 0; i < 6; i++) { a.Move(a.Me.X + 20 * (i + 1), 1); await Task.Delay(70); }
        Check(await Until(() => b.Positions.TryGetValue(a.MyId, out var p) && p.X > a.Me.X), "B receives A's posBatch (x " + (b.Positions.TryGetValue(a.MyId, out var pp) ? pp.X : -1) + ")");
        Console.WriteLine("Session B drops and resumes with its token");
        var room = b.Join.RoomId; var token = b.Join.Token;
        b.Socket.Close();
        Check(await Until(() => a.State.Players.Count == 1), "A sees B leave");
        b.ResetRoom();
        await b.Socket.ConnectAsync(url);
        Check(await Until(() => b.Socket.IsConnected), "B reconnected (new sid " + b.MyId + ")");
        b.Resume(room, token);
        Check(await Until(() => b.Join != null && b.Join.Resumed), "B resumed into room " + b.Join?.RoomId);
        Check(await Until(() => b.Me != null && b.Me.Name == "UnityB"), "B keeps its player record after resume");

        var disconnected = false;
        a.Socket.Disconnected += _ => disconnected = true;
        a.Socket.Close();
        Check(await Until(() => disconnected), "clean close raises Disconnected");
        b.Dispose();
        queue.CompleteAdding();

        Console.WriteLine(_fail == 0 ? "ALL PASSED" : _fail + " FAILED");
        return _fail == 0 ? 0 : 1;
    }

    private static string FindRepo()
    {
        var d = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "server.js"))) d = d.Parent;
        return d?.FullName ?? ".";
    }

    private static void CodecTests()
    {
        var open = SocketIoPacket.Parse("0{\"sid\":\"abc\",\"pingInterval\":25000,\"pingTimeout\":20000}");
        Check(open.Engine == EngineType.Open && open.Data.Value<int>("pingInterval") == 25000, "parse engine open");
        var ev = SocketIoPacket.Parse("42[\"toast\",\"toast.full\"]");
        Check(ev.EventName == "toast" && (string)ev.FirstArg == "toast.full", "parse event");
        var ack = SocketIoPacket.Parse("4317[{\"ok\":true}]");
        Check(ack.Socket == SocketType.Ack && ack.AckId == 17 && ack.FirstArg.Value<bool>("ok"), "parse ack with id");
        var ns = SocketIoPacket.Parse("42/admin,5[\"x\",1]");
        Check(ns.Namespace == "/admin" && ns.AckId == 5 && ns.EventName == "x", "parse namespaced event with ack");
        Check(SocketIoPacket.EncodeEvent("move", new JObject { ["x"] = 10 }, null) == "42[\"move\",{\"x\":10}]", "encode event");
        Check(SocketIoPacket.EncodeEvent("latency", null, 3) == "423[\"latency\"]", "encode argless event with ack");
        Check(SocketIoClient.BuildEndpoint("https://finbuu.example/").ToString() == "wss://finbuu.example/socket.io/?EIO=4&transport=websocket", "endpoint https -> wss");
        Check(StreetLayout.FloorsFor(100) == 1 && StreetLayout.FloorsFor(500) == 2 && StreetLayout.FloorsFor(1e9) == StreetLayout.MaxFloors, "floorsFor matches world.js");
    }
}
