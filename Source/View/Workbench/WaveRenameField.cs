using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// RENAME on a row's menu (Part 9b-2b): a field holding the row's name, Enter giving the row or
    /// group the name typed -- an empty one gives a row its own back -- and a click off it, or Escape,
    /// leaving it as it was.
    /// </summary>
    /// <remarks>
    /// In the shell since Part 11b-3 (<see cref="ShellPopup"/>), over the docked panels, holding Escape as the menus do
    /// (<see cref="IHoldsEscape"/>): while the field has the keyboard it answers Enter and Escape itself, and letting it go
    /// by a click off it makes nothing (<see cref="ShellTheme.Field"/>'s <c>submitOnLeave</c>).
    /// </remarks>
    public sealed class WaveRenameField : MonoBehaviour, IHoldsEscape
    {
        /// <summary>The object's name, which the tests look for.</summary>
        public const string RootName = "Workbench rename";

        /// <summary>The name of the same field asking for a breakpoint's value (Part 9b-3).</summary>
        public const string BreakValueName = "Workbench break value";

        /// <summary>The name a block made from a selection is asked for under (Part 12b).</summary>
        public const string BlockNameName = "Workbench block name";

        /// <summary>The field a new code block's name is asked in (Part 12d).</summary>
        public const string CodeNameName = "Workbench code block name";

        /// <summary>The field a circuit's name is asked in, by FILE, NEW and RENAME (Part 15a).</summary>
        public const string CircuitNameName = "Workbench circuit name";

        /// <summary>What the name of the button under a field ends with, after the field's own.</summary>
        public const string DoesSuffix = " does";

        private const float Width = 320f, Pad = 12f, TitleHeight = 24f, FieldHeight = 38f;

        private ShellPopup _popup;
        private Label _title;
        private TextField _field;
        private UnityEngine.UIElements.Button _does;
        private Action<string> _onRename;

        /// <summary>Whether it is up.</summary>
        public bool IsOpen => _popup != null && _popup.IsOpen;

        /// <inheritdoc/>
        public bool HoldsEscapeNow => IsOpen || (_popup != null && _popup.ClosedFrame == Time.frameCount);

        /// <summary>The field it asks in: what a test types into.</summary>
        public TextField Field => _field;

        /// <summary>
        /// The field on <paramref name="shell"/>, shut, naming through <paramref name="onRename"/> -- or, named and titled
        /// otherwise, asking for any one line of text, as BREAK ON VALUE does; its component on a child of <paramref name="owner"/>.
        /// </summary>
        public static WaveRenameField Build(ShellPanel shell, Transform owner, SchematicPalette palette, Action<string> onRename,
            string name = RootName, string titleText = "RENAME", string placeholder = "empty for its own name")
        {
            var host = new GameObject(name);
            host.transform.SetParent(owner, false);
            var rename = host.AddComponent<WaveRenameField>();
            rename._onRename = onRename;
            rename._popup = new ShellPopup(shell, name, palette);

            rename._title = ShellTheme.Label("title", titleText, UiType.Caption, palette.TextDim);
            ShellTheme.Place(rename._title, Pad, Pad, Width - 2f * Pad, TitleHeight);
            ShellTheme.Ellipsis(rename._title);
            rename._popup.Panel.Add(rename._title);

            rename._field = ShellTheme.Field(name + " field", placeholder, palette, text => rename.Confirm(text), submitOnLeave: false);
            ShellTheme.Place(rename._field, Pad, Pad + 30f, Width - 2f * Pad, FieldHeight);
            rename._field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape)
                    rename.Close();
            });
            rename._popup.Panel.Add(rename._field);

            rename._does = ShellTheme.Button(name + DoesSuffix, "", palette, () => rename.Confirm(rename._field.value), UiType.Caption);
            ShellTheme.MarkPrimary(rename._does, true, palette);
            ShellTheme.Place(rename._does, Pad, Pad + 30f + FieldHeight + 8f, Width - 2f * Pad, FieldHeight);
            rename._popup.Panel.Add(rename._does);
            return rename;
        }

        /// <summary>
        /// Opens the field holding <paramref name="name"/>, its corner at <paramref name="screenPoint"/>, with
        /// the keyboard -- titled <paramref name="title"/> when it says what it is for each time, as SET does, and with a button
        /// under it saying <paramref name="does"/>, which does what Enter does, when that is given.
        /// </summary>
        public void Open(string name, Vector2 screenPoint, string title = null, string does = null)
        {
            if (title != null)
                _title.text = title;
            _popup.Open(screenPoint, new Vector2(Width, Pad + 30f + FieldHeight + (does != null ? 8f + FieldHeight : 0f) + Pad));
            _does.text = does ?? "";
            _does.style.display = does != null ? DisplayStyle.Flex : DisplayStyle.None;
            _field.SetValueWithoutNotify(name ?? "");
            // The frame after, its text all chosen: + CODE and MAKE BLOCK open it under the pointer, on their own click.
            ShellPanel.FocusAfterTheKey(_field, selectAll: true);
            UiEscape.Opened(this);
        }

        /// <summary>Gives the row <paramref name="name"/> and closes, as Enter does.</summary>
        public void Confirm(string name)
        {
            if (!IsOpen)
                return;
            Close();
            _onRename?.Invoke(name);
        }

        /// <summary>Shuts it, leaving the name as it was.</summary>
        public void Close() => _popup?.Close();

        private void Awake() => UiEscape.Join(this);

        private void OnDestroy() => UiEscape.Leave(this);

        private void Update()
        {
            // While the field has the keyboard it answers Escape and Enter itself; let go of, the popup does.
            Keyboard keyboard = UiText.Keyboard;
            if (!IsOpen || keyboard == null)
                return;

            if (keyboard.escapeKey.wasPressedThisFrame && UiEscape.TryTake(this))
                Close();
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                Confirm(_field.value);
        }
    }
}
