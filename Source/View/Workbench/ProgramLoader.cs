using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BitSorter.Board;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// PROGRAM: YOURS (Ahmad, 2026-12-25): a window a student puts machine code in, pasted, typed or opened from a file, with each
    /// word read back beside it as the instruction it is, and LOAD AND RUN.
    /// </summary>
    /// <remarks>
    /// The listing is a label a column rather than a row an instruction: a program may be a thousand words long, and is read
    /// again on every key.
    /// </remarks>
    public sealed class ProgramLoader : MonoBehaviour, IHoldsEscape
    {
        /// <summary>The objects' names, which the tests look for.</summary>
        public const string RootName = "Workbench program loader", TextName = RootName + " text", OpenButton = RootName + " open",
            LoadButton = RootName + " load", CancelButton = RootName + " cancel", StatusName = RootName + " status";

        private const string Help = "One instruction a line: 8 hex digits, or 32 binary. // starts a comment. " +
            "The program starts at address 0 and ends by jumping to itself, 0000006f. Registers and memory start at 0, sp at 1000.";

        private const float Width = 1180f, Height = 680f, Margin = 24f, Pad = 20f, TextWidth = 440f, Gap = 16f, Top = 118f, Foot = 66f;

        private ShellPopup _popup;
        private SchematicPalette _palette;
        private TextField _text;
        private ScrollView _scroll;
        private Label _addresses, _words, _says, _troubles, _status;
        private Func<string, string> _load;
        private MachineCode _code;

        /// <summary>Whether it is up.</summary>
        public bool IsOpen => _popup != null && _popup.IsOpen;

        /// <inheritdoc/>
        public bool HoldsEscapeNow => IsOpen || (_popup != null && _popup.ClosedFrame == Time.frameCount);

        /// <summary>The field the program is in: what a test types into.</summary>
        public TextField Text => _text;

        /// <summary>The program as it reads now.</summary>
        public MachineCode Code => _code;

        /// <summary>What the line at its foot says.</summary>
        public string Status => _status.text;

        /// <summary>The window on <paramref name="shell"/>, shut: LOAD AND RUN gives <paramref name="load"/> the text, which answers why not or null; OPEN A FILE calls <paramref name="pick"/>.</summary>
        public static ProgramLoader Build(ShellPanel shell, Transform owner, SchematicPalette palette, Func<string, string> load, Action pick)
        {
            var host = new GameObject(RootName);
            host.transform.SetParent(owner, false);
            var loader = host.AddComponent<ProgramLoader>();
            loader._load = load;
            loader._palette = palette;
            loader._popup = new ShellPopup(shell, RootName, palette);
            VisualElement panel = loader._popup.Panel;

            Label title = ShellTheme.Label("title", "YOUR OWN PROGRAM", UiType.Label, palette.Text, bold: true);
            ShellTheme.Place(title, Pad, 14f, 400f, 30f);
            panel.Add(title);

            Label help = ShellTheme.Label("help", Help, UiType.Caption, palette.TextDim, TextAnchor.UpperLeft);
            help.style.whiteSpace = WhiteSpace.Normal;
            ShellTheme.Place(help, Pad, 46f, -1f, 44f);
            help.style.right = Pad;
            panel.Add(help);

            void Head(string text, float x)
            {
                Label head = ShellTheme.Label("head", text, UiType.Micro, palette.TextDim, bold: true);
                ShellTheme.Place(head, x, Top - 24f, 300f, 20f);
                panel.Add(head);
            }
            float listing = Pad + TextWidth + Gap;
            Head("MACHINE CODE", Pad);
            Head("ADDRESS", listing + Columns[0]);
            Head("WORD", listing + Columns[1]);
            Head("INSTRUCTION", listing + Columns[2]);

            loader._text = ShellTheme.Area(TextName, palette, UiType.Label);
            loader._text.style.position = Position.Absolute;
            loader._text.style.left = Pad;
            loader._text.style.top = Top;
            loader._text.style.width = TextWidth;
            loader._text.style.bottom = Foot;
            loader._text.RegisterValueChangedCallback(_ => loader.ReadIt());
            loader._text.RegisterCallback<KeyDownEvent>(e =>
            {
                Keyboard keys = UiText.FieldKeys;
                if (e.keyCode == KeyCode.Escape)
                    loader.Close();
                else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && keys != null && keys.ctrlKey.isPressed)
                    loader.Load();
            }, TrickleDown.TrickleDown);
            panel.Add(loader._text);

            var box = new VisualElement { name = "listing" };
            ShellTheme.Outline(box, palette.ChipEdge, palette.Chip, ShellTheme.EdgeWidth, 6f);
            box.style.position = Position.Absolute;
            box.style.left = listing;
            box.style.top = Top;
            box.style.right = Pad;
            box.style.bottom = Foot;
            box.style.paddingTop = box.style.paddingBottom = 8f;
            panel.Add(box);
            loader._scroll = new ScrollView(ScrollViewMode.Vertical) { name = "listing scroll" };
            loader._scroll.style.flexGrow = 1f;
            loader._scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            loader._scroll.contentViewport.style.overflow = Overflow.Hidden;
            box.Add(loader._scroll);
            var body = new VisualElement { name = "listing body", pickingMode = PickingMode.Ignore };
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexShrink = 0f;
            loader._scroll.Add(body);
            loader._addresses = loader.Column(body, 0, palette.TextDim);
            loader._words = loader.Column(body, 1, palette.TextDim);
            loader._says = loader.Column(body, 2, palette.Text);
            loader._troubles = loader.Column(body, 3, palette.Unknown);

            loader._status = ShellTheme.Label(StatusName, "", UiType.Caption, palette.TextDim);
            loader._status.style.whiteSpace = WhiteSpace.Normal;
            loader._status.style.position = Position.Absolute;
            loader._status.style.left = Pad + 190f;
            loader._status.style.right = Pad + 350f;
            loader._status.style.bottom = 12f;
            loader._status.style.height = 44f;
            panel.Add(loader._status);

            ShellButton Foots(string name, string caption, Action clicked, float x, bool right, float width)
            {
                ShellButton button = ShellTheme.Button(name, caption, palette, clicked);
                button.style.position = Position.Absolute;
                if (right)
                    button.style.right = x;
                else
                    button.style.left = x;
                button.style.bottom = 14f;
                button.style.width = width;
                button.style.height = UiTheme.ButtonHeight;
                panel.Add(button);
                return button;
            }
            Foots(OpenButton, "OPEN A FILE...", pick, Pad, false, 176f);
            Foots(CancelButton, "CANCEL", loader.Close, Pad + 206f, true, 130f);
            ShellTheme.MarkChosen(Foots(LoadButton, "LOAD AND RUN", loader.Load, Pad, true, 194f), true, palette);
            return loader;
        }

        // Where each column of the listing starts, from the listing's own edge.
        private static readonly float[] Columns = { 14f, 90f, 196f, 408f };

        private Label Column(VisualElement body, int column, Color colour)
        {
            Label label = ShellTheme.Label("column " + column.ToString(CultureInfo.InvariantCulture), "", UiType.Label, colour, TextAnchor.UpperLeft);
            label.style.unityFontDefinition = ShellFonts.Code;
            label.style.whiteSpace = WhiteSpace.Pre;
            label.style.flexShrink = 0f;
            if (column == 0)
                label.style.marginLeft = Columns[0];
            if (column < 3)
                label.style.width = Columns[column + 1] - Columns[column];
            body.Add(label);
            return label;
        }

        /// <summary>Puts it up in the window's middle holding <paramref name="program"/>.</summary>
        public void Open(string program)
        {
            float scale = _popup.Layer.panel != null ? _popup.Layer.panel.scaledPixelsPerPoint : 1f;
            float wide = Screen.width / scale, tall = Screen.height / scale;
            var size = new Vector2(Mathf.Min(Width, wide - 2f * Margin), Mathf.Min(Height, tall - 2f * Margin));
            _popup.Open(new Vector2((wide - size.x) / 2f * scale, Screen.height - (tall - size.y) / 2f * scale), size);
            _text.SetValueWithoutNotify(program ?? "");
            ReadIt();
            ShellPanel.FocusAfterTheKey(_text, selectAll: true);   // so a paste is put in the example's place
            UiEscape.Opened(this);
        }

        /// <summary>The file picked, put in the field; or why it could not be read.</summary>
        public void Picked(IReadOnlyList<SourceFile> files)
        {
            if (!IsOpen || files == null || files.Count == 0)
                return;
            if (!files[0].WasRead)
                Say(files[0].Path + " could not be read, or is far too long for a program.", true);
            else if (files[0].Text.IndexOf('\0') >= 0)
                Say(files[0].Path + " is not text. Save the program from the assembler as hexadecimal text.", true);
            else
            {
                _text.value = files[0].Text;
                ReadIt();
                ShellPanel.FocusAfterTheKey(_text);
            }
        }

        /// <summary>LOAD AND RUN: loads the program and closes; one that is wrong stays, its line chosen.</summary>
        public void Load()
        {
            if (!IsOpen)
                return;
            string refused = _code.Error ?? _load(_text.value);
            if (refused == null)
            {
                Close();
                return;
            }
            Say(refused, true);
            if (_code.ErrorLine > 0)
                ChooseLine(_code.ErrorLine);
        }

        private void ChooseLine(int line)
        {
            string text = _text.value;
            int from = 0;
            for (int l = 1; l < line; l++)
            {
                int end = text.IndexOf('\n', from);
                if (end < 0)
                    break;
                from = end + 1;
            }
            int to = text.IndexOf('\n', from);
            _text.Focus();
            _text.SelectRange(to < 0 ? text.Length : to, from);
        }

        private void ReadIt()
        {
            _code = MachineCode.Read(_text.value);
            StringBuilder addresses = new StringBuilder(), words = new StringBuilder(), says = new StringBuilder(), troubles = new StringBuilder();
            foreach (MachineWord word in _code.Words)
            {
                addresses.Append(RiscVText.Address(word.Address)).Append('\n');
                words.Append(word.Word.ToString("x8", CultureInfo.InvariantCulture)).Append('\n');
                says.Append(word.Text).Append('\n');
                troubles.Append(word.Added ? "added, to end the program" : word.Trouble).Append('\n');
            }
            _addresses.text = addresses.ToString();
            _words.text = words.ToString();
            _says.text = says.ToString();
            _troubles.text = troubles.ToString();
            if (_code.Error != null)
                Say(_code.Error, _code.ErrorLine > 0);
            else
                Say(Count(_code.Given, "instruction") + (_code.Troubled == 0 ? "" : ", " + _code.Troubled.ToString(CultureInfo.InvariantCulture) +
                    " that will not run as written"), _code.Troubled > 0);
        }

        private static string Count(int count, string what) => count.ToString("N0", CultureInfo.InvariantCulture) + " " + what + (count == 1 ? "" : "s");

        private void Say(string what, bool wrong)
        {
            _status.text = what;
            _status.style.color = wrong ? _palette.Unknown : _palette.TextDim;
        }

        /// <summary>Shuts it, the run as it was.</summary>
        public void Close() => _popup?.Close();

        private void Awake() => UiEscape.Join(this);

        private void OnDestroy() => UiEscape.Leave(this);

        private void Update()
        {
            Keyboard keyboard = UiText.Keyboard;   // none while the field has the keys, which answers Escape itself
            if (IsOpen && keyboard != null && keyboard.escapeKey.wasPressedThisFrame && UiEscape.TryTake(this))
                Close();
        }
    }
}
