using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// The shell's builders (Part 11a): a label, a button with its key in a cap, a chip, a text field and a slider, in
    /// the workbench's own look -- the canvas's colours (<see cref="SchematicPalette"/>) and the game's sizes
    /// (<see cref="UiType"/>, <see cref="UiTheme.SizeOf"/>) -- as <c>WorkbenchPanel.CanvasButton</c> and its kin build
    /// them in uGUI. Every style is set here, in code: there is no USS to override it, so nothing in it is ever
    /// overridden, and no colour or size lives anywhere but the palette and <see cref="UiType"/>.
    /// </summary>
    public static class ShellTheme
    {
        /// <summary>The class every control carries -- something with clicks of its own -- which <see cref="ShellPanel.OverControlAt"/> looks for.</summary>
        public const string ControlClass = "shell-control";

        /// <summary>The class a label set in the bold face carries: which face its characters must be in.</summary>
        public const string BoldClass = "shell-bold";

        /// <summary>The class a key's cap beside a button carries, which SHORTCUT KEYS hides (<see cref="KeyCaps"/>).</summary>
        public const string KeyCapClass = "shell-key";

        /// <summary>The name of a field's quiet word shown while it is empty (<see cref="Placeholder"/>).</summary>
        public const string PlaceholderName = "placeholder";

        /// <summary>How wide an outlined control's edge is, and how round its corners: as the uGUI controls draw theirs.</summary>
        public const float EdgeWidth = 1.5f, Corner = 9f;

        /// <summary>A plain container, taking no clicks, placed absolutely at <paramref name="left"/>, <paramref name="top"/>.</summary>
        public static VisualElement Box(string name, float left, float top, float width, float height)
        {
            var box = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            Place(box, left, top, width, height);
            return box;
        }

        /// <summary>Places an element absolutely in its parent; a width or height under 0 is left to the element.</summary>
        public static void Place(VisualElement element, float left, float top, float width, float height)
        {
            element.style.position = Position.Absolute;
            element.style.left = left;
            element.style.top = top;
            if (width >= 0f)
                element.style.width = width;
            if (height >= 0f)
                element.style.height = height;
        }

        /// <summary>Places an element absolutely by its top-right corner, <paramref name="right"/> in from its parent's right.</summary>
        public static void PlaceRight(VisualElement element, float right, float top, float width, float height)
        {
            element.style.position = Position.Absolute;
            element.style.right = right;
            element.style.top = top;
            element.style.width = width;
            element.style.height = height;
        }

        /// <summary>A line of text at <paramref name="type"/>'s size in <paramref name="colour"/>, on one line, taking no clicks.</summary>
        public static Label Label(string name, string text, UiType type, Color colour, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            var label = new Label(text) { name = name, pickingMode = PickingMode.Ignore };
            Text(label, type, colour, align, bold);
            return label;
        }

        /// <summary>Sets an element's text in the shell's face at <paramref name="type"/>'s size.</summary>
        public static void Text(VisualElement element, UiType type, Color colour, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            element.style.unityFontDefinition = bold ? ShellFonts.Bold : ShellFonts.Regular;
            element.style.fontSize = UiTheme.SizeOf(type);
            element.style.color = colour;
            element.style.unityTextAlign = align;
            element.style.whiteSpace = WhiteSpace.NoWrap;
            element.style.marginLeft = element.style.marginRight = element.style.marginTop = element.style.marginBottom = 0f;
            element.style.paddingLeft = element.style.paddingRight = element.style.paddingTop = element.style.paddingBottom = 0f;

            // The bold face, never a bold style on top of it: UI Toolkit would thicken the bold face again.
            if (bold)
                element.AddToClassList(BoldClass);
        }

        /// <summary>Text already made, in the bold face or the regular.</summary>
        public static void Bold(VisualElement element, bool bold)
        {
            element.style.unityFontDefinition = bold ? ShellFonts.Bold : ShellFonts.Regular;
            element.RemoveFromClassList(BoldClass);
            if (bold)
                element.AddToClassList(BoldClass);
        }

        /// <summary>Cuts a line of text short with an ellipsis where it runs past its box.</summary>
        public static void Ellipsis(TextElement element)
        {
            element.style.overflow = Overflow.Hidden;
            element.style.textOverflow = TextOverflow.Ellipsis;
        }

        /// <summary>Gives an element a rounded edge of <paramref name="edge"/> round a fill of <paramref name="fill"/>: an outline that is the same on any ground.</summary>
        public static void Outline(VisualElement element, Color edge, Color fill, float width = EdgeWidth, float corner = Corner)
        {
            element.style.backgroundColor = fill;
            element.style.borderLeftColor = element.style.borderRightColor = element.style.borderTopColor = element.style.borderBottomColor = edge;
            element.style.borderLeftWidth = element.style.borderRightWidth = element.style.borderTopWidth = element.style.borderBottomWidth = width;
            element.style.borderTopLeftRadius = element.style.borderTopRightRadius = element.style.borderBottomLeftRadius = element.style.borderBottomRightRadius = corner;
        }

        /// <summary>
        /// A button as the workbench draws REPLAY: a thin outline round the ground, its caption in the text colour.
        /// It takes no keyboard focus -- a focused button would answer Space and Enter as well as the workbench's own keys
        /// -- and a test presses it with <see cref="ShellPanel.Submit"/>.
        /// </summary>
        public static Button Button(string name, string caption, SchematicPalette palette, Action clicked, UiType type = UiType.Body)
        {
            var button = new Button(clicked) { name = name, text = caption, focusable = false };
            button.AddToClassList(ControlClass);
            Text(button, type, palette.Text, TextAnchor.MiddleCenter);
            Outline(button, palette.Outline, palette.Ground);
            return button;
        }

        /// <summary>
        /// The one thing a screen asks for next -- CHECK, where a new student begins on the start page -- edged and captioned in
        /// the accent, the caption bold; or, not <paramref name="primary"/>, a button like the rest.
        /// </summary>
        public static void MarkPrimary(Button button, bool primary, SchematicPalette palette)
        {
            Outline(button, primary ? palette.Accent : palette.Outline, palette.Ground);
            button.style.color = primary ? palette.Accent : palette.Text;
            Bold(button, primary);
        }

        /// <summary>
        /// A button that destroys something or ends the session -- RESET PROGRESS and its answer, QUIT (5.1, Ahmad: "make it
        /// red") -- outlined and captioned in the colour the waves draw an x in, as every error is written; the caption taken
        /// toward the text as far as it must to read at 4.5:1 on the ground (<see cref="SchematicPalette.Legible"/>), which
        /// every look's x already does, so it is that colour itself today.
        /// </summary>
        public static void Destructive(Button button, SchematicPalette palette)
        {
            Outline(button, palette.Unknown, palette.Ground);
            button.style.color = palette.Legible(palette.Unknown, palette.Ground);
        }

        /// <summary>The name of the bar under a control chosen of several (<see cref="MarkChosen"/>).</summary>
        public const string ChosenMarkName = "chosen";

        /// <summary>
        /// A control chosen of several -- a transcript filter, the part in hand -- shown so: its caption in the accent, the rest
        /// in the text colour, and a bar of the accent under its caption, as the dock's tab has its underline. Never by colour
        /// alone (WCAG 1.4.1, Part 16d's sweep): the accent against the text was the only mark, 1.06:1 in Classic. The bar is a
        /// child of the control's own, so a light put on its edge (the tutorial's) and taken off again leaves it be.
        /// </summary>
        public static void MarkChosen(VisualElement control, bool chosen, SchematicPalette palette)
        {
            control.style.color = chosen ? palette.Accent : palette.Text;
            VisualElement bar = UQueryExtensions.Q(control, ChosenMarkName);
            if (bar == null)
            {
                if (!chosen)
                    return;
                bar = new VisualElement { name = ChosenMarkName, pickingMode = PickingMode.Ignore };
                bar.style.position = Position.Absolute;
                bar.style.left = bar.style.right = 10f;
                bar.style.bottom = 4f;
                bar.style.height = 2f;
                control.Add(bar);
            }

            bar.style.backgroundColor = palette.Accent;
            bar.style.display = chosen ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>A small chip in the canvas's colours: its edge, and its fill inside.</summary>
        public static VisualElement Chip(string name, SchematicPalette palette)
        {
            var chip = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            Outline(chip, palette.ChipEdge, palette.Chip);
            return chip;
        }

        /// <summary>
        /// A key's cap, <paramref name="key"/> in it, sized as the game sizes one (<see cref="UiTheme.KeyCapWidth"/>), taking no
        /// clicks; hidden with SHORTCUT KEYS (<see cref="KeyCaps"/>) unless it is <paramref name="always"/> -- the keyboard
        /// map's, which is there to list them.
        /// </summary>
        public static VisualElement KeyCap(string key, SchematicPalette palette, bool always = false)
        {
            VisualElement cap = Chip("key", palette);
            if (!always)
            {
                cap.AddToClassList(KeyCapClass);
                cap.visible = KeyCaps.Shown;
            }

            cap.style.width = UiTheme.KeyCapWidth(key);
            cap.style.height = UiTheme.ControlsHeight;
            cap.style.position = Position.Absolute;
            Label label = Label("key", key, UiTheme.KeyCapType, palette.TextDim, TextAnchor.MiddleCenter);
            label.style.flexGrow = 1f;
            cap.Add(label);
            return cap;
        }

        /// <summary>How tall a cap over a button is, and what is left between the two: the row over the buttons is 31 units off.</summary>
        private const float CapOverHeight = 18f, CapOverGap = 6f;

        /// <summary>
        /// A button's key in a cap just over it, smaller than one beside a button: at that one's size it filled the room between
        /// the header's buttons and the controls', and read as a third row squeezed between the two.
        /// </summary>
        public static void KeyOver(VisualElement button, float buttonWidth, string key, SchematicPalette palette)
        {
            VisualElement cap = KeyCap(key, palette);
            float width = UiTheme.TextWidth(key, UiType.Caption) + 2f * UiTheme.KeyCapPad;
            cap.Q<Label>().style.fontSize = UiTheme.SizeOf(UiType.Caption);
            cap.style.width = width;
            cap.style.height = CapOverHeight;
            cap.style.left = (buttonWidth - width) * 0.5f - EdgeWidth;
            cap.style.top = -(CapOverHeight + CapOverGap) - EdgeWidth;
            button.Add(cap);
        }

        /// <summary>A button's key in a cap just left of it, for one with no room over it.</summary>
        public static void KeyBeside(VisualElement button, float buttonHeight, string key, SchematicPalette palette)
        {
            VisualElement cap = KeyCap(key, palette);
            cap.style.left = -(UiTheme.KeyCapWidth(key) + 6f) - EdgeWidth;
            cap.style.top = (buttonHeight - UiTheme.ControlsHeight) * 0.5f - EdgeWidth;
            button.Add(cap);
        }

        /// <summary>A button's key in a cap just right of it: FASTER's, whose pair has its key on the left.</summary>
        public static void KeyAfter(VisualElement button, float buttonWidth, float buttonHeight, string key, SchematicPalette palette)
        {
            VisualElement cap = KeyCap(key, palette);
            cap.style.left = buttonWidth + 6f - EdgeWidth;
            cap.style.top = (buttonHeight - UiTheme.ControlsHeight) * 0.5f - EdgeWidth;
            button.Add(cap);
        }

        // -----------------------------------------------------------------
        // A text field
        // -----------------------------------------------------------------

        private sealed class Finished
        {
            public int Frame = -1;
        }

        private static readonly ConditionalWeakTable<VisualElement, Finished> FinishedOn = new ConditionalWeakTable<VisualElement, Finished>();

        /// <summary>
        /// A field's record, made by a constructor called here. Never <c>GetOrCreateValue</c>: it makes the value by
        /// reflection, and the browser build's managed stripping took the constructor it needed -- Enter threw in the
        /// browser, the field never let go, and Space was typed into RUN TO (the Part 11a smoke test).
        /// </summary>
        private static Finished RecordOf(VisualElement field) => FinishedOn.GetValue(field, _ => new Finished());

        /// <summary>
        /// A single-line text field in the canvas's colours: an outlined box, the text, and a quiet
        /// <paramref name="placeholder"/> while it is empty -- a label of its own, since no theme draws UI Toolkit's in a
        /// colour of its own. Enter calls <paramref name="submitted"/> with what was typed, and so does letting it go by a
        /// click elsewhere, as the TextMesh Pro field did; Escape puts back what it held when it was clicked into.
        /// **Its value is what it shows, a keystroke at a time** (not delayed): a field that commits only on Enter had
        /// committed nothing when Enter was read, and in the browser RUN TO was never set (the Part 11a smoke test). **Enter and Escape let the field go a
        /// frame later** (<see cref="ShellPanel"/>, <see cref="FinishedBefore"/>): while it is focused the game's keys are
        /// off (<see cref="UiText"/>), so the press that finished it is the field's alone, where letting it go at once
        /// would hand that same Escape to the workbench and close it as well. **A field of a form** (the inspector's bar,
        /// Part 11b) is not submitted by letting it go -- <paramref name="submitOnLeave"/> false: what is typed in it waits
        /// for Enter or APPLY, with the form's other fields. **A search field keeps the keyboard after Enter**
        /// (<paramref name="releaseOnEnter"/> false, the + SIGNAL list's, Part 11b-3), for the next thing to be typed.
        /// </summary>
        public static TextField Field(string name, string placeholder, SchematicPalette palette, Action<string> submitted,
            bool submitOnLeave = true, UiType type = UiType.Body, bool releaseOnEnter = true)
        {
            var field = new TextField { name = name };
            field.AddToClassList(ControlClass);
            // Deprecated for the USS variables --unity-cursor-color and --unity-selection-color; the shell has no USS by
            // design (ShellRulesTests), and with no theme a caret would otherwise be drawn in no colour of the palette's.
            // The selection takes it; the caret did not, in the browser, where no field showed one (2026-10-28) -- so UI
            // Toolkit's own is put out, and the shell draws one (Caret, below).
#pragma warning disable CS0618
            Color none = palette.Text;
            none.a = 0f;
            field.textSelection.cursorColor = none;
            Color selection = palette.Accent;
            selection.a = 0.35f;
            field.textSelection.selectionColor = selection;
#pragma warning restore CS0618
            field.style.marginLeft = field.style.marginRight = field.style.marginTop = field.style.marginBottom = 0f;

            // A browser on a computer types on its keyboard, not a phone's on-screen one (Part 15g). Otherwise UI Toolkit
            // edits the field as on a phone, polls the on-screen keyboard a tenth of a second apart and lets the field go
            // while it is not up -- on a computer, always: the shell gave it back a frame later, so every field flickered,
            // its placeholder on and off, and showed no caret. Found with a focus log in the browser (2026-10-28).
            if (!Application.isMobilePlatform)
                field.hideSoftKeyboard = true;

            VisualElement input = field.Q(className: TextField.inputUssClassName) ?? field;
            Outline(input, palette.ChipEdge, palette.Chip, EdgeWidth, 6f);
            input.style.flexGrow = 1f;
            input.style.paddingLeft = input.style.paddingRight = 10f;
            input.style.paddingTop = input.style.paddingBottom = 0f;
            input.style.marginLeft = input.style.marginRight = input.style.marginTop = input.style.marginBottom = 0f;
            foreach (VisualElement part in new[] { field, input })
            {
                part.style.unityFontDefinition = ShellFonts.Regular;
                part.style.fontSize = UiTheme.SizeOf(type);
                part.style.color = palette.Text;
                part.style.unityTextAlign = TextAnchor.MiddleLeft;
            }

            // The text itself, as tall as the box, so what is typed sits in its middle: the theme the shell has none of
            // is what stretches it (the inspector's bar, Part 11b-2, showed every value at the top of its field).
            foreach (TextElement text in input.Query<TextElement>().ToList())
            {
                text.style.flexGrow = 1f;
                text.style.unityTextAlign = TextAnchor.MiddleLeft;
                text.style.marginTop = text.style.marginBottom = 0f;
                text.style.paddingTop = text.style.paddingBottom = 0f;
            }

            Label hint = Label(PlaceholderName, placeholder, type, palette.Muted);
            Place(hint, 10f + EdgeWidth, 0f, -1f, -1f);
            hint.style.bottom = 0f;
            input.Add(hint);
            void ShowHint()
            {
                bool focused = field.panel?.focusController?.focusedElement is VisualElement f && (f == field || field.Contains(f));
                hint.style.display = string.IsNullOrEmpty(field.text) && !focused ? DisplayStyle.Flex : DisplayStyle.None;
            }
            field.RegisterCallback<FocusInEvent>(_ => ShowHint());
            field.RegisterCallback<FocusOutEvent>(_ => ShowHint());
            field.RegisterValueChangedCallback(_ => ShowHint());
            field.RegisterCallback<GeometryChangedEvent>(_ => ShowHint());
            Caret(field, input, palette, type);

            // What it held when it was clicked into, for Escape to put back; and whether Escape asked for that.
            string held = "";
            bool cancelled = false;
            field.RegisterCallback<FocusInEvent>(_ =>
            {
                held = field.value;
                cancelled = false;
            });
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (cancelled)
                    field.SetValueWithoutNotify(held);
                else if (submitOnLeave && field.value != held)
                    submitted?.Invoke(field.value);
                held = field.value;
                cancelled = false;
            });

            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    if (releaseOnEnter)
                        RecordOf(field).Frame = Time.frameCount;
                    submitted?.Invoke(field.value);
                    held = field.value;   // as the submission left it, so letting go does not submit it again
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    RecordOf(field).Frame = Time.frameCount;
                    cancelled = true;
                }
                else if (e.keyCode == KeyCode.Tab)
                    RecordOf(field).Frame = Time.frameCount;   // the page moves on to the next control (App/page/keys.js): let go as by a click there
            }, TrickleDown.TrickleDown);
            return field;
        }

        /// <summary>The name of the bar a field draws where the next letter typed goes.</summary>
        public const string CaretName = "Shell caret";

        /// <summary>How long the caret is shown, then hidden, as it blinks, in seconds.</summary>
        public const float CaretBlink = 0.53f;

        /// <summary>
        /// The bar where the next letter typed goes (Part 15g): in the text colour, a line of the field's text tall, blinking on
        /// the view's clock (<see cref="ViewTime"/>) while the field has the keyboard and nothing in it is chosen, and shown
        /// from the moment the caret moves, as a text editor's is. UI Toolkit's own is put out (<see cref="Field"/>): in the
        /// browser no field showed one. Its check runs only while the field has the keyboard, started and paused with its
        /// focus (the 15g-1 review: it ran for every field).
        /// </summary>
        private static void Caret(TextField field, VisualElement input, SchematicPalette palette, UiType type)
        {
            TextElement text = input.Q<TextElement>();
            if (text == null)
                return;

            var caret = new VisualElement { name = CaretName, pickingMode = PickingMode.Ignore };
            caret.style.position = Position.Absolute;
            caret.style.width = 1.5f;
            caret.style.backgroundColor = palette.Text;
            caret.style.display = DisplayStyle.None;
            text.Add(caret);

            float height = Mathf.Round(UiTheme.SizeOf(type) * 1.25f);
            int movedAt = -1;
            float since = 0f;
            IVisualElementScheduledItem blink = caret.schedule.Execute(() =>
            {
                bool focused = field.panel?.focusController?.focusedElement is VisualElement f && (f == field || field.Contains(f));
                if (!focused || field.cursorIndex != field.selectIndex)
                {
                    caret.style.display = DisplayStyle.None;
                    movedAt = -1;
                    return;
                }

                if (field.cursorIndex != movedAt)
                {
                    movedAt = field.cursorIndex;
                    since = ViewTime.Now;
                }
                // An empty field's caret is at the text's start, measured from nothing: in the browser an empty field showed no
                // caret until something was typed (Ahmad, 2026-10-28), where measuring the cursor in no text gave no place for it.
                // And never a place that is not a number, nor a text that has collapsed to nothing for its height.
                float x = 0f;
                if (!string.IsNullOrEmpty(field.text))
                {
#pragma warning disable CS0618
                    x = field.textSelection.cursorPosition.x;
#pragma warning restore CS0618
                    if (float.IsNaN(x) || float.IsInfinity(x))
                        x = 0f;
                }
                float tall = text.layout.height > 1f ? text.layout.height : input.layout.height;
                if (float.IsNaN(tall))
                    tall = height;
                caret.style.left = Mathf.Round(x);
                caret.style.top = Mathf.Round((tall - height) / 2f);
                caret.style.height = height;
                bool on = ((ViewTime.Now - since) % (2f * CaretBlink)) < CaretBlink;   // pinned in the reference shots, so it holds still there
                caret.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                // Every frame while the field has the keyboard: on a 50 ms timer of real time the caret lagged behind what was
                // typed, and a test's driven frames, quicker than that, found it where it had been (2026-10-29).
            }).Every(0);
            blink.Pause();
            field.RegisterCallback<FocusInEvent>(_ => blink.Resume());
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                blink.Pause();
                caret.style.display = DisplayStyle.None;
                movedAt = -1;
            });
        }

        /// <summary>
        /// A field of many lines in the code's face, drawn as <see cref="Field"/> draws one line: Enter is a new line in it, the
        /// page scrolls it and draws its caret, and what it holds is read from its value. Tab lets it go; Escape is its owner's to answer.
        /// </summary>
        public static TextField Area(string name, SchematicPalette palette, UiType type = UiType.Body)
        {
            var field = new TextField { name = name, multiline = true };
            field.AddToClassList(ControlClass);
            Color selection = palette.Accent;
            selection.a = 0.35f;
#pragma warning disable CS0618
            field.textSelection.selectionColor = selection;
#pragma warning restore CS0618
            VisualElement input = field.Q(className: TextField.inputUssClassName) ?? field;
            Outline(input, palette.ChipEdge, palette.Ground, EdgeWidth, 6f);
            input.style.flexGrow = 1f;
            input.style.paddingLeft = 12f;
            input.style.paddingRight = 4f;
            input.style.paddingTop = input.style.paddingBottom = 8f;
            foreach (VisualElement part in new[] { field, input })
            {
                part.style.unityFontDefinition = ShellFonts.Code;
                part.style.fontSize = UiTheme.SizeOf(type);
                part.style.color = palette.Text;
                part.style.unityTextAlign = TextAnchor.UpperLeft;
            }
            foreach (TextElement text in input.Query<TextElement>().ToList())
                text.style.flexGrow = 1f;
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Tab)
                    RecordOf(field).Frame = Time.frameCount;   // let go, as one line's is
            }, TrickleDown.TrickleDown);
            return field;
        }

        /// <summary>Sets the quiet word a field shows while it is empty.</summary>
        public static void Placeholder(TextField field, string text)
        {
            Label hint = field?.Q<Label>(PlaceholderName);
            if (hint != null)
                hint.text = text;
        }

        /// <summary>Whether <paramref name="field"/> was finished with Enter or Escape and is still to be let go (<see cref="FinishedBefore"/>), asking nothing of it.</summary>
        public static bool Finishing(TextField field) => field != null && FinishedOn.TryGetValue(field, out Finished finished) && finished.Frame >= 0;

        /// <summary>Whether <paramref name="focused"/>, or the field it is inside, was finished with Enter or Escape before frame <paramref name="frame"/>.</summary>
        public static bool FinishedBefore(VisualElement focused, int frame)
        {
            for (VisualElement e = focused; e != null; e = e.parent)
            {
                if (e is TextField && FinishedOn.TryGetValue(e, out Finished finished) && finished.Frame >= 0 && finished.Frame < frame)
                {
                    finished.Frame = -1;
                    return true;
                }
            }

            return false;
        }

        // -----------------------------------------------------------------
        // A slider
        // -----------------------------------------------------------------

        /// <summary>The time slider as the reference draws it: the playhead's colour up to the moment, an outline's grey after, a round thumb in the text colour.</summary>
        public static ShellSlider Slider(string name, SchematicPalette palette, float handle = UiTheme.SliderHandle) =>
            new ShellSlider(name, palette, handle);
    }

    /// <summary>
    /// A slider through the run (Part 11a): a track, the fill up to the value and a round thumb on it, made of plain
    /// elements so that no theme has to draw it. A press or a drag on it moves the value, and says so; setting it from
    /// the run does not.
    /// </summary>
    public sealed class ShellSlider : VisualElement
    {
        private readonly VisualElement _track, _fill, _thumb;
        private float _value, _low, _high = 1f;
        private int _dragging = -1;

        /// <summary>A press or a drag moved the value: what it moved it to.</summary>
        public event Action<float> Changed;

        /// <summary>The press or the drag let go: what a setting writes out once, where every step of it was applied (Part 15g).</summary>
        public event Action Released;

        /// <summary>The knob's width: <see cref="UiTheme.SliderHandle"/>, or smaller where asked (the circuit's zoom, Part 15h-4d).</summary>
        private readonly float _handle;

        public ShellSlider(string name, SchematicPalette palette, float handle = UiTheme.SliderHandle)
        {
            this.name = name;
            AddToClassList(ShellTheme.ControlClass);
            focusable = false;

            _handle = handle;
            float half = _handle * 0.5f;
            _track = Bar("track", palette.Outline, half);
            _fill = Bar("fill", palette.Playhead, half);
            _fill.style.right = StyleKeyword.Auto;

            _thumb = new VisualElement { name = "thumb", pickingMode = PickingMode.Ignore };
            _thumb.style.position = Position.Absolute;
            _thumb.style.width = _thumb.style.height = _handle;
            _thumb.style.top = new Length(50f, LengthUnit.Percent);
            _thumb.style.marginTop = -half;
            _thumb.style.backgroundColor = palette.Text;
            _thumb.style.borderTopLeftRadius = _thumb.style.borderTopRightRadius = _thumb.style.borderBottomLeftRadius = _thumb.style.borderBottomRightRadius = half;
            Add(_thumb);

            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            // A drag lost rather than ended -- a cancelled touch or pen, the capture taken -- ends it too, or a pointer
            // later only passing over would go on dragging (the review of the zoom controls).
            RegisterCallback<PointerCancelEvent>(e => Ended(e.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(e => Ended(e.pointerId));
            RegisterCallback<GeometryChangedEvent>(_ => Layout());
        }

        private VisualElement Bar(string barName, Color colour, float inset)
        {
            var bar = new VisualElement { name = barName, pickingMode = PickingMode.Ignore };
            bar.style.position = Position.Absolute;
            bar.style.left = inset;
            bar.style.right = inset;
            bar.style.height = UiTheme.SliderTrack;
            bar.style.top = new Length(50f, LengthUnit.Percent);
            bar.style.marginTop = -UiTheme.SliderTrack * 0.5f;
            bar.style.backgroundColor = colour;
            Add(bar);
            return bar;
        }

        public float value
        {
            get => _value;
            set => Set(value, true);
        }

        public float lowValue
        {
            get => _low;
            set { _low = value; Layout(); }
        }

        public float highValue
        {
            get => _high;
            set { _high = value; Layout(); }
        }

        /// <summary>
        /// Whether the value keeps to whole numbers, the thumb with it, as uGUI's slider does: Settings' frame
        /// cap, whose thumb otherwise rested between two stops while the readout named one (the 15g-2 review).
        /// </summary>
        public bool wholeNumbers { get; set; }

        /// <summary>Moves the value without saying so: the run moving on.</summary>
        public void SetValueWithoutNotify(float to) => Set(to, false);

        private void Set(float to, bool notify)
        {
            to = Mathf.Clamp(to, _low, Mathf.Max(_low, _high));
            if (wholeNumbers)
                to = Mathf.Round(to);
            if (Mathf.Approximately(to, _value) && !notify)
                return;
            _value = to;
            Layout();
            if (notify)
                Changed?.Invoke(to);
        }

        /// <summary>How far along the track a point of the panel is, as a value.</summary>
        private float ValueAt(Vector2 local)
        {
            float half = _handle * 0.5f, width = Mathf.Max(1f, layout.width - 2f * half);
            return Mathf.Lerp(_low, _high, Mathf.Clamp01((local.x - half) / width));
        }

        private void Layout()
        {
            float half = _handle * 0.5f, width = Mathf.Max(0f, layout.width - 2f * half);
            float along = _high > _low ? Mathf.Clamp01((_value - _low) / (_high - _low)) : 0f;
            _fill.style.width = width * along;
            _thumb.style.left = width * along;
        }

        private void OnDown(PointerDownEvent e)
        {
            if (e.button != 0)
                return;
            _dragging = e.pointerId;
            this.CapturePointer(e.pointerId);
            Set(ValueAt(e.localPosition), true);
            e.StopPropagation();
        }

        private void OnMove(PointerMoveEvent e)
        {
            if (e.pointerId == _dragging)
                Set(ValueAt(e.localPosition), true);
        }

        private void OnUp(PointerUpEvent e) => Ended(e.pointerId);

        private void Ended(int pointer)
        {
            if (pointer != _dragging)
                return;
            _dragging = -1;
            if (this.HasPointerCapture(pointer))
                this.ReleasePointer(pointer);
            Released?.Invoke();
        }

        /// <summary>Whether a pointer is dragging the knob now: derived from the drag, never a flag kept beside it.</summary>
        public bool Dragging => _dragging >= 0;
    }
}
