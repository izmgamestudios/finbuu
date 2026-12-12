// unity/FinbuuClient/Assets/Finbuu/Runtime/Characters.cs
// Side-view avatars built from primitives (same outfit palette as the web client), the local player controller
// (client-predicted, sends 'move' at most every 100 ms like app.js) and interpolated remote players.
using System.Collections.Generic;
using System.Linq;
using Finbuu.Core.Model;
using TMPro;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Finbuu.Runtime
{
    public sealed class CharacterView : MonoBehaviour
    {
        private Transform _rig, _legL, _legR;
        private TextMeshPro _name;
        private float _phase;
        public int Dir { get; private set; } = 1;

        public static CharacterView Create(Transform parent, string id, int avatar, string displayName, bool isMe)
        {
            var go = new GameObject("P:" + id);
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<CharacterView>();
            v.Build(Palette.LookFor(avatar), displayName, isMe);
            return v;
        }

        private void Build(Palette.Look look, string displayName, bool isMe)
        {
            var order = isMe ? 40 : 30;
            _rig = new GameObject("Rig").transform;
            _rig.SetParent(transform, false);
            _legL = SpriteFactory.Rect(_rig, "LegL", look.Pants, new Vector2(-0.05f, 0), new Vector2(0.07f, 0.22f), order).transform;
            _legR = SpriteFactory.Rect(_rig, "LegR", look.Pants, new Vector2(0.05f, 0), new Vector2(0.07f, 0.22f), order).transform;
            SpriteFactory.Rect(_rig, "Torso", look.Shirt, new Vector2(0, 0.2f), new Vector2(0.22f, 0.26f), order + 1);
            SpriteFactory.Dot(_rig, "Head", look.Skin, new Vector2(0, 0.56f), 0.2f, order + 2);
            SpriteFactory.Rect(_rig, "Hair", look.Hair, new Vector2(-0.01f, 0.6f), new Vector2(0.2f, 0.07f), order + 3);
            SpriteFactory.Dot(_rig, "Eye", new Color(0.12f, 0.12f, 0.14f), new Vector2(0.05f, 0.57f), 0.03f, order + 4);
            if (isMe) SpriteFactory.Dot(transform, "MeMarker", new Color(0.31f, 0.56f, 0.97f), new Vector2(0, 0.98f), 0.09f, order + 5);
            _name = Fonts.WorldLabel(transform, "Name", displayName, 0.6f, isMe ? new Color(0.20f, 0.40f, 0.85f) : new Color(0.2f, 0.2f, 0.25f), new Vector2(0, 0.82f), order + 5);
        }

        public void SetName(string n) { if (_name.text != n) _name.text = n; }

        public void Pose(float x, int dir, bool moving)
        {
            transform.localPosition = new Vector3(x, WorldScale.FeetY, 0);
            if (dir != 0) Dir = dir;
            _rig.localScale = new Vector3(Dir, 1, 1);
            if (moving) _phase += Time.deltaTime * 16f; else _phase = 0;
            var swing = Mathf.Sin(_phase) * 0.04f;
            _legL.localPosition = new Vector3(-0.05f + swing, 0, 0);
            _legR.localPosition = new Vector3(0.05f - swing, 0, 0);
            _rig.localPosition = new Vector3(0, moving ? Mathf.Abs(Mathf.Sin(_phase)) * 0.02f : 0, 0);
        }
    }

    public sealed class PlayerController : MonoBehaviour
    {
        public const float SpeedPx = 170f, RunMult = 1.75f, SendInterval = 0.1f;
        public float AxisFromUi;          // -1/0/1 from on-screen buttons (mobile)
        public bool Locked;               // lobby / modal open

        private GameSession _session;
        private CharacterView _view;
        private double _xPx;
        private int _dir = 1;
        private float _sendTimer;
        private double _lastSentX = double.NaN;
        private string _boundId;

        public double XPx => _xPx;
        public CharacterView View => _view;

        public void Init(GameSession session) { _session = session; }

        public void OnState()
        {
            var me = _session.Me;
            if (me == null) return;
            if (_boundId != me.Id || _view == null)
            {
                if (_view != null) Destroy(_view.gameObject);
                _boundId = me.Id;
                _xPx = me.X; _dir = me.Dir == 0 ? 1 : me.Dir;
                _view = CharacterView.Create(transform, me.Id, me.Avatar, me.Name, true);
            }
            // server clamps/teleports (bus, taxi, travel): accept big corrections, ignore our own echo
            if (System.Math.Abs(me.X - _xPx) > 400) _xPx = me.X;
            _view.SetName(me.Name);
        }

        public void Clear()
        {
            if (_view != null) Destroy(_view.gameObject);
            _view = null; _boundId = null; _lastSentX = double.NaN;
        }

        private void Update()
        {
            if (_view == null || _session == null || !_session.InRoom) return;
            var axis = Locked ? 0f : ReadAxis();
            var run = !Locked && ReadRun();
            var moving = Mathf.Abs(axis) > 0.01f;
            if (moving)
            {
                _dir = axis > 0 ? 1 : -1;
                _xPx += axis * SpeedPx * (run ? RunMult : 1f) * Time.deltaTime;
                _xPx = System.Math.Max(0, System.Math.Min(_session.WorldMax, _xPx));
            }
            _view.Pose(WorldScale.X(_xPx), _dir, moving);

            _sendTimer += Time.deltaTime;
            if (_sendTimer >= SendInterval && System.Math.Abs(_xPx - _lastSentX) >= 1)
            {
                _sendTimer = 0;
                _lastSentX = _xPx;
                _session.Move(_xPx, _dir);
            }
        }

        private float ReadAxis()
        {
            var a = AxisFromUi;
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) a -= 1;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) a += 1;
            }
            var g = Gamepad.current;
            if (g != null && Mathf.Abs(g.leftStick.x.ReadValue()) > 0.25f) a += g.leftStick.x.ReadValue();
#else
            a += Input.GetAxisRaw("Horizontal");
#endif
            return Mathf.Clamp(a, -1f, 1f);
        }

        private static bool ReadRun()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
#else
            return Input.GetKey(KeyCode.LeftShift);
#endif
        }
    }

    public sealed class RemotePlayers : MonoBehaviour
    {
        private readonly Dictionary<string, CharacterView> _views = new Dictionary<string, CharacterView>();
        private readonly Dictionary<string, float> _x = new Dictionary<string, float>();
        private GameSession _session;

        public void Init(GameSession session) { _session = session; }

        public void OnState()
        {
            var s = _session.State;
            if (s == null) { Clear(); return; }
            foreach (var p in s.Players.Values)
            {
                if (p.Id == _session.MyId || p.Loc != null) continue;   // inside a building: not on the street
                if (!_views.TryGetValue(p.Id, out var v))
                {
                    v = _views[p.Id] = CharacterView.Create(transform, p.Id, p.Avatar, p.Name, false);
                    _x[p.Id] = WorldScale.X(p.X);
                }
                v.SetName(p.Afk ? p.Name + " 💤" : p.Name);
            }
            foreach (var id in _views.Keys.Where(id => !s.Players.TryGetValue(id, out var p) || p.Loc != null || id == _session.MyId).ToList())
            {
                Destroy(_views[id].gameObject);
                _views.Remove(id); _x.Remove(id);
            }
        }

        public void Clear()
        {
            foreach (var v in _views.Values) if (v != null) Destroy(v.gameObject);
            _views.Clear(); _x.Clear();
        }

        // Smoothly chase the latest known x (posBatch is 10 Hz, state is 1.25-5 Hz)
        private void Update()
        {
            if (_session?.State == null) return;
            foreach (var kv in _views)
            {
                var id = kv.Key;
                double targetPx;
                int dir;
                if (_session.Positions.TryGetValue(id, out var pos)) { targetPx = pos.X; dir = pos.Dir; }
                else if (_session.State.Players.TryGetValue(id, out var p)) { targetPx = p.X; dir = p.Dir; }
                else continue;
                var target = WorldScale.X(targetPx);
                var cur = _x[id];
                var step = WorldScale.Len(PlayerController.SpeedPx * PlayerController.RunMult * 1.3f) * Time.deltaTime;
                var next = Mathf.Abs(target - cur) > 6f ? target : Mathf.MoveTowards(cur, target, step);
                _x[id] = next;
                kv.Value.Pose(next, dir, Mathf.Abs(target - next) > 0.01f);
            }
        }
    }

    public sealed class CameraRig : MonoBehaviour
    {
        public Transform Target;
        public float WorldWidth = 66f;
        private Camera _cam;

        public static CameraRig Setup()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            cam.orthographic = true;
            cam.orthographicSize = (float)(StreetLayout.WorldH / WorldScale.PxPerUnit / 2);   // the full 540 px street height fits the screen
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.80f, 0.90f, 0.98f);
            cam.transform.position = new Vector3(0, WorldScale.Y(StreetLayout.WorldH / 2), -10);
            if (!cam.TryGetComponent<CameraRig>(out var rig)) rig = cam.gameObject.AddComponent<CameraRig>();   // no '??' on UnityEngine.Object (fake-null)
            rig._cam = cam;
            return rig;
        }

        private void LateUpdate()
        {
            if (Target == null || _cam == null) return;
            var half = _cam.orthographicSize * _cam.aspect;
            var x = Mathf.Lerp(transform.position.x, Target.position.x, 1 - Mathf.Exp(-6f * DeltaTimeSafe()));
            x = WorldWidth > half * 2 ? Mathf.Clamp(x, half, WorldWidth - half) : WorldWidth / 2;
            transform.position = new Vector3(x, transform.position.y, transform.position.z);
        }

        private static float DeltaTimeSafe() =>Mathf.Min(Time.deltaTime, 0.1f);
    }
}
