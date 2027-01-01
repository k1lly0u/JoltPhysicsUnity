using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// The example menu scene, drawn with IMGUI like <see cref="ExampleHud"/>. It lists every example scene from the
    /// <see cref="ExampleRegistry"/> that is present, grouped, with its title and first sentence. Click one, or pick it
    /// with the arrow keys and press Enter. In an example, Esc or the HUD's Menu button comes back here.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Example Menu")]
    public class ExampleMenu : MonoBehaviour
    {
        /// <summary>Title shown at the top of the menu.</summary>
        public string heading = "Jolt Physics Examples";

        private const float Margin = 24f;
        private const float MaxContentWidth = 1400f;
        private const float MinCardWidth = 380f;
        private const float CardHeight = 66f;
        private const float Gap = 8f;
        private const float MinFooterHeight = 72f;

        private readonly List<ExampleSceneInfo> _scenes = new();
        private readonly List<(string group, int start, int count)> _groups = new();
        private Rect[] _cards = new Rect[0];
        private ExampleRegistry _registry;
        private int _selected;
        private bool _revealSelected;
        private Vector2 _scroll;
        private Vector2 _lastMouse = new(float.NaN, float.NaN);
        private float _viewHeight = 600f;
        private int _columns = 3;
        private float _footerWidth = -1f, _footerHeight;

        private GUIStyle _heading, _sub, _groupTitle, _groupText, _cardTitle, _cardText, _card, _cardHover, _cardSelected, _footer, _footerTitle;

        /// <summary>The menu that is showing, if any.</summary>
        public static ExampleMenu Active { get; private set; }

        /// <summary>The scenes listed, in display order.</summary>
        public IReadOnlyList<ExampleSceneInfo> Scenes => _scenes;

        /// <summary>Index into <see cref="Scenes"/> of the highlighted scene, the one Enter opens.</summary>
        public int Selected => _selected;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Active = null;

        private void OnEnable()
        {
            Active = this;
            Refresh();
        }

        private void OnDisable()
        {
            if (Active == this)
                Active = null;
        }

        /// <summary>Reads the registry again and lists the scenes that can be loaded.</summary>
        public void Refresh()
        {
            _registry = ExampleRegistry.Instance;
            _scenes.Clear();
            _groups.Clear();

            if (_registry)
                _scenes.AddRange(_registry.AvailableScenes());

            for (int i = 0; i < _scenes.Count; i++)
            {
                if (_groups.Count == 0 || _groups[^1].group != _scenes[i].group)
                    _groups.Add((_scenes[i].group, i, 0));

                (string g, int start, int count) = _groups[^1];
                _groups[^1] = (g, start, count + 1);
            }

            _cards = new Rect[_scenes.Count];
            _footerWidth = -1f;
            _selected = Mathf.Clamp(_selected, 0, Mathf.Max(0, _scenes.Count - 1));
        }

        /// <summary>Loads the scene of <paramref name="scene"/> in place of the menu.</summary>
        public AsyncOperation Open(ExampleSceneInfo scene) => ExampleNavigation.Load(scene);

        /// <summary>
        /// Loads the scene at <paramref name="index"/> in <see cref="Scenes"/>. Returns null when the index is out of
        /// range.
        /// </summary>
        public AsyncOperation Open(int index) => index >= 0 && index < _scenes.Count ? Open(_scenes[index]) : null;

        #region Keyboard

        private void Update()
        {
            if (_scenes.Count == 0)
                return;

            int previous = _selected;
            if (ExampleInput.GetKeyDown(KeyCode.RightArrow) || ExampleInput.GetKeyDown(KeyCode.Tab))
                _selected = Mathf.Min(_selected + 1, _scenes.Count - 1);

            if (ExampleInput.GetKeyDown(KeyCode.LeftArrow))
                _selected = Mathf.Max(_selected - 1, 0);

            if (ExampleInput.GetKeyDown(KeyCode.DownArrow))
                _selected = Vertical(_selected, 1, 1);

            if (ExampleInput.GetKeyDown(KeyCode.UpArrow))
                _selected = Vertical(_selected, -1, 1);

            int page = Mathf.Max(1, Mathf.FloorToInt(_viewHeight / (CardHeight + Gap)) - 1);
            if (ExampleInput.GetKeyDown(KeyCode.PageDown))
                _selected = Vertical(_selected, 1, page);

            if (ExampleInput.GetKeyDown(KeyCode.PageUp))
                _selected = Vertical(_selected, -1, page);

            if (ExampleInput.GetKeyDown(KeyCode.Home))
                _selected = 0;

            if (ExampleInput.GetKeyDown(KeyCode.End))
                _selected = _scenes.Count - 1;

            if (_selected != previous)
                _revealSelected = true;

            if (ExampleInput.GetKeyDown(KeyCode.Return) || ExampleInput.GetKeyDown(KeyCode.KeypadEnter))
                Open(_selected);
        }

        // The card in the next row up or down, counting the rows of all groups, that is closest in x.
        private int Vertical(int from, int direction, int rows)
        {
            int current = from;
            for (int r = 0; r < rows; r++)
            {
                Rect at = _cards[current];
                int best = -1;
                float bestY = 0f, bestX = 0f;
                for (int i = 0; i < _cards.Length; i++)
                {
                    float dy = (_cards[i].center.y - at.center.y) * direction;
                    if (dy <= 1f)
                        continue;

                    float dx = Mathf.Abs(_cards[i].center.x - at.center.x);
                    if (best < 0 || dy < bestY - 1f || (Mathf.Abs(dy - bestY) <= 1f && dx < bestX))
                    {
                        best = i;
                        bestY = dy;
                        bestX = dx;
                    }
                }

                if (best < 0)
                    return r == 0 ? (direction > 0 ? _scenes.Count - 1 : 0) : current;

                current = best;
            }

            return current;
        }

        #endregion

        #region Drawing

        private void OnGUI()
        {
            EnsureStyles();
            float scale = ExampleHud.UiScale;
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            float screenW = Screen.width / scale, screenH = Screen.height / scale;
            float width = Mathf.Min(MaxContentWidth, screenW - 2f * Margin);
            float x = (screenW - width) * 0.5f;

            // Header
            GUI.Label(new Rect(x, Margin, width, 40f), heading, _heading);
            string sub = _scenes.Count == 0
                ? ""
                : $"{_scenes.Count} scenes in {_groups.Count} groups. Click a scene to open it, or pick one with the arrow keys and press Enter. " +
                  "In a scene, Esc or the Menu button brings you back here.";

            GUI.Label(new Rect(x, Margin + 40f, width, 22f), sub, _sub);

            // The footer shows the selected scene's whole description. It is tall enough for the longest one, within
            // limits, so the list does not change size as the selection moves.
            ExampleSceneInfo selected = _scenes.Count > 0 ? _scenes[Mathf.Clamp(_selected, 0, _scenes.Count - 1)] : null;
            if (!Mathf.Approximately(_footerWidth, width))
            {
                _footerWidth = width;
                float longest = 0f;
                foreach (ExampleSceneInfo s in _scenes)
                    longest = Mathf.Max(longest, _groupText.CalcHeight(new GUIContent(s.description), width - 28f));

                _footerHeight = longest + 44f;
            }

            float footer = Mathf.Clamp(_footerHeight, MinFooterHeight, Mathf.Max(MinFooterHeight, screenH * 0.22f));

            float top = Margin + 72f;
            float bottom = screenH - Margin - footer - Gap;
            Rect view = new Rect(x, top, width, Mathf.Max(60f, bottom - top));
            _viewHeight = view.height;

            if (selected == null)
                DrawEmpty(view);
            else
            {
                DrawList(view);
                DrawFooter(new Rect(x, screenH - Margin - footer, width, footer), selected);
            }

            GUI.matrix = previousMatrix;
        }

        private void DrawEmpty(Rect view)
        {
            GUI.Box(new Rect(view.x, view.y, view.width, 96f), GUIContent.none, _card);
            GUI.Label(new Rect(view.x + 16f, view.y + 12f, view.width - 32f, 80f),
                "No example scenes found.\nImport the example groups from Window > Package Manager > Jolt Physics for Unity > Samples " +
                "(Common first), or in the package repository build them with Tools > Jolt > Examples > Build All.", _groupText);
        }

        private void DrawList(Rect view)
        {
            const float scrollbar = 14f;
            float inner = view.width - scrollbar - 4f;
            _columns = Mathf.Clamp(Mathf.FloorToInt((inner + Gap) / (MinCardWidth + Gap)), 1, 4);
            float cardWidth = (inner - Gap * (_columns - 1)) / _columns;

            // Content height, so the scroll view knows its size before the cards are placed.
            float height = 0f;
            foreach ((string group, int _, int count) in _groups)
                height += GroupHeaderHeight(group, inner) + Mathf.Ceil((float)count / _columns) * (CardHeight + Gap) + 14f;

            Event e = Event.current;
            bool mouseMoved = e.type == EventType.Repaint && e.mousePosition != _lastMouse;

            if (e.type == EventType.Repaint)
                _lastMouse = e.mousePosition;

            if (_revealSelected && e.type == EventType.Layout)
            {
                Reveal(_cards[_selected], view.height);
                _revealSelected = false;
            }

            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0f, 0f, inner, height), false, true, GUIStyle.none, GUI.skin.verticalScrollbar);
            Vector2 mouse = e.mousePosition;
            float y = 0f;
            foreach ((string group, int start, int count) in _groups)
            {
                ExampleGroupInfo info = _registry.Group(group);
                float header = GroupHeaderHeight(group, inner);
                GUI.Label(new Rect(0f, y, inner, 26f), _registry.GroupTitle(group), _groupTitle);

                if (!string.IsNullOrEmpty(info?.description))
                    GUI.Label(new Rect(0f, y + 26f, inner, header - 30f), info.description, _groupText);

                y += header;

                for (int k = 0; k < count; k++)
                {
                    int i = start + k;
                    int col = k % _columns, row = k / _columns;
                    Rect rect = new Rect(col * (cardWidth + Gap), y + row * (CardHeight + Gap), cardWidth, CardHeight);
                    _cards[i] = rect;

                    bool hover = rect.Contains(mouse) && mouse.y >= _scroll.y && mouse.y <= _scroll.y + view.height;
                    if (hover && mouseMoved)
                        _selected = i;

                    DrawCard(rect, _scenes[i], i == _selected, hover, i);
                }

                y += Mathf.Ceil((float)count / _columns) * (CardHeight + Gap) + 14f;
            }

            GUI.EndScrollView();
        }

        private float GroupHeaderHeight(string group, float width)
        {
            ExampleGroupInfo info = _registry.Group(group);
            if (string.IsNullOrEmpty(info?.description))
                return 32f;

            return 30f + _groupText.CalcHeight(new GUIContent(info.description), width) + 6f;
        }

        private void DrawCard(Rect rect, ExampleSceneInfo scene, bool selected, bool hover, int index)
        {
            GUI.Box(rect, GUIContent.none, selected ? _cardSelected : hover ? _cardHover : _card);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                _selected = index;
                Open(index);
            }

            GUI.Label(new Rect(rect.x + 12f, rect.y + 7f, rect.width - 24f, 22f), scene.title, _cardTitle);
            GUI.Label(new Rect(rect.x + 12f, rect.y + 29f, rect.width - 24f, rect.height - 32f), scene.Summary, _cardText);
        }

        private void DrawFooter(Rect rect, ExampleSceneInfo s)
        {
            GUI.Box(rect, GUIContent.none, _footer);
            GUI.Label(new Rect(rect.x + 14f, rect.y + 8f, rect.width - 28f, 22f),
                $"{_registry.GroupTitle(s.group)}  /  {s.title}", _footerTitle);

            GUI.Label(new Rect(rect.x + 14f, rect.y + 31f, rect.width - 28f, rect.height - 36f), s.description, _groupText);
        }

        // Scrolls so that the card is fully visible, with its group heading when it is in the first row.
        private void Reveal(Rect card, float viewHeight)
        {
            if (card.yMin - 40f < _scroll.y)
                _scroll.y = Mathf.Max(0f, card.yMin - 40f);
            else if (card.yMax + Gap > _scroll.y + viewHeight)
                _scroll.y = card.yMax + Gap - viewHeight;
        }

        private void EnsureStyles()
        {
            if (_heading != null)
                return;

            _heading = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            _sub = new GUIStyle(GUI.skin.label) { fontSize = 13, normal = { textColor = new Color(0.72f, 0.74f, 0.78f) } };
            _groupTitle = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.72f, 0.38f) } };
            _groupText = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(0.75f, 0.77f, 0.8f) } };
            _cardTitle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, clipping = TextClipping.Clip, normal = { textColor = Color.white } };
            _cardText = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, clipping = TextClipping.Clip, normal = { textColor = new Color(0.8f, 0.82f, 0.85f) } };
            _footerTitle = new GUIStyle(_cardTitle) { normal = { textColor = new Color(1f, 0.72f, 0.38f) } };

            _card = Box(new Color(1f, 1f, 1f, 0.06f));
            _cardHover = Box(new Color(1f, 1f, 1f, 0.13f));
            _cardSelected = Box(new Color(0.95f, 0.55f, 0.2f, 0.35f));
            _footer = Box(new Color(0f, 0f, 0f, 0.35f));
        }

        private readonly List<Texture2D> _textures = new();

        private GUIStyle Box(Color color)
        {
            Texture2D texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            _textures.Add(texture);
            return new GUIStyle { normal = { background = texture } };
        }

        private void OnDestroy()
        {
            foreach (Texture2D t in _textures)
                Destroy(t);

            _textures.Clear();
        }

        #endregion
    }
}
