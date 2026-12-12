// unity/FinbuuClient/Assets/Finbuu/Runtime/FinbuuGame.cs
// Composition root. Boots automatically in any scene (no scene/prefab authoring needed), connects to the existing
// Node/socket.io server, and wires session -> views. The server remains the single source of truth for the economy.
using System;
using System.Collections;
using Finbuu.Core.Model;
using Finbuu.Core.Net;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Finbuu.Runtime
{
    public sealed class FinbuuGame : MonoBehaviour
    {
        private const string PrefServer = "finbuu.server", PrefName = "finbuu.name", PrefRoom = "finbuu.room", PrefToken = "finbuu.token";
        public const string DefaultServer = "http://localhost:3000";

        private MainThreadDispatcher _dispatcher;
        private GameSession _session;
        private readonly Locale _locale = new Locale();
        private Hud _hud;
        private StreetView _street;
        private PlayerController _player;
        private RemotePlayers _remotes;
        private CameraRig _camera;
        private string _serverUrl;
        private bool _leaving, _connecting;
        private float _retryDelay = 1f;
        private Action _pendingAction;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindAnyObjectByType<FinbuuGame>() != null) return;
            var go = new GameObject("Finbuu");
            DontDestroyOnLoad(go);
            go.AddComponent<FinbuuGame>();
        }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            _serverUrl = PlayerPrefs.GetString(PrefServer, DefaultServer);
            _dispatcher = gameObject.AddComponent<MainThreadDispatcher>();
            _session = new GameSession(new SocketIoClient(_dispatcher.Enqueue)) { Clock = () => Time.realtimeSinceStartup };

            _camera = CameraRig.Setup();
            _street = new GameObject("Street").AddComponent<StreetView>();
            _street.Init(_session, _locale);
            _remotes = new GameObject("RemotePlayers").AddComponent<RemotePlayers>();
            _remotes.Init(_session);
            _player = new GameObject("LocalPlayer").AddComponent<PlayerController>();
            _player.Init(_session);
            _hud = Hud.Create(_serverUrl, PlayerPrefs.GetString(PrefName, ""));

            Wire();
            StartCoroutine(LoadLocaleThenConnect());
        }

        private string Lang => Application.systemLanguage == SystemLanguage.Turkish ? "tr" : "en";
        private string L(string tr, string en) => _locale.Lang == "en" ? en : tr;

        // ---------- wiring ----------
        private void Wire()
        {
            var s = _session;
            s.Socket.Connected += OnConnected;
            s.Socket.Disconnected += OnDisconnected;
            s.Socket.Error += e => Debug.LogWarning("[Finbuu] " + e.Message);
            s.SeedChanged += () => _street.Refresh();
            s.Joined += OnJoined;
            s.StateChanged += OnState;
            s.Toast += key =>
            {
                _hud.Toast(_locale.T(key));
                if (key == "toast.resumeFailed" || key == "toast.alreadyOnline") { ClearSavedRoom(); _hud.ShowLobby(true); }
            };
            s.Notice += OnNotice;

            _hud.SoloRequested += name => WhenConnected(() => { SaveName(name); s.StartSolo(name); });
            _hud.CreateRoomRequested += (name, pin) =>
            {
                if (pin.Length < 4) { _hud.Toast(L("PIN 4-6 haneli olmalı.", "PIN must be 4-6 digits.")); return; }
                WhenConnected(() => { SaveName(name); s.CreateRoom(name, pin); });
            };
            _hud.JoinRequested += (name, room, pin) => WhenConnected(() => { SaveName(name); s.JoinRoom(room, pin, name); });
            _hud.ServerChanged += url =>
            {
                if (string.IsNullOrEmpty(url) || url == _serverUrl) return;
                _serverUrl = url; PlayerPrefs.SetString(PrefServer, url); PlayerPrefs.Save();
                ClearSavedRoom();
                Reconnect(0f);
            };
            _hud.ActionPressed += () => _pendingAction?.Invoke();
            _hud.LeaveRequested += Leave;
        }

        private IEnumerator LoadLocaleThenConnect()
        {
            // texts are served by the same Node server (public/locales), so web and Unity never drift apart
            using (var req = UnityWebRequest.Get(_serverUrl.TrimEnd('/') + "/locales/" + Lang + ".json"))
            {
                req.timeout = 8;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success) _locale.Load(Lang, req.downloadHandler.text);
                else { _locale.Load(Lang, null); Debug.LogWarning("[Finbuu] locale fetch failed: " + req.error); }
            }
            Reconnect(0f);
        }

        private void WhenConnected(Action a)
        {
            if (_session.Socket.IsConnected) a();
            else { _hud.Toast(L("Sunucuya bağlanılıyor…", "Connecting to server…")); Reconnect(0f); }
        }

        // ---------- connection lifecycle ----------
        private void Reconnect(float delay)
        {
            if (_connecting) return;
            StartCoroutine(ConnectAfter(delay));
        }

        private IEnumerator ConnectAfter(float delay)
        {
            _connecting = true;
            if (delay > 0) yield return new WaitForSecondsRealtime(delay);
            _hud.SetStatus(L("Bağlanıyor: ", "Connecting: ") + _serverUrl);
            var task = _session.Socket.ConnectAsync(_serverUrl);
            while (!task.IsCompleted) yield return null;
            _connecting = false;
            if (task.IsFaulted)
            {
                _hud.SetStatus(L("Sunucuya ulaşılamadı, tekrar denenecek…", "Server unreachable, retrying…"));
                var next = _retryDelay;
                _retryDelay = Mathf.Min(10f, _retryDelay * 2f);
                Reconnect(next);
            }
        }

        private void OnConnected()
        {
            _retryDelay = 1f;
            _hud.SetStatus("");
            var room = PlayerPrefs.GetString(PrefRoom, ""); var token = PlayerPrefs.GetString(PrefToken, "");
            if (!string.IsNullOrEmpty(room) && !string.IsNullOrEmpty(token)) _session.Resume(room, token);   // seamless rejoin after a drop
        }

        private void OnDisconnected(string reason)
        {
            _session.ResetRoom();
            _player.Clear(); _remotes.Clear();
            _street.Refresh();
            if (_leaving) { _leaving = false; _hud.ShowLobby(true); Reconnect(0f); return; }
            _hud.SetStatus(L("Bağlantı koptu (", "Disconnected (") + reason + L("), yeniden bağlanılıyor…", "), reconnecting…"));
            Reconnect(_retryDelay);
        }

        private void Leave()
        {
            ClearSavedRoom();
            _leaving = true;
            _session.Socket.Close("left");   // the server parks the player; a fresh socket returns to the lobby
        }

        private void OnJoined()
        {
            var j = _session.Join;
            PlayerPrefs.SetString(PrefRoom, j.RoomId); PlayerPrefs.SetString(PrefToken, j.Token ?? ""); PlayerPrefs.Save();
            _hud.ShowLobby(false);
            if (j.Resumed) _hud.Toast(L("Oyuna kaldığın yerden devam ediyorsun.", "Welcome back, resumed your game."));
            else if (j.Mode != "solo" && !string.IsNullOrEmpty(j.Pin)) _hud.Toast(L($"Oda {j.RoomId} · PIN {j.Pin} — arkadaşlarınla paylaş", $"Room {j.RoomId} · PIN {j.Pin} — share it with friends"), 8f);
        }

        private void SaveName(string name) { PlayerPrefs.SetString(PrefName, name ?? ""); PlayerPrefs.Save(); }
        private static void ClearSavedRoom() { PlayerPrefs.DeleteKey(PrefRoom); PlayerPrefs.DeleteKey(PrefToken); PlayerPrefs.Save(); }

        // ---------- state -> views ----------
        private void OnState()
        {
            _street.Refresh();
            _player.OnState();
            _remotes.OnState();
            _camera.WorldWidth = WorldScale.Len(_session.WorldMax);
            if (_player.View != null) _camera.Target = _player.View.transform;
            if (_hud.LobbyVisible && _session.InRoom) _hud.ShowLobby(false);
        }

        private void OnNotice(string evt, JToken d)
        {
            var rate = _session.Seed?.Economy?.Rate ?? 1;
            string M(string field) => Money.Format(d?.Value<double?>(field) ?? 0, _locale.Lang, rate);
            switch (evt)
            {
                case "levelUp": _hud.Toast(L($"⭐ Seviye {d?.Value<int>("level")}! +{M("coins")}", $"⭐ Level {d?.Value<int>("level")}! +{M("coins")}")); break;
                case "questDone": _hud.Toast(L($"🎯 Görev tamam: +{M("coins")} · +{d?.Value<int>("xp")} XP", $"🎯 Quest done: +{M("coins")} · +{d?.Value<int>("xp")} XP")); break;
                case "badge": _hud.Toast("🏅 " + _locale.T("badge.unlocked") + ": " + _locale.T("badge." + d?.Value<string>("id"))); break;
                case "chest": _hud.Toast(L($"🎁 Günlük sandık: +{M("coins")}", $"🎁 Daily chest: +{M("coins")}")); break;
                case "streak": _hud.Toast(L($"🔥 {d?.Value<int>("n")} günlük seri: +{M("coins")}", $"🔥 {d?.Value<int>("n")}-day streak: +{M("coins")}")); break;
                case "announce": _hud.Toast("📢 " + d, 6f); break;
                default: _hud.Toast(evt); break;
            }
        }

        // ---------- per-frame: HUD + context action ----------
        private void Update()
        {
            _player.AxisFromUi = (_hud.Right.Held ? 1 : 0) - (_hud.Left.Held ? 1 : 0);
            _player.Locked = _hud.LobbyVisible;
            if (!_session.InRoom) { _pendingAction = null; return; }

            var me = _session.Me;
            if (me != null)
            {
                var cal = _session.State.Calendar;
                var day = cal == null ? L("Gün 0", "Day 0") : _locale.T("ui.day", new JObject { ["day"] = cal.Day, ["year"] = cal.Year, ["quarter"] = cal.Quarter, ["month"] = cal.Month });
                _hud.SetTopBar("💰 " + Money.Format(me.Coins, _locale.Lang, _session.Seed?.Economy?.Rate ?? 1),
                    "⭐ " + _locale.T("ui.level") + " " + me.Stats.Level, day,
                    _session.Join.Mode == "solo" ? "🧍 Solo" : $"👥 {_session.Join.RoomId} · {_session.State.Players.Count}");
            }
            UpdateContextAction();
            if (!_hud.TypingInLobby && ActionKeyDown()) _pendingAction?.Invoke();
        }

        private void UpdateContextAction()
        {
            var b = StreetLayout.At(_session.Buildings, _player.XPx);
            var rate = _session.Seed?.Economy?.Rate ?? 1;
            _pendingAction = null;
            if (b == null) { _hud.SetAction(null, L("A/D ya da ◀ ▶ ile yürü", "Walk with A/D or ◀ ▶")); return; }
            if (b.Kind != "lot")
            {
                _hud.SetAction(null, L("Bu bina şimdilik web istemcisinde. Unity'ye sonraki sprintlerde gelecek.", "This building lives in the web client for now; coming to Unity in a later sprint."));
                return;
            }
            var lot = b.Lot;
            var mine = _session.MyCompanyAt(lot);
            if (mine != null)
            {
                var isFounder = mine.Founders.Contains(_session.MyId);
                _pendingAction = () => _session.Click(mine.Id);
                _hud.SetAction(L("💰 Satış yap", "💰 Make a sale"), $"{_locale.CompanyName(mine)} · {L("kasa", "cash")} {Money.Format(mine.Cash, _locale.Lang, rate)} · {(isFounder ? _locale.T("role.founder") : _locale.T("role.employee"))}");
                return;
            }
            var other = _session.FirstCompanyAt(lot);
            if (other != null)
            {
                _pendingAction = () => _session.Work(other.Id);
                _hud.SetAction(L("🧑‍💼 İşe gir", "🧑‍💼 Apply for a job"), $"{_locale.CompanyName(other)} · {_locale.T("ws." + other.Workspace)}");
                return;
            }
            var tpl = _session.Seed?.Templates.Count > 0 ? _session.Seed.Templates[0] : null;
            var name = (_session.Me?.Name ?? "Finbuu") + (tpl != null ? " " + _locale.T(tpl.Key) : "");
            _pendingAction = () => _session.Found(lot.Id, lot.Type, name.Length > 40 ? name.Substring(0, 40) : name, 0);
            _hud.SetAction(L("🏪 Şirket kur", "🏪 Found a company"), $"{_locale.T("ws." + lot.Type)} · {lot.Size} m² · {L("kira", "rent")} {Money.Format(lot.Rent, _locale.Lang, rate)}");
        }

        // E / W / ↑ like the web client. Not Enter/Space: those also "submit" the last clicked uGUI button (double action).
        private static bool ActionKeyDown()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            return k != null && (k.eKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow);
#endif
        }

        private void OnDestroy() => _session?.Dispose();
    }
}
