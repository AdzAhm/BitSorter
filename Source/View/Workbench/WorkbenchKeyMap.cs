using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// The keyboard map (Part 11d): every key the workbench answers, under RUN, CIRCUIT, WAVES and VIEW, and the mouse's
    /// gestures on the circuit and the waves -- <see cref="KeyMap"/>'s, drawn in three columns, each key in its cap.
    /// </summary>
    /// <remarks>
    /// A popup of the shell (<see cref="ShellPopup"/>), in the middle of the window: <c>?</c> opens and shuts it, and a
    /// click off it or Escape shuts it, and that Escape does nothing more (<see cref="IHoldsEscape"/>). It replaced the two
    /// lines of help along the bottom, which named every gesture at once and no key.
    /// </remarks>
    public sealed class WorkbenchKeyMap : MonoBehaviour, IHoldsEscape
    {
        /// <summary>The object's name, which the tests look for.</summary>
        public const string RootName = "Workbench keys";

        private const float Pad = 22f, TitleHeight = 44f, HeadingHeight = 34f, RowHeight = 26f, LineHeight = 17f, CapWidth = 150f, ColumnGap = 28f,
            MostWidth = 1800f;

        /// <summary>Which headings each column holds, by their place in <see cref="KeyMap.Groups"/>, as <see cref="KeyMap.Columns"/> names them.</summary>
        private static readonly int[][] Columns = PlacesOf(KeyMap.Columns);

        private static int[][] PlacesOf(System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<string>> titles)
        {
            var columns = new int[titles.Count][];
            for (int c = 0; c < titles.Count; c++)
            {
                columns[c] = new int[titles[c].Count];
                for (int i = 0; i < titles[c].Count; i++)
                {
                    columns[c][i] = -1;
                    for (int g = 0; g < KeyMap.Groups.Count; g++)
                        if (KeyMap.Groups[g].Title == titles[c][i])
                            columns[c][i] = g;
                }
            }

            return columns;
        }

        private ShellPopup _popup;
        private VisualElement[] _columns;
        private VisualElement _body;
        private SchematicPalette _palette;
        private float _height, _filledFor = -1f;
        private ScrollView _scroll;

        /// <summary>Whether it is up.</summary>
        public bool IsOpen => _popup != null && _popup.IsOpen;

        /// <inheritdoc/>
        public bool HoldsEscapeNow => IsOpen || (_popup != null && _popup.ClosedFrame == Time.frameCount);

        /// <summary>The map on <paramref name="shell"/>, shut; its component on a child of <paramref name="owner"/>.</summary>
        public static WorkbenchKeyMap Build(ShellPanel shell, Transform owner, SchematicPalette palette)
        {
            var host = new GameObject(RootName);
            host.transform.SetParent(owner, false);
            var map = host.AddComponent<WorkbenchKeyMap>();
            map._popup = new ShellPopup(shell, RootName, palette);
            VisualElement panel = map._popup.Panel;

            Label title = ShellTheme.Label("title", "KEYS AND GESTURES", UiType.Label, palette.Text, bold: true);
            ShellTheme.Place(title, Pad, 12f, 400f, 30f);
            panel.Add(title);
            Label hint = ShellTheme.Label("hint", "? or Escape closes this", UiType.Caption, palette.TextDim, TextAnchor.MiddleRight);
            ShellTheme.PlaceRight(hint, Pad, 12f, 300f, 30f);
            panel.Add(hint);

            // A laptop's window is shorter than the map: it scrolls there, the viewport clipped by hand (Settings' lesson).
            map._scroll = new ScrollView(ScrollViewMode.Vertical) { name = "keys scroll" };
            map._scroll.style.position = Position.Absolute;
            map._scroll.style.left = map._scroll.style.right = map._scroll.style.bottom = 0f;
            map._scroll.style.top = TitleHeight;
            map._scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            map._scroll.contentViewport.style.overflow = Overflow.Hidden;
            panel.Add(map._scroll);
            var body = new VisualElement { name = "keys", pickingMode = PickingMode.Ignore };
            body.style.flexShrink = 0f;
            map._scroll.Add(body);

            map._palette = palette;
            map._body = body;
            map._columns = new VisualElement[Columns.Length];
            for (int c = 0; c < Columns.Length; c++)
            {
                var column = new VisualElement { name = "column " + c, pickingMode = PickingMode.Ignore };
                column.style.position = Position.Absolute;
                body.Add(column);
                map._columns[c] = column;
            }

            return map;
        }

        /// <summary>
        /// The columns filled for ones <paramref name="wide"/> wide, a line's words on as many lines as they need: they ended
        /// in "..." in a window too narrow for them, and nothing said the rest.
        /// </summary>
        private void Fill(float wide)
        {
            if (Mathf.Approximately(wide, _filledFor))
                return;
            _filledFor = wide;
            float tallest = 0f;
            for (int c = 0; c < Columns.Length; c++)
            {
                VisualElement column = _columns[c];
                column.Clear();
                float y = 0f;
                foreach (int g in Columns[c])
                {
                    KeyMapGroup group = KeyMap.Groups[g];
                    Label heading = ShellTheme.Label("heading", group.Title, UiType.Caption, _palette.TextDim, bold: true);
                    ShellTheme.Place(heading, 0f, y + 8f, -1f, 22f);
                    column.Add(heading);
                    y += HeadingHeight;

                    foreach (KeyMapEntry entry in group.Entries)
                    {
                        int lines = UiTheme.Lines(entry.Says, wide - CapWidth - 6f, UiType.Caption).Count;
                        VisualElement cap = ShellTheme.KeyCap(entry.Cap, _palette, always: true);
                        cap.style.top = y + (RowHeight - UiTheme.ControlsHeight) * 0.5f;
                        cap.style.left = 0f;
                        column.Add(cap);
                        Label says = ShellTheme.Label("says", entry.Says, UiType.Caption, _palette.Text);
                        says.style.whiteSpace = WhiteSpace.Normal;
                        float tall = RowHeight + (lines - 1) * LineHeight;
                        ShellTheme.Place(says, CapWidth, y, -1f, tall);
                        says.style.right = 0f;
                        column.Add(says);
                        y += tall;
                    }

                    y += 6f;
                }

                tallest = Mathf.Max(tallest, y);
            }

            _height = TitleHeight + tallest + Pad;
            _body.style.height = tallest + Pad;
        }

        /// <summary>Opens it in the middle of the window, or shuts it if it is up: what <c>?</c> does.</summary>
        public void Toggle()
        {
            if (IsOpen)
            {
                Close();
                return;
            }

            float scale = _popup.Layer.panel != null ? _popup.Layer.panel.scaledPixelsPerPoint : 1f;
            float window = Screen.width / scale, tall = Screen.height / scale;
            float width = Mathf.Min(MostWidth, window - 2f * UiTheme.Margin);
            float column = (width - 2f * Pad - (Columns.Length - 1) * ColumnGap) / Columns.Length;
            Fill(column);
            for (int c = 0; c < _columns.Length; c++)
                ShellTheme.Place(_columns[c], Pad + c * (column + ColumnGap), 0f, column, _height - TitleHeight - Pad);

            float height = Mathf.Min(_height, tall - 2f * Pad), x = (window - width) * 0.5f, y = (tall - height) * 0.5f;
            _popup.Open(new Vector2(x * scale, Screen.height - y * scale), new Vector2(width, height));
            UiEscape.Opened(this);
        }

        /// <summary>Shuts it.</summary>
        public void Close() => _popup?.Close();

        private void Awake() => UiEscape.Join(this);

        private void OnDestroy() => UiEscape.Leave(this);

        private void Update()
        {
            Keyboard keyboard = UiText.Keyboard;
            if (IsOpen && keyboard != null && keyboard.escapeKey.wasPressedThisFrame && UiEscape.TryTake(this))
                Close();
        }
    }
}
