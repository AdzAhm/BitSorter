using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// The shell's two sliders, drawn as one family (Ahmad, 2026-12-26: "something fitting and much way better"): a row of
    /// upright bars, lit up to the knob and dim after it, and a slim knob standing over them that lights under the pointer.
    /// <list type="bullet">
    /// <item><b>Time</b>, in the playhead's colour: a bar is as tall as its stretch of the run is busy
    /// (<see cref="Activity"/>), a dot where nothing changes, so what there is to drag to is seen before dragging. The pointer
    /// on it shows a line and the moment a press there would go to.</item>
    /// <item><b>Zoom</b>, in the accent: the bars grow from small to large, as the circuit does.</item>
    /// </list>
    /// A press or a drag moves the value, and says so; setting it from the run does not. The bars are drawn once for a width and
    /// a run, dim and lit, and the lit ones uncovered up to the knob: playing moves the knob and draws nothing again.
    /// </summary>
    public sealed class ShellSlider : VisualElement
    {
        private const float Pitch = 6f, BarWidth = 3f, Knob = 12f, KnobDrawn = 10f;
        private const float QuietBar = 3f, TimeRise = 29f, ZoomLeast = 3f, ZoomMost = 18f;
        private const float TipHeight = 20f;

        private readonly SchematicPalette _palette;
        private readonly bool _zoom;
        private readonly DrawnSheet _dim, _lit;
        private readonly VisualElement _past, _thumb, _knob, _line, _tip;
        private readonly Label _tipText;
        private float _value, _high = 1f, _overAt;
        private float[] _activity;
        private int _dragging = -1;
        private bool _over;

        /// <summary>A press or a drag moved the value: what it moved it to.</summary>
        public event Action<float> Changed;

        /// <summary>A value in words, for the tip the pointer puts up over the time slider.</summary>
        public Func<float, string> Says;

        private Color Ink => _zoom ? _palette.Accent : _palette.Playhead;

        public ShellSlider(string name, SchematicPalette palette, bool zoom)
        {
            this.name = name;
            _palette = palette;
            _zoom = zoom;
            AddToClassList(ShellTheme.ControlClass);
            focusable = false;

            _dim = new DrawnSheet("track", (painter, width, height) => Bars(painter, width, height, palette.Over(palette.Outline, 0.55f)));
            Add(_dim);
            _past = new VisualElement { name = "past", pickingMode = PickingMode.Ignore };
            _past.style.position = Position.Absolute;
            _past.style.left = _past.style.top = _past.style.bottom = 0f;
            _past.style.overflow = Overflow.Hidden;
            _lit = new DrawnSheet("lit", (painter, width, height) => Bars(painter, width, height, Ink));
            _lit.style.right = StyleKeyword.Auto;   // as wide as the slider, not as what of it is uncovered
            _past.Add(_lit);
            Add(_past);

            float tall = zoom ? 22f : 42f;
            _line = Middle("line", 1.5f, tall - 6f);
            _line.style.backgroundColor = palette.TextDim;
            Add(_line);
            _thumb = Middle("thumb", Knob, tall);
            _knob = Middle("knob", KnobDrawn, tall);
            _knob.style.left = (Knob - KnobDrawn) * 0.5f;
            ShellTheme.Outline(_knob, palette.Ground, palette.Text, 2f, KnobDrawn * 0.5f);
            _thumb.Add(_knob);
            Add(_thumb);

            _tip = ShellTheme.Chip("tip", palette);
            _tip.pickingMode = PickingMode.Ignore;
            _tip.style.position = Position.Absolute;
            _tip.style.top = -TipHeight;
            _tip.style.height = TipHeight;
            _tipText = ShellTheme.Label("tip text", "", UiType.Caption, palette.Text, TextAnchor.MiddleCenter);
            _tipText.style.flexGrow = 1f;
            _tip.Add(_tipText);
            Add(_tip);
            Lay();

            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(e => Ended(e.pointerId));
            // A drag lost rather than ended -- a cancelled touch or pen, the capture taken -- ends it too, or a pointer
            // later only passing over would go on dragging (the review of the zoom controls).
            RegisterCallback<PointerCancelEvent>(e => Ended(e.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(e => Ended(e.pointerId));
            RegisterCallback<PointerEnterEvent>(e => { _over = true; _overAt = e.localPosition.x; Lay(); });
            RegisterCallback<PointerLeaveEvent>(_ => { _over = false; Lay(); });
            RegisterCallback<GeometryChangedEvent>(_ => Lay());
        }

        private static VisualElement Middle(string name, float width, float height)
        {
            var piece = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            piece.style.position = Position.Absolute;
            piece.style.width = width;
            piece.style.height = height;
            piece.style.top = new Length(50f, LengthUnit.Percent);
            piece.style.marginTop = -height * 0.5f;
            return piece;
        }

        // -----------------------------------------------------------------
        // The bars
        // -----------------------------------------------------------------

        private float Inside => Mathf.Max(0f, layout.width - Knob);

        /// <summary>How many bars there is room for, a stretch of the run each; 0 before it is laid out.</summary>
        public int Stretches => layout.width > Knob + Pitch ? Mathf.FloorToInt(Inside / Pitch) : 0;

        /// <summary>How busy each stretch of the run is, from 0 to 1 (<see cref="ViewModel.RunActivity"/>): how tall its bar is.</summary>
        public void Activity(float[] activity)
        {
            _activity = activity;
            _dim.MarkDirtyRepaint();
            _lit.MarkDirtyRepaint();
        }

        private void Bars(Painter2D painter, float width, float height, Color colour)
        {
            float inside = width - Knob;
            int count = _activity != null ? _activity.Length : Mathf.FloorToInt(inside / Pitch);
            painter.strokeColor = colour;
            for (int i = 0; i < count; i++)
            {
                float tall = _zoom ? Mathf.Lerp(ZoomLeast, ZoomMost, i / Mathf.Max(1f, count - 1f))
                    : QuietBar + TimeRise * (_activity != null ? _activity[i] : 0f);
                DrawnSheet.Bar(painter, Knob * 0.5f + (i + 0.5f) * inside / count, height * 0.5f, BarWidth, tall);
            }
        }

        // -----------------------------------------------------------------
        // The value
        // -----------------------------------------------------------------

        public float value
        {
            get => _value;
            set => Set(value, true);
        }

        /// <summary>The value at its right end; its left end is 0.</summary>
        public float highValue
        {
            get => _high;
            set { _high = value; Lay(); }
        }

        /// <summary>Moves the value without saying so: the run moving on.</summary>
        public void SetValueWithoutNotify(float to) => Set(to, false);

        private void Set(float to, bool notify)
        {
            to = Mathf.Clamp(to, 0f, Mathf.Max(0f, _high));
            if (Mathf.Approximately(to, _value) && !notify)
                return;
            _value = to;
            Lay();
            if (notify)
                Changed?.Invoke(to);
        }

        /// <summary>The value <paramref name="x"/> along the slider.</summary>
        private float ValueAt(float x) => _high * Mathf.Clamp01((x - Knob * 0.5f) / Mathf.Max(1f, Inside));

        private void Lay()
        {
            float width = float.IsNaN(layout.width) ? 0f : layout.width, inside = Mathf.Max(0f, width - Knob);
            float along = inside * (_high > 0f ? Mathf.Clamp01(_value / _high) : 0f);
            _thumb.style.left = along;
            _past.style.width = along + Knob * 0.5f;
            _lit.style.width = width;

            bool lively = _over || Dragging;
            _knob.style.backgroundColor = lively ? Ink : _palette.Text;

            // Before a press, the moment it would go to; while dragging, the moment shown.
            bool tip = !_zoom && lively && Says != null;
            _tip.style.display = tip ? DisplayStyle.Flex : DisplayStyle.None;
            _line.style.display = tip && !Dragging ? DisplayStyle.Flex : DisplayStyle.None;
            if (!tip)
                return;
            float at = Dragging ? along + Knob * 0.5f : Mathf.Clamp(_overAt, Knob * 0.5f, Knob * 0.5f + inside);
            string says = Says(Dragging ? _value : ValueAt(at));
            float wide = Mathf.Ceil(UiTheme.TextWidth(says, UiType.Caption)) + 18f;
            _tipText.text = says;
            _tip.style.width = wide;
            _tip.style.left = Mathf.Clamp(at - wide * 0.5f, 0f, Mathf.Max(0f, width - wide));
            _line.style.left = at - 0.75f;
        }

        /// <summary>What the tip says, or null while it is down.</summary>
        public string TipShown => _tip.style.display == DisplayStyle.None ? null : _tipText.text;

        // -----------------------------------------------------------------
        // The pointer
        // -----------------------------------------------------------------

        private void OnDown(PointerDownEvent e)
        {
            if (e.button != 0)
                return;
            _dragging = e.pointerId;
            this.CapturePointer(e.pointerId);
            Set(ValueAt(e.localPosition.x), true);
            e.StopPropagation();
        }

        private void OnMove(PointerMoveEvent e)
        {
            _overAt = e.localPosition.x;
            if (e.pointerId == _dragging)
                Set(ValueAt(_overAt), true);
            else
                Lay();
        }

        private void Ended(int pointer)
        {
            if (pointer != _dragging)
                return;
            _dragging = -1;
            if (this.HasPointerCapture(pointer))
                this.ReleasePointer(pointer);
            Lay();
        }

        /// <summary>Whether a pointer is dragging the knob now: derived from the drag, never a flag kept beside it.</summary>
        public bool Dragging => _dragging >= 0;
    }
}
