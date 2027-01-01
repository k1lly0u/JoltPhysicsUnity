using UnityEngine;

namespace Jolt.Physics.Examples
{
    /// <summary>
    /// On-screen info for an <see cref="ExampleScene"/>, drawn with IMGUI so it needs no UI package. It shows the title,
    /// what to look at and the controls, plus the <see cref="ExampleLabel"/>s in the scene. Components on the same
    /// GameObject that implement <see cref="IExampleHudSection"/> add their own lines below. H hides it. When the
    /// <see cref="ExampleMenu"/> scene is available, a Menu button and the Esc key go back to it. The button stays
    /// visible while the panel is hidden.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Example HUD")]
    [RequireComponent(typeof(ExampleScene))]
    public class ExampleHud : MonoBehaviour
    {
        private const string CommonControls =
            "Right drag: orbit   Middle drag: pan   Wheel: zoom   WASD / QE: move   Shift: faster\n" +
            "R: reset scene   F1: debug draw   H: hide this panel";

        private const string CommonControlsWithMenu = CommonControls + "   Esc: menu";

        /// <summary>Whether the info panel is shown. The H key toggles it.</summary>
        public bool visible = true;

        private const string MenuButtonText = "< Menu  (Esc)";

        private ExampleScene _scene;
        private GUIStyle _box, _title, _text, _small, _label, _button;
        private Texture2D _background;
        private bool _menuAvailable;
        private IExampleHudSection[] _sections = new IExampleHudSection[0];

        private void Awake() => _scene = GetComponent<ExampleScene>();

        private void Start()
        {
            // The Menu button and Esc only exist when the example menu scene is in the project or the build.
            _menuAvailable = ExampleNavigation.MenuAvailable;
            _sections = GetComponents<IExampleHudSection>();
        }

        private void Update()
        {
            if (ExampleInput.GetKeyDown(KeyCode.H))
                visible = !visible;

            if (_menuAvailable && ExampleInput.GetKeyDown(KeyCode.Escape))
                ExampleNavigation.LoadMenu();
        }

        private void OnGUI()
        {
            if (!_scene)
                return;

            EnsureStyles();
            DrawLabels();

            if (visible)
                DrawPanel();
            else if (_menuAvailable)
                DrawMenuButtonOnly();
        }

        private void OnDestroy()
        {
            if (_background)
                Destroy(_background);
        }

        // IMGUI draws in pixels, so on large screens or a hi-DPI Game view the panel is tiny. Scale it as if the
        // screen were at most 1080 px tall, but never below 1:1.
        internal static float UiScale => Mathf.Max(1f, Screen.height / 1080f);

        private void DrawMenuButtonOnly()
        {
            float scale = UiScale;
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            if (GUI.Button(new Rect(10f, 10f, 104f, 24f), MenuButtonText, _button))
                ExampleNavigation.LoadMenu();

            GUI.matrix = previous;
        }

        private Vector2 _scroll;

        private void DrawPanel()
        {
            float scale = UiScale;
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            const float width = 430f;
            const float margin = 10f;
            float maxHeight = Screen.height / scale - 2f * margin;
            GUILayout.BeginArea(new Rect(margin, margin, width, maxHeight));
            // Long check lists scroll instead of running off the bottom of the screen.
            _scroll = GUILayout.BeginScrollView(_scroll, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.MaxHeight(maxHeight));
            GUILayout.BeginVertical(_box);

            if (_menuAvailable && GUILayout.Button(MenuButtonText, _button, GUILayout.Width(104f), GUILayout.Height(24f)))
                ExampleNavigation.LoadMenu();

            GUILayout.Label(_scene.title, _title);
            if (!string.IsNullOrEmpty(_scene.description))
                GUILayout.Label(_scene.description, _text);

            if (!string.IsNullOrEmpty(_scene.controls))
                GUILayout.Label(_scene.controls, _text);

            GUILayout.Label(_menuAvailable ? CommonControlsWithMenu : CommonControls, _small);

            foreach (IExampleHudSection section in _sections)
            {
                GUILayout.Space(4f);
                section.OnHudGUI(_small);
            }

            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            GUI.matrix = previous;
        }

        private void DrawLabels()
        {
            Camera cam = Camera.main;
            if (!cam)
                return;

            _label.fontSize = Mathf.RoundToInt(13f * UiScale);
            foreach (ExampleLabel label in ExampleLabel.All)
            {
                if (!label || string.IsNullOrEmpty(label.text))
                    continue;

                Vector3 screen = cam.WorldToScreenPoint(label.transform.position + label.offset);
                if (screen.z <= 0f)
                    continue;

                GUIContent content = new GUIContent(label.text);
                Vector2 size = _label.CalcSize(content);
                Rect rect = new Rect(screen.x - size.x * 0.5f, Screen.height - screen.y - size.y, size.x, size.y);
                _label.normal.textColor = label.color;
                GUI.Label(rect, content, _label);
            }
        }

        private void EnsureStyles()
        {
            if (_box != null)
                return;

            _background = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _background.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.6f));
            _background.Apply();

            _box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 8, 8), normal = { background = _background } };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 12 };
            _title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = Color.white } };
            _text = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, richText = true, normal = { textColor = new Color(0.92f, 0.92f, 0.92f) } };
            _small = new GUIStyle(_text) { fontSize = 11, normal = { textColor = new Color(0.75f, 0.75f, 0.75f) } };
            _label = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }
    }
}
