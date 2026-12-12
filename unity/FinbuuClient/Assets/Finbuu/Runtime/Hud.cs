// unity/FinbuuClient/Assets/Finbuu/Runtime/Hud.cs
// uGUI screen-space UI built from code (no prefabs to keep merges trivial): lobby, top bar, context action,
// on-screen walk buttons for touch, toasts. Text via TextMeshPro. Reference resolution 1920x1080, match 0.5.
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace Finbuu.Runtime
{
    public sealed class Hud : MonoBehaviour
    {
        public event Action<string> SoloRequested;                    // name
        public event Action<string, string> CreateRoomRequested;      // name, pin
        public event Action<string, string, string> JoinRequested;    // name, room, pin
        public event Action<string> ServerChanged;                    // url
        public event Action ActionPressed;
        public event Action LeaveRequested;

        public static readonly Color Ink = new Color(0.14f, 0.16f, 0.22f);
        public static readonly Color Accent = new Color(0.31f, 0.56f, 0.97f);
        public static readonly Color Panel = new Color(1f, 1f, 1f, 0.92f);

        private RectTransform _root, _lobby, _topBar, _toasts;
        private TextMeshProUGUI _coins, _day, _level, _room, _status, _hint;
        private TMP_InputField _name, _roomCode, _pin, _server;
        private Button _action;
        private TextMeshProUGUI _actionLabel;
        private readonly List<(GameObject go, float until)> _toastItems = new List<(GameObject, float)>();

        public HoldButton Left { get; private set; }
        public HoldButton Right { get; private set; }

        public static Hud Create(string serverUrl, string playerName)
        {
            EnsureEventSystem();
            var go = new GameObject("HUD");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            var hud = go.AddComponent<Hud>();
            hud.Build(serverUrl, playerName);
            return hud;
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        private void Build(string serverUrl, string playerName)
        {
            _root = (RectTransform)transform;

            // ---- top bar (in-game) ----
            _topBar = Box(_root, "TopBar", Panel, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, 0), new Vector2(0, 96));
            var row = _topBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(32, 32, 12, 12); row.spacing = 40; row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true; row.childControlHeight = true; row.childForceExpandWidth = false; row.childForceExpandHeight = true;
            _coins = Label(_topBar, "Coins", "", 40, Ink, TextAlignmentOptions.Left, true);
            _level = Label(_topBar, "Level", "", 34, Ink, TextAlignmentOptions.Left, true);
            _day = Label(_topBar, "Day", "", 30, new Color(0.35f, 0.38f, 0.45f), TextAlignmentOptions.Left, true);
            _room = Label(_topBar, "Room", "", 30, Accent, TextAlignmentOptions.Left, true);
            var leave = MakeButton(_topBar, "Leave", "⟵", new Color(0.9f, 0.92f, 0.95f), Ink, () => LeaveRequested?.Invoke());
            leave.gameObject.AddComponent<LayoutElement>().preferredWidth = 96;

            _status = Label(_root, "Status", "", 26, new Color(0.75f, 0.25f, 0.25f), TextAlignmentOptions.TopRight, false);
            Place(_status.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -110), new Vector2(700, 40));

            // ---- context action (bottom right) + hint ----
            _action = MakeButton(_root, "Action", "", Accent, Color.white, () => ActionPressed?.Invoke());
            Place((RectTransform)_action.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 40), new Vector2(520, 140));
            _actionLabel = _action.GetComponentInChildren<TextMeshProUGUI>();
            _actionLabel.fontSize = 40;
            _hint = Label(_root, "Hint", "", 28, Ink, TextAlignmentOptions.BottomRight, false);
            Place(_hint.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 190), new Vector2(900, 80));

            // ---- touch walk buttons (bottom left) ----
            Left = Hold(_root, "WalkLeft", "◀", new Vector2(40, 40));
            Right = Hold(_root, "WalkRight", "▶", new Vector2(240, 40));

            // ---- toasts (top centre) ----
            _toasts = new GameObject("Toasts", typeof(RectTransform)).GetComponent<RectTransform>();
            _toasts.SetParent(_root, false);
            Place(_toasts, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -120), new Vector2(1100, 400));
            var col = _toasts.gameObject.AddComponent<VerticalLayoutGroup>();
            col.spacing = 10; col.childAlignment = TextAnchor.UpperCenter; col.childControlHeight = true; col.childControlWidth = true; col.childForceExpandHeight = false;

            BuildLobby(serverUrl, playerName);
            ShowLobby(true);
        }

        private void BuildLobby(string serverUrl, string playerName)
        {
            _lobby = Box(_root, "Lobby", new Color(1, 1, 1, 0.97f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 860));
            var col = _lobby.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset(48, 48, 40, 40); col.spacing = 18;
            col.childControlWidth = true; col.childControlHeight = true; col.childForceExpandHeight = false; col.childForceExpandWidth = true;

            Fixed(Label(_lobby, "Title", "🏙 Finbuu", 72, Ink, TextAlignmentOptions.Center, false).gameObject, 96);
            Fixed(Label(_lobby, "Sub", "Finance + Business · Unity", 30, new Color(0.4f, 0.43f, 0.5f), TextAlignmentOptions.Center, false).gameObject, 44);
            _name = Input(_lobby, "Name", playerName, "Adın / Your name", 20);
            var solo = MakeButton(_lobby, "Solo", "🧍 Solo", Accent, Color.white, () => SoloRequested?.Invoke(_name.text));
            Fixed(solo.gameObject, 96);

            var joinRow = Row(_lobby, "JoinRow");
            _roomCode = Input(joinRow, "Room", "", "Oda kodu / Room", 12);
            _pin = Input(joinRow, "Pin", "", "PIN", 6);
            _pin.contentType = TMP_InputField.ContentType.IntegerNumber;
            var join = MakeButton(joinRow, "Join", "Katıl", new Color(0.36f, 0.75f, 0.54f), Color.white, () => JoinRequested?.Invoke(_name.text, _roomCode.text.Trim(), _pin.text.Trim()));
            join.gameObject.AddComponent<LayoutElement>().preferredWidth = 200;
            var create = MakeButton(_lobby, "Create", "👥 Oda kur (PIN ile)", new Color(0.95f, 0.72f, 0.29f), Ink, () => CreateRoomRequested?.Invoke(_name.text, _pin.text.Trim()));
            Fixed(create.gameObject, 84);

            Fixed(Label(_lobby, "ServerLabel", "Sunucu / Server", 24, new Color(0.4f, 0.43f, 0.5f), TextAlignmentOptions.Left, false).gameObject, 32);
            _server = Input(_lobby, "Server", serverUrl, "http://localhost:3000", 200);
            _server.onEndEdit.AddListener(v => ServerChanged?.Invoke(v.Trim()));
        }

        // ---------- public API ----------
        public void ShowLobby(bool on)
        {
            _lobby.gameObject.SetActive(on);
            _topBar.gameObject.SetActive(!on);
            _action.gameObject.SetActive(!on && !string.IsNullOrEmpty(_actionLabel.text));
            _hint.gameObject.SetActive(!on);
            Left.gameObject.SetActive(!on && Application.isMobilePlatform);
            Right.gameObject.SetActive(!on && Application.isMobilePlatform);
        }

        public bool LobbyVisible => _lobby.gameObject.activeSelf;
        public bool TypingInLobby => LobbyVisible && (_name.isFocused || _roomCode.isFocused || _pin.isFocused || _server.isFocused);

        public void SetTopBar(string coins, string level, string day, string room)
        {
            if (_coins.text != coins) _coins.text = coins;
            if (_level.text != level) _level.text = level;
            if (_day.text != day) _day.text = day;
            if (_room.text != room) _room.text = room;
        }

        public void SetStatus(string s) { if (_status.text != s) _status.text = s; }

        public void SetAction(string label, string hint)
        {
            var show = !LobbyVisible && !string.IsNullOrEmpty(label);
            if (_actionLabel.text != (label ?? "")) _actionLabel.text = label ?? "";
            if (_action.gameObject.activeSelf != show) _action.gameObject.SetActive(show);
            if (_hint.text != (hint ?? "")) _hint.text = hint ?? "";
        }

        public void Toast(string text, float seconds = 3.5f)
        {
            if (string.IsNullOrEmpty(text)) return;
            var box = Box(_toasts, "Toast", new Color(0.14f, 0.16f, 0.22f, 0.92f), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(1000, 64));
            var t = Label(box, "Text", text, 30, Color.white, TextAlignmentOptions.Center, false);
            Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            t.rectTransform.offsetMin = new Vector2(20, 6); t.rectTransform.offsetMax = new Vector2(-20, -6);
            t.textWrappingMode = TextWrappingModes.Normal;
            box.gameObject.AddComponent<LayoutElement>().preferredHeight = 64;
            _toastItems.Add((box.gameObject, Time.unscaledTime + seconds));
            while (_toastItems.Count > 4) { Destroy(_toastItems[0].go); _toastItems.RemoveAt(0); }
        }

        private void Update()
        {
            for (var i = _toastItems.Count - 1; i >= 0; i--)
                if (Time.unscaledTime > _toastItems[i].until) { Destroy(_toastItems[i].go); _toastItems.RemoveAt(i); }
        }

        // ---------- builders ----------
        private static RectTransform Box(Transform parent, string name, Color color, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            Place(rt, aMin, aMax, pivot, pos, size);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = name == "Lobby";   // the lobby blocks clicks to the world; bars and toasts do not
            return rt;
        }

        private static void Place(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        private static TextMeshProUGUI Label(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions align, bool fit)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = Fonts.Main; t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            // fit: sized by the parent HorizontalLayoutGroup from TMP's preferred width (no ContentSizeFitter: the group controls child size)
            if (fit) go.AddComponent<LayoutElement>().minWidth = 80;
            return t;
        }

        private static void Fixed(GameObject go, float height) => go.AddComponent<LayoutElement>().preferredHeight = height;

        private static RectTransform Row(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 16; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            Fixed(go, 84);
            return (RectTransform)go.transform;
        }

        private static Button MakeButton(Transform parent, string name, string text, Color bg, Color fg, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bg;
            var b = go.GetComponent<Button>();
            b.onClick.AddListener(() => onClick());
            var t = Label(go.transform, "Text", text, 36, fg, TextAlignmentOptions.Center, false);
            Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            return b;
        }

        private static TMP_InputField Input(Transform parent, string name, string value, string placeholder, int maxChars)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.94f, 0.95f, 0.97f);
            Fixed(go, 84);
            var area = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            area.SetParent(go.transform, false);
            Place(area, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            area.offsetMin = new Vector2(20, 8); area.offsetMax = new Vector2(-20, -8);
            var ph = Label(area, "Placeholder", placeholder, 32, new Color(0.55f, 0.58f, 0.64f), TextAlignmentOptions.Left, false);
            var tx = Label(area, "Text", "", 32, Ink, TextAlignmentOptions.Left, false);
            foreach (var t in new[] { ph, tx }) Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var f = go.AddComponent<TMP_InputField>();
            f.textViewport = area; f.textComponent = tx; f.placeholder = ph; f.fontAsset = Fonts.Main;
            f.characterLimit = maxChars;
            f.text = value ?? "";
            return f;
        }

        private static HoldButton Hold(Transform parent, string name, string text, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(1, 1, 1, 0.75f);
            Place((RectTransform)go.transform, Vector2.zero, Vector2.zero, Vector2.zero, pos, new Vector2(180, 180));
            var t = Label(go.transform, "Text", text, 72, Ink, TextAlignmentOptions.Center, false);
            Place(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            return go.AddComponent<HoldButton>();
        }
    }

    // Pressed while a finger/mouse is down on it (walk buttons on touch screens)
    public sealed class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public bool Held { get; private set; }
        public void OnPointerDown(PointerEventData e) => Held = true;
        public void OnPointerUp(PointerEventData e) => Held = false;
        public void OnPointerExit(PointerEventData e) => Held = false;
        private void OnDisable() => Held = false;
    }
}
