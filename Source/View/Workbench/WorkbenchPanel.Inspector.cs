using System.Collections.Generic;
using System.Globalization;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;
using BoardPoint = BitSorter.Board.Point;
using Project = BitSorter.Board.Project;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// The inspector: what is selected on the circuit, in one place -- **the side panel**, its title, every field two to a
    /// row, APPLY and REVERT, and what it is in words. **With the side panel folded it is a card over the circuit**, up only
    /// while one thing is selected, at the side of the window away from it: the circuit's window never changes size with the
    /// selection, so nothing under the pointer moves (Ahmad, 2026-12-25: more room for the circuit). Until then a bar across
    /// the window held the same fields and the side panel some of them again, and both said "nothing selected" most of the time.
    /// </summary>
    /// <remarks>
    /// - **It follows the selection**: one part or one wire selected is inspected; nothing, or more than one, is said in
    ///   the panel's title. A double-click on a part or a wire, or Enter with one selected, puts the keyboard in its first
    ///   field.
    /// - **It is a form**: what is typed in its fields waits for Enter in any of them, or APPLY, and is made as one
    ///   step, so fields that only make sense together -- a register made wider and given a wider reset value -- are
    ///   made together. REVERT puts the fields back.
    /// - **The document is still the judge** (<see cref="Inspector.Apply"/>): a refusal is written under the title, in the
    ///   document's words, in the text's colour, until the next thing is made, and what was typed is kept.
    /// - **It scrolls** where it is taller than its room: a register's fields and words in a laptop's window.
    /// </remarks>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>The inspector's pieces' names, which the tests look for.</summary>
        public const string InspectorApplyName = "Workbench inspector apply",
            InspectorRevertName = "Workbench inspector revert";

        /// <summary>The inspector's field of this key (<see cref="InspectorField.Key"/>).</summary>
        public static string InspectorFieldName(string key) => "Workbench inspector " + key;

        /// <summary>A field's height, its label's over it, the gap round both, and the buttons' height.</summary>
        private const float FieldHeight = 30f, FieldLabelHeight = 18f, FieldGap = 8f, InspectorButtonHeight = 32f, SaysLine = 19f;

        /// <summary>How far under the circuit window's top strip and in from its sides the card stands.</summary>
        private const float CardInset = 10f, CardTop = 46f;

        private ScrollView _inspectorScroll;
        private VisualElement _inspectorBody;
        private Label _barTitle, _barSays;
        private ShellButton _applyButton, _revertButton;
        private readonly List<(InspectorField Field, TextField Input)> _barInputs = new List<(InspectorField, TextField)>();

        /// <summary>What is inspected now, and what it was read from: the document, the one thing selected, and how many are.</summary>
        private Inspection _inspection;
        private Project _inspectedProject;
        private CanvasTarget _inspectedTarget;
        private int _inspectedParts = -1, _inspectedWires = -1;
        private string _refusal;

        /// <summary>How tall what the inspector shows is, and the card: whether it is up, and which side of the window it is on.</summary>
        private float _inspectorTall;
        private bool _cardUp, _cardLeft;

        /// <summary>How much of the window's foot a hint's strip took when the card was placed.</summary>
        private float _cardFoot;

        /// <summary>What the inspector shows; null with nothing, or more than one thing, selected.</summary>
        public Inspection Inspection => _inspection;

        /// <summary>What the last edit from the inspector was refused with, as the inspector shows it; null when nothing was.</summary>
        public string InspectorRefusal => _refusal;

        /// <summary>What the inspector's title says now: the part or the wire, or what is selected when it is not one thing.</summary>
        public string InspectorTitle => _barTitle?.text;

        /// <summary>What each of the inspector's fields holds now, by key.</summary>
        public Dictionary<string, string> InspectorTyped()
        {
            var typed = new Dictionary<string, string>();
            foreach ((InspectorField field, TextField input) in _barInputs)
                typed[field.Key] = input.value;
            return typed;
        }

        /// <summary>Puts <paramref name="text"/> in the field of <paramref name="key"/>, as typing would; false for no such field.</summary>
        public bool InspectorType(string key, string text)
        {
            foreach ((InspectorField field, TextField input) in _barInputs)
            {
                if (field.Key != key)
                    continue;
                input.value = text;
                return true;
            }

            return false;
        }

        // -----------------------------------------------------------------
        // Building
        // -----------------------------------------------------------------

        private void BuildInspector(SchematicPalette palette)
        {
            _inspectorScroll = new ScrollView(ScrollViewMode.Vertical) { name = "inspector scroll" };
            _inspectorScroll.style.position = Position.Absolute;
            _inspectorScroll.style.left = _inspectorScroll.style.right = _inspectorScroll.style.top = 0f;
            _inspectorScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _inspectorScroll.contentViewport.style.overflow = Overflow.Hidden;
            _sidePanel.Add(_inspectorScroll);
            _inspectorBody = new VisualElement { name = "inspector", pickingMode = PickingMode.Ignore };
            _inspectorBody.style.flexShrink = 0f;
            _inspectorScroll.Add(_inspectorBody);
            ShowInspection(null, 0, 0);
        }

        // -----------------------------------------------------------------
        // Following the selection
        // -----------------------------------------------------------------

        /// <summary>
        /// The inspector read again, if the document or the selection has changed since they were last read:
        /// the one thing selected, or what is selected when it is not one thing.
        /// </summary>
        private void RefreshInspector()
        {
            if (_editor == null || _session == null || _inspectorBody == null)
                return;

            CanvasTarget single = _editor.Single;
            int parts = _editor.Selection.Parts.Count, wires = _editor.Selection.Wires.Count;
            if (ReferenceEquals(_inspectedProject, _session.Project) && single.Equals(_inspectedTarget) && parts == _inspectedParts &&
                wires == _inspectedWires)
            {
                return;
            }

            _inspectedProject = _session.Project;
            _inspectedTarget = single;
            _inspectedParts = parts;
            _inspectedWires = wires;
            _refusal = null;
            ShowInspection(single.Kind == CanvasTargetKind.Nothing ? null
                    : BitSorter.ViewModel.Inspector.Of(_session.DrawnProject, _session.Module, single, _session.ShowsDrawingOfCode ? _session.DescribePart : (System.Func<int, string>)null,
                        _session.ShowsDrawingOfCode ? _session.LineOfPart : (System.Func<int, int>)null, _session.CommentOfPart),
                parts, wires);
        }

        /// <summary>The inspector made for <paramref name="inspection"/>; with none, what is selected says so.</summary>
        private void ShowInspection(Inspection inspection, int parts, int wires)
        {
            SchematicPalette palette = SchematicPalette.Current;
            _inspection = inspection;
            _inspectorBody.Clear();
            _barInputs.Clear();
            _setting = null;
            _settingControl = null;
            _applyButton = _revertButton = null;

            bool one = inspection != null, none = !one && parts + wires == 0;
            _barTitle = ShellTheme.Label("title", one ? inspection.Title : none ? "NOTHING SELECTED" : SelectedText(parts, wires), UiType.Label,
                none ? palette.TextDim : palette.Text, TextAnchor.MiddleLeft, bold: true);
            ShellTheme.Ellipsis(_barTitle);
            _inspectorBody.Add(_barTitle);
            // On the drawing of code a part or a wire is the code's, with nothing here to change (Part 15h-4): it says so,
            // where it said to click one thing alone with one thing selected (the GATES browser check).
            _barSays = ShellTheme.Label("says", one ? inspection.Says
                : none ? InsideText() ?? "Click a part or a wire to change it here."
                : _session.Locked ? WorkbenchSession.LockedRefusal
                : _session.ShowsGatesOfCode ? WorkbenchSession.GatesRefusal
                : "One thing at a time is inspected: click one alone to see it here.", UiType.Caption, palette.TextDim);
            _barSays.style.whiteSpace = WhiteSpace.Normal;
            _inspectorBody.Add(_barSays);

            if (one)
            {
                // An input's value comes first: what a student selects one to change.
                _settingControl = InputControl(inspection.Part, ShellLayout.SideWidth - 2f * PanelPad);
                if (_settingControl != null)
                    _inspectorBody.Add(_settingControl);

                foreach (InspectorField field in inspection.Fields)
                {
                    TextField input = ShellTheme.Field(InspectorFieldName(field.Key), field.Hint, palette, _ => InspectorApply(),
                        submitOnLeave: false, type: UiType.Caption);
                    input.SetValueWithoutNotify(field.Text);
                    _inspectorBody.Add(ShellTheme.Label("label " + field.Key, field.Label, UiType.Micro, palette.TextDim));
                    _inspectorBody.Add(input);
                    _barInputs.Add((field, input));
                }

                _applyButton = ShellTheme.Button(InspectorApplyName, "APPLY", palette, InspectorApply, UiType.Caption);
                _revertButton = ShellTheme.Button(InspectorRevertName, "REVERT", palette, InspectorRevert, UiType.Caption);
                _inspectorBody.Add(_applyButton);
                _inspectorBody.Add(_revertButton);

                // A block's steps inside it, as a double-click on it does (Part 12a).
                _stepInside = null;
                if (IsBlock(inspection.Part))
                {
                    int part = inspection.Part;
                    _stepInside = ShellTheme.Button(StepInsideName, "STEP INSIDE", palette, () => StepInto(part), UiType.Caption);
                    _inspectorBody.Add(_stepInside);
                }
            }

            LayInspector();
            PickCardSide();
            PlaceInspector();
        }

        private ShellButton _stepInside;

        private static string SelectedText(int parts, int wires)
        {
            string Count(int n, string one, string many) => n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
            if (wires == 0)
                return Count(parts, "PART", "PARTS") + " SELECTED";
            if (parts == 0)
                return Count(wires, "WIRE", "WIRES") + " SELECTED";
            return Count(parts, "PART", "PARTS") + " AND " + Count(wires, "WIRE", "WIRES") + " SELECTED";
        }

        /// <summary>The refusal under the title, in the text's colour, until the next thing is made; else what is inspected is, at the foot.</summary>
        private void ShowSays()
        {
            SchematicPalette palette = SchematicPalette.Current;
            SetText(_barSays, _refusal ?? _inspection?.Says ?? "");
            _barSays.style.color = _refusal != null ? palette.Text : palette.TextDim;
            LayInspector();
            PlaceInspector();
        }

        /// <summary>
        /// Everything in the inspector, down a column as wide as the side panel: the title, the fields two to a row -- a name
        /// and a comment a row each -- the buttons, and the words. A refusal stands right under the title, where it is seen
        /// however little of the panel is.
        /// </summary>
        private void LayInspector()
        {
            float inside = ShellLayout.SideWidth - 2f * PanelPad, half = (inside - FieldGap) * 0.5f, y = 8f;
            ShellTheme.Place(_barTitle, PanelPad, y, inside, 24f);
            y += 24f + 4f;

            float says = UiTheme.Lines(_barSays.text, inside - 4f, UiType.Caption).Count * SaysLine;
            bool saysFirst = _refusal != null || _inspection == null;
            if (saysFirst)
            {
                ShellTheme.Place(_barSays, PanelPad, y, inside, says);
                y += says + FieldGap;
            }

            if (_settingControl != null)
            {
                ShellTheme.Place(_settingControl, PanelPad, y, inside, InputControlHeight);
                y += InputControlHeight + FieldGap;
            }

            bool right = false;
            for (int i = 0; i < _barInputs.Count; i++)
            {
                (InspectorField field, TextField input) = _barInputs[i];
                bool whole = field.Key == "name" || field.Key == "comment";
                if (right && whole)
                {
                    y += FieldLabelHeight + FieldHeight + FieldGap;
                    right = false;
                }
                float x = PanelPad + (right ? half + FieldGap : 0f), wide = whole ? inside : half;
                ShellTheme.Place(_inspectorBody.Q<Label>("label " + field.Key), x, y, wide, FieldLabelHeight);
                ShellTheme.Place(input, x, y + FieldLabelHeight, wide, FieldHeight);
                right = !whole && !right;
                if (!right)
                    y += FieldLabelHeight + FieldHeight + FieldGap;
            }
            if (right)
                y += FieldLabelHeight + FieldHeight + FieldGap;

            if (_applyButton != null)
            {
                ShellTheme.Place(_applyButton, PanelPad, y, half, InspectorButtonHeight);
                ShellTheme.Place(_revertButton, PanelPad + half + FieldGap, y, half, InspectorButtonHeight);
                y += InspectorButtonHeight + FieldGap;
                if (_stepInside != null)
                {
                    ShellTheme.Place(_stepInside, PanelPad, y, inside, InspectorButtonHeight);
                    y += InspectorButtonHeight + FieldGap;
                }
            }

            if (!saysFirst && !string.IsNullOrEmpty(_barSays.text))
            {
                ShellTheme.Place(_barSays, PanelPad, y, inside, says);
                y += says + FieldGap;
            }

            _inspectorTall = y;
            _inspectorBody.style.height = y;
        }

        // -----------------------------------------------------------------
        // Where it stands: the side panel, or a card over the circuit
        // -----------------------------------------------------------------

        /// <summary>Whether the inspector is up as a card over the circuit, the side panel being folded.</summary>
        public bool InspectorCardUp => _cardUp;

        /// <summary>
        /// Whether the card may be up: the side panel folded, one thing selected, and nothing under way on the circuit that a
        /// card would be in the way of -- a press, a drag, a part in hand -- nor anything else shown in its window.
        /// </summary>
        private bool CardWanted() =>
            _folds.Side && _inspection != null && !_canvasPointer.Held && _editor?.InHand == null && !ControllerShown && !PageShowing
            && _session != null && !_session.ShowsCode;

        /// <summary>The card put up or taken down as what is under way changes, asked once a frame.</summary>
        private void TickInspectorCard()
        {
            if (_inspectorBody != null && (CardWanted() != _cardUp || _cardUp && !Mathf.Approximately(_cardFoot, LessonInset())))
                PlaceInspector();   // a hint's strip along the foot comes and goes under it too
        }

        /// <summary>The circuit's window under its top strip and over what stands at its foot: the card's column, at the left or the right.</summary>
        private Rect2 CardColumn(bool left)
        {
            Rect2 circuit = _regions.Circuit;
            float foot = Mathf.Max(CardInset, LessonInset() + CardInset);
            return new Rect2(left ? circuit.xMin + CardInset : circuit.xMax - CardInset - ShellLayout.SideWidth, circuit.yMin + CardTop,
                ShellLayout.SideWidth, Mathf.Max(0f, circuit.height - CardTop - foot));
        }

        /// <summary>
        /// The card's side for what is selected now: the right, or the left where the right would cover it -- the part, or the
        /// place clicked, so a double-click's second click always lands on what the first one did.
        /// </summary>
        private void PickCardSide()
        {
            _cardLeft = false;
            if (_inspection == null || !_folds.Side || _viewState == null)
                return;

            const float clear = 14f;
            Rect2 card = CardColumn(left: false);
            float from = card.xMin - _regions.Circuit.xMin - clear;   // in the circuit window's own units
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            bool pointed = mouse != null && InView(mouse.position.ReadValue(), out Vector2 at) && at.x > from;
            bool covered = false;
            if (_inspection.Part >= 0 && _session.DrawnProject.Find(_session.Module) is BitSorter.Board.Module m
                && m.FindPart(_inspection.Part) is BitSorter.Board.Part part && _model.Layout.Board != null)
            {
                BitSorter.Board.PartOutline outline = BitSorter.Board.PartGeometry.Placed(_session.DrawnProject, part, m.Layout.PlacementOf(part.Id));
                covered = _viewState.Offset.x + _viewState.Zoom * _model.Layout.Board.ToStage(new BoardPoint(outline.Right, outline.Top)).x > from;
            }
            _cardLeft = pointed || covered;
        }

        /// <summary>The side panel where it is: docked, or the card, opaque and taking its own clicks, as tall as what it shows and no taller than its room.</summary>
        private void PlaceInspector()
        {
            if (_sidePanel == null || _inspectorBody == null)
                return;

            _cardUp = CardWanted();
            SchematicPalette palette = SchematicPalette.Current;
            Rect2 at = _regions.Side;
            float tall = at.height - (_minimapTall > 0f ? _minimapTall + PanelPad : 0f);
            if (_cardUp)
            {
                _cardFoot = LessonInset();
                Rect2 column = CardColumn(_cardLeft);
                at = new Rect2(column.x, column.y, column.width, Mathf.Min(column.height, _inspectorTall));
                tall = at.height;
            }

            Shown(_sidePanel, _cardUp || !_folds.Side);
            _sidePanel.pickingMode = _cardUp ? PickingMode.Position : PickingMode.Ignore;
            if (_cardUp)
                _sidePanel.AddToClassList(ShellTheme.ControlClass);
            else
                _sidePanel.RemoveFromClassList(ShellTheme.ControlClass);
            _sidePanel.style.backgroundColor = _cardUp ? palette.Ground : Color.clear;
            Place(_sidePanel, at);
            _inspectorScroll.style.height = Mathf.Max(0f, tall);
        }

        // -----------------------------------------------------------------
        // Making what is typed
        // -----------------------------------------------------------------

        /// <summary>What its fields say, made as one step, as Enter in any of them and APPLY do.</summary>
        public void InspectorApply()
        {
            if (_inspection == null)
                return;
            _refusal = ApplyInspector(_inspection, InspectorTyped());
            ShowSays();
        }

        /// <summary>The fields put back to what the part or the wire has.</summary>
        public void InspectorRevert()
        {
            foreach ((InspectorField field, TextField input) in _barInputs)
                input.SetValueWithoutNotify(field.Text);
            _refusal = null;
            ShowSays();
        }

        /// <summary>
        /// The keyboard in the first field, all of it chosen, as a double-click and Enter give it -- Enter's the frame
        /// after, so the Enter is not the field's as well (<see cref="ShellPanel.FocusAfterTheKey"/>).
        /// </summary>
        private void FocusInspector(bool afterTheKey = false)
        {
            RefreshInspector();
            if (_barInputs.Count == 0)
                return;
            TextField first = _barInputs[0].Input;
            if (afterTheKey)
            {
                ShellPanel.FocusAfterTheKey(first, selectAll: true);
                return;
            }

            first.Focus();
            first.SelectAll();
        }
    }
}
