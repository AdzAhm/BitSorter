using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BitSorter.ViewModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BitSorter.View
{
    /// <summary>
    /// A written block's code in the circuit's window (Part 12d): stepping inside a block written as SystemVerilog shows
    /// its text where the circuit is drawn, the dock with the waves still under it -- edit, run, and watch the waves in
    /// one view, the course's loop.
    /// </summary>
    /// <remarks>
    /// - **What it edits is a <see cref="CodeDocument"/>**: typing applies itself once it pauses, and Ctrl+Enter at once;
    ///   a fault is marked beside its line number and listed under the text, each a click to its place; a header that
    ///   would leave a wire without its pin is said there too, in the document's words.
    /// - **The code itself is CodeMirror's** (Part 12f), a box the page lays over this window's middle
    ///   (<see cref="CodeMirrorBridge"/>): its colours, its line numbers, its folds and every key of a writer's are the page's.
    ///   The line over it and the faults under it are drawn here.
    /// - **It holds Escape while the code has the keyboard** (<see cref="IHoldsEscape"/>): the first Escape lets it go
    ///   and does nothing more, as RUN TO's does; a second is the workbench's, which never closes it (Part 15a).
    /// </remarks>
    public sealed class CodeEditorView : MonoBehaviour, IHoldsEscape
    {
        /// <summary>The objects' names, which the tests look for.</summary>
        public const string RootName = "Workbench code", RevertName = "Workbench code revert",
            ProblemName = "Workbench code problem ";

        /// <summary>Room left along the top for the breadcrumb, which the shell draws over the window's top-left corner.</summary>
        private const float TopStrip = 46f;

        /// <summary>
        /// Room left round the code for the window's own edge and the side panels' arrows that stand on it: the code is a box
        /// the page lays over everything the view draws, and it hid the edge and cut both arrows in half (Ahmad, 2026-12-26).
        /// </summary>
        private const float Edge = 6f;

        private const float Pad = 10f, ProblemHeight = 26f, RevertWidth = 110f, ButtonHeight = 32f;

        /// <summary>
        /// The room kept at the top strip's right end for the panel's DRAWING switch (Part 15h-4): over the strip, not the code,
        /// since the code is a box the page lays over everything below it.
        /// </summary>
        public const float SwitchRoom = 124f + Pad;

        /// <summary>Room the strip keeps left of the switch for the padlock (Part 15h-4d): its width and a gap.</summary>
        public const float LockRoom = 48f;

        /// <summary>
        /// Whether the padlock is up beside the switch, so the strip keeps it room: a sample's code has none, and its strip
        /// showed a gap where nothing stood.
        /// </summary>
        public bool KeepsLockRoom
        {
            get => _keepsLockRoom;
            set
            {
                if (_keepsLockRoom == value)
                    return;
                _keepsLockRoom = value;
                if (_root != null)
                    Lay(_root.sizeDelta);
            }
        }

        private bool _keepsLockRoom;

        /// <summary>How many faults are listed under the text; the rest are counted, so the list never takes the code's room.</summary>
        public const int ListedProblems = 3;

        private RectTransform _root, _body, _problems;
        private TextMeshProUGUI _status;
        private Button _revert;
        private readonly List<TextMeshProUGUI> _problemLabels = new List<TextMeshProUGUI>();
        private readonly List<CodeMark> _listed = new List<CodeMark>();
        private SchematicPalette _palette;

        private CodeDocument _code;
        private int _shownVersion = -1, _letGoFrame = -1;
        private bool _applyAsked;

        /// <summary>The code shown, or null.</summary>
        public CodeDocument Code => _code;

        /// <summary>What the line over the code says: applied, being typed, or what keeps it from applying.</summary>
        public string Status => _status != null ? _status.text : null;

        /// <summary>The faults listed under the code, as they read.</summary>
        public IEnumerable<string> ListedText
        {
            get
            {
                foreach (TextMeshProUGUI label in _problemLabels)
                    if (label.gameObject.activeSelf)
                        yield return label.text;
            }
        }

        /// <inheritdoc/>
        public bool HoldsEscapeNow => _letGoFrame == Time.frameCount || CodeMirrorBridge.Focused;

        /// <summary>
        /// Read only while the document is locked (Part 15h-4d): the text selected, copied and searched, never typed into.
        /// </summary>
        public bool ReadOnly
        {
            get => _readOnly;
            set
            {
                if (_readOnly == value)
                    return;
                _readOnly = value;
                _shownVersion = -1;   // the strip says it
                CodeMirrorBridge.SetReadOnly(value);
            }
        }

        private bool _readOnly;

        // The page's editor: whether it is up, the text it was last given or read, and where it was laid.
        private bool _browserShown;
        private string _browserText;
        private Rect _browserAt;
        private float _browserFont;

        // The body's corners, filled again each frame CodeMirror is placed: one array, not one a frame (Part 16e).
        private readonly Vector3[] _corners = new Vector3[4];

        /// <summary>The editor built under <paramref name="parent"/>, hidden until it is given code.</summary>
        public static CodeEditorView Build(RectTransform parent, SchematicPalette palette)
        {
            Image ground = UiTheme.Panel_(RootName, parent, palette.Ground);
            ground.sprite = null;
            var view = ground.gameObject.AddComponent<CodeEditorView>();
            view._root = ground.rectTransform;
            view._palette = palette;
            view.BuildInside(palette);

            // The page's editor outlives a change of style, which loads the scene again: made again, it takes this look's
            // colours (browser-3), and is no longer read only (the review of the lock).
            CodeMirrorBridge.Create(ColoursOf(palette));
            CodeMirrorBridge.SetReadOnly(false);
            Show(ground, false);
            return view;
        }

        private void Awake() => UiEscape.Join(this);

        private void OnDestroy()
        {
            UiEscape.Leave(this);
            ShowBrowser(false);   // the page's box outlives the scene, and would lie over the next one
        }

        private void BuildInside(SchematicPalette palette)
        {
            // The line over the code, right of the breadcrumb: what state the text is in, and REVERT while it is not the document's.
            _status = UiTheme.Label("status", _root, UiType.Caption, palette.TextDim, TextAlignmentOptions.MidlineRight);
            _status.raycastTarget = false;
            _revert = WorkbenchPanel.CanvasButton(RevertName, _root, "REVERT", out TextMeshProUGUI _, UiType.Body, palette);
            _revert.onClick.AddListener(() =>
            {
                _code?.Revert();
                UiTheme.Defocus();
            });

            _body = UiTheme.Rect("body", _root);

            _problems = UiTheme.Rect("problems", _root);
            for (int i = 0; i < ListedProblems + 1; i++)
            {
                TextMeshProUGUI label = UiTheme.Label(ProblemName + i.ToString(CultureInfo.InvariantCulture), _problems, UiType.Caption,
                    palette.Text, TextAlignmentOptions.MidlineLeft);
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.raycastTarget = true;
                int index = i;
                Button go = label.gameObject.AddComponent<Button>();
                go.transition = Selectable.Transition.None;
                go.onClick.AddListener(() => GoTo(index));
                _problemLabels.Add(label);
            }
        }

        /// <summary>The game's clock, in milliseconds: a test drives it, so a pause in typing is one however loaded the machine.</summary>
        private static double Now => Time.timeAsDouble * 1000.0;

        /// <summary>Shows <paramref name="code"/>, or hides the editor for null.</summary>
        public void Bind(CodeDocument code)
        {
            if (ReferenceEquals(code, _code))
                return;
            _code = code;
            _shownVersion = -1;
            Show(_root, code != null);
            if (code == null)
            {
                CodeMirrorBridge.Blur();
                ShowBrowser(false);
                return;
            }

            // Afresh: Ctrl+Z once took the code itself out, the putting in of it a step of the editor's undo.
            CodeMirrorBridge.Load(code.Text);
            _browserText = code.Text;
        }

        private void ShowBrowser(bool shown)
        {
            if (shown == _browserShown)
                return;
            _browserShown = shown;
            CodeMirrorBridge.Show(shown);
            if (!shown)
                _browserAt = default;
        }

        /// <summary>
        /// CodeMirror laid over the body, where the code is, and shown while the editor is -- but not while a popup of the
        /// shell is open, since the page draws it over the canvas and so over every popup too. And the game's keys are the
        /// editor's while it has the keyboard.
        /// </summary>
        private void PlaceBrowser()
        {
            bool shown = _root.gameObject.activeInHierarchy && !ShellPopup.AnyOpen;
            ShowBrowser(shown);
            WebGLInput.captureAllKeyboardInput = !CodeMirrorBridge.Focused;
            if (!shown)
                return;

            Vector3[] corners = _corners;
            _body.GetWorldCorners(corners);   // a screen-space canvas: world is the screen's pixels
            Rect at = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
            Canvas canvas = _root.GetComponentInParent<Canvas>();
            float font = UiTheme.SizeOf(UiType.Body) * (canvas != null ? canvas.rootCanvas.scaleFactor : 1f);
            if (at == _browserAt && Mathf.Approximately(font, _browserFont))
                return;
            _browserAt = at;
            _browserFont = font;
            CodeMirrorBridge.Place(at, font);
        }

        /// <summary>The palette as CodeMirror's colours: CSS, as JSON, every one the game's.</summary>
        private static string ColoursOf(SchematicPalette palette)
        {
            string Css(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
            Color selection = palette.CodeSelection;
            bool dark = palette.Ground.r * 0.2126f + palette.Ground.g * 0.7152f + palette.Ground.b * 0.0722f < 0.5f;
            return "{\"ground\":\"" + Css(palette.Ground) + "\",\"text\":\"" + Css(palette.Text) + "\",\"muted\":\"" + Css(palette.Muted)
                + "\",\"accent\":\"" + Css(palette.Accent) + "\",\"one\":\"" + Css(palette.One) + "\",\"selection\":\"" + Css(selection)
                + "\",\"error\":\"" + Css(palette.Unknown) + "\",\"warning\":\"" + Css(palette.Cursor)
                // The code's own inks (5.1), the CODE tab's too: each legible on the ground, as every word is.
                + "\",\"keyword\":\"" + Css(palette.CodeInk(CodeKind.Keyword)) + "\",\"number\":\"" + Css(palette.CodeInk(CodeKind.Number))
                + "\",\"comment\":\"" + Css(palette.CodeInk(CodeKind.Comment)) + "\",\"system\":\"" + Css(palette.CodeInk(CodeKind.System))
                + "\",\"dark\":" + (dark ? "true" : "false") + "}";
        }

        /// <summary>The marks as CodeMirror's: JSON, lines and columns from 1.</summary>
        private static string MarksOf(IReadOnlyList<CodeMark> marks)
        {
            var json = new StringBuilder("[");
            for (int i = 0; i < marks.Count; i++)
            {
                CodeMark m = marks[i];
                if (i > 0)
                    json.Append(',');
                json.Append("{\"line\":").Append(m.Line.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"column\":").Append(m.Column.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"error\":").Append(m.IsError ? "true" : "false")
                    .Append(",\"message\":\"").Append(Escaped(m.Message)).Append("\"}");
            }

            return json.Append(']').ToString();
        }

        private static string Escaped(string text)
        {
            var escaped = new StringBuilder();
            foreach (char c in text ?? "")
            {
                if (c == '"' || c == '\\')
                    escaped.Append('\\').Append(c);
                else if (c < ' ')
                    escaped.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else
                    escaped.Append(c);
            }

            return escaped.ToString();
        }

        /// <summary>The editor over the circuit's window, <paramref name="size"/> at <paramref name="corner"/>.</summary>
        public void Place(Vector2 corner, Vector2 size)
        {
            WorkbenchPanel.TopLeft(_root, corner, size);
            Lay(size);
        }

        /// <summary>
        /// One frame: Ctrl+Enter's apply, a pause in typing applied, the text following an undo, and the marks, the list and
        /// the status drawn again when they changed.
        /// </summary>
        public void Tick()
        {
            if (_code == null)
                return;

            // What the page's editor did since the last frame: typed, asked to apply, let go on Escape.
            if (CodeMirrorBridge.TakeChanged())
            {
                _browserText = CodeMirrorBridge.GetText();
                _code.Type(_browserText, Now);
            }

            if (CodeMirrorBridge.TakeApply())
                _applyAsked = true;
            if (CodeMirrorBridge.TakeEscape())
                _letGoFrame = Time.frameCount;

            if (_applyAsked)
            {
                _applyAsked = false;
                _code.Apply();
            }
            else
            {
                _code.Frame(Now);
            }

            if (_browserText != _code.Text)
            {
                // An undo, a redo or REVERT changed the text under the editor.
                CodeMirrorBridge.SetText(_code.Text);
                _browserText = _code.Text;
            }

            if (_code.Version != _shownVersion)
            {
                _shownVersion = _code.Version;
                DrawMarks();
                CodeMirrorBridge.SetMarks(MarksOf(_code.Marks));
            }

            PlaceBrowser();
        }

        /// <summary>Puts the keyboard in the code, its caret at the start of line <paramref name="line"/>, column <paramref name="column"/>.</summary>
        public void GoTo(int line, int column)
        {
            if (_code != null)
                CodeMirrorBridge.GoTo(line, column);
        }

        private void GoTo(int listed)
        {
            if (listed < _listed.Count)
                GoTo(_listed[listed].Line, _listed[listed].Column);
        }

        private void Lay(Vector2 size)
        {
            if (_root == null)
                return;

            float problems = ProblemRows() * ProblemHeight + (ProblemRows() > 0 ? Pad : 0f);
            WorkbenchPanel.TopLeft(_status.rectTransform, new Vector2(Pad, 8f), new Vector2(Mathf.Max(0f, size.x - 2f * Pad - RevertWidth - Pad - SwitchRoom - (_keepsLockRoom ? LockRoom : 0f)), ButtonHeight));
            WorkbenchPanel.TopLeft((RectTransform)_revert.transform, new Vector2(size.x - Pad - RevertWidth - SwitchRoom - (_keepsLockRoom ? LockRoom : 0f), 8f), new Vector2(RevertWidth, ButtonHeight));
            WorkbenchPanel.TopLeft(_body, new Vector2(Edge, TopStrip), new Vector2(Mathf.Max(0f, size.x - 2f * Edge), Mathf.Max(0f, size.y - TopStrip - Mathf.Max(Edge, problems))));
            WorkbenchPanel.TopLeft(_problems, new Vector2(Edge + Pad, size.y - problems), new Vector2(Mathf.Max(0f, size.x - 2f * (Edge + Pad)), problems));   // in line with the numbers it names
            for (int i = 0; i < _problemLabels.Count; i++)
                WorkbenchPanel.TopLeft(_problemLabels[i].rectTransform, new Vector2(0f, i * ProblemHeight), new Vector2(_problems.sizeDelta.x, ProblemHeight));
        }

        private int ProblemRows()
        {
            if (_code == null)
                return 0;
            int faults = _code.Marks.Count + _code.Elsewhere.Count;
            return faults > ListedProblems ? ListedProblems + 1 : faults;
        }

        /// <summary>The faults listed, and the status line.</summary>
        private void DrawMarks()
        {
            _listed.Clear();
            int row = 0;
            foreach (CodeMark mark in _code.Marks)
            {
                if (row >= ListedProblems)
                    break;
                _listed.Add(mark);
                ShowProblem(row++, mark.ToString(), mark.IsError ? _palette.Unknown : _palette.Cursor);
            }

            foreach (string elsewhere in _code.Elsewhere)
            {
                if (row >= ListedProblems)
                    break;
                ShowProblem(row++, elsewhere, _palette.Unknown);
            }

            int more = _code.Marks.Count + _code.Elsewhere.Count - row;
            if (more > 0)
                ShowProblem(row++, "and " + more.ToString(CultureInfo.InvariantCulture) + " more", _palette.TextDim);
            for (; row < _problemLabels.Count; row++)
                _problemLabels[row].gameObject.SetActive(false);

            WorkbenchPanel.SetText(_status, StatusText());
            Show(_revert, _code.Pending);
            Lay(_root.sizeDelta);
        }

        private void ShowProblem(int row, string text, Color colour)
        {
            TextMeshProUGUI label = _problemLabels[row];
            label.gameObject.SetActive(true);
            label.text = text;
            label.color = colour;
        }

        private string StatusText()
        {
            if (_code.HasErrors)
                return "NOT APPLIED: the waves are the last code that worked.";
            if (_code.Pending)
                return "TYPING: applied when you pause, or now with Ctrl+Enter.";
            if (_readOnly)
                return "LOCKED: the waves are this code's. Press the lock to change it.";   // nothing typed applies (Part 15h-4d)
            return "APPLIED: the waves are this code's. It applies itself as you type.";
        }

        private static void Show(Component part, bool shown) => UiTheme.SetShown(part, shown);
    }

    /// <summary>
    /// The monospaced face code is set in: IBM Plex Mono, which ships with the game beside Plex Sans (Part 12f, through
    /// <see cref="ShellFonts"/>); and, in a scene without it, one the computer already has, found by name -- Consolas on
    /// Windows, Menlo on a Mac, DejaVu Sans Mono or Liberation Mono on Linux (Part 12d). Null where there is neither, and the
    /// code is set in the game's own face.
    /// </summary>
    public static class CodeFont
    {
        private static readonly string[] Families = { "Consolas", "Cascadia Mono", "Menlo", "DejaVu Sans Mono", "Liberation Mono", "Courier New" };
        private static TMP_FontAsset _asset;
        private static bool _looked, _found;

        public static TMP_FontAsset Asset
        {
            get
            {
                // A dead one is looked for again: an unload of unused objects takes a font made at runtime with it.
                if (_looked && (!_found || _asset))
                    return _found ? _asset : null;
                _looked = true;
                _found = false;
                _asset = null;

                // The one made earlier in the editor's session first: a domain reload loses this field, not the asset, and one
                // made again is given its glyphs again (ShellFonts.Kept says what that costs).
                _asset = Kept();
                if (_asset == null && ShellFonts.Mono != null)
                    _asset = TMP_FontAsset.CreateFontAsset(ShellFonts.Mono);
                if (_asset == null && Application.platform != RuntimePlatform.WebGLPlayer)
                {
                    foreach (string family in Families)
                    {
                        // Null, and a line in the log, for a face this computer does not have: the next is tried.
                        _asset = TMP_FontAsset.CreateFontAsset(family, "Regular");
                        if (_asset != null)
                            break;
                    }
                }

                if (_asset == null)
                    return null;
                _asset.name = KeptName;
                // Monospaced, so it has nothing to kern, and asking FontEngine for a face's kerning and ligature tables
                // between the shell's two faces reads them again and leaks the old copy (ShellFonts.Kept).
                _asset.getFontFeatures = false;
                _asset.hideFlags = HideFlags.HideAndDontSave;
                if (_asset.material != null)
                    _asset.material.hideFlags = HideFlags.HideAndDontSave;
                if (_asset.atlasTextures != null)
                    foreach (Texture2D atlas in _asset.atlasTextures)
                        if (atlas != null)
                            atlas.hideFlags = HideFlags.HideAndDontSave;
                _asset.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
                _found = true;
                return _asset;
            }
        }

        private const string KeptName = "Code face";

        /// <summary>The code's face made earlier in this editor's session from the same font -- the computer's, where that is none -- or null.</summary>
        private static TMP_FontAsset Kept()
        {
            foreach (TMP_FontAsset kept in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                if (kept.name == KeptName && kept.sourceFontFile == ShellFonts.Mono)
                    return kept;
            return null;
        }
    }
}
