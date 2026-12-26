using System;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// The waves' range bar on screen (Part 15h-4d, <see cref="WaveRange"/>), in the shape Ahmad drew from a scrollbar,
    /// laid on its side: a trough for the whole run, marked with how busy it is as the time slider is (<see cref="ShellSlider"/>),
    /// and over it a clear thumb for the stretch the waves show, a grip at each end. The ends drag to zoom and the thumb itself through time. It
    /// only reports a press, the drag after it and the release, as shares of its own width; the workbench moves the view
    /// and gives the bar the stretch back each frame. A shell control, so a drag on it is never the waves' own.
    /// </summary>
    public sealed class WaveRangeBar : VisualElement
    {
        /// <summary>How near an end of the thumb, in pixels, a press takes that end.</summary>
        public const float Reach = 8f;

        /// <summary>How many stretches of the run it is marked with.</summary>
        public const int Stretches = 40;

        private const float Trough = 14f, Thumb = 22f, LeastThumb = 14f, Edge = 1.5f, End = 14f, EndWidth = 5f, MarkWidth = 2f, MarkRise = 12f;

        private readonly VisualElement _thumb;
        private readonly DrawnSheet _marks;
        private float[] _activity;
        private float _from, _to = 1f, _pressX;
        private bool _drawn;
        private int _pointer = -1;

        /// <summary>A press: what it took (<see cref="WaveRange.At"/>) and where, from 0 to 1 along the bar.</summary>
        public event Action<WaveRange.Grip, float> Pressed;

        /// <summary>The drag since the press, a share of the bar's width.</summary>
        public event Action<float> Moved;

        public event Action Released;

        public WaveRangeBar(string name, SchematicPalette palette)
        {
            this.name = name;
            AddToClassList(ShellTheme.ControlClass);
            focusable = false;
            pickingMode = PickingMode.Position;

            // The run under it, as the time slider has it: a bar for each stretch, as tall as the stretch is busy.
            VisualElement trough = Piece("trough", Trough);
            trough.style.backgroundColor = palette.Ground;
            trough.style.left = trough.style.right = 0f;
            Add(trough);
            _marks = new DrawnSheet("marks", (painter, width, height) =>
            {
                painter.strokeColor = palette.Outline;
                for (int i = 0; i < Stretches; i++)
                    DrawnSheet.Bar(painter, (i + 0.5f) * width / Stretches, height * 0.5f, MarkWidth, MarkWidth + MarkRise * (_activity != null ? _activity[i] : 0f));
            });
            Add(_marks);

            _thumb = Piece("thumb", Thumb);
            _thumb.style.minWidth = LeastThumb;
            Color tint = palette.Accent;
            tint.a = 0.12f;
            ShellTheme.Outline(_thumb, palette.Accent, tint, Edge, 5f);
            Add(_thumb);
            for (int side = 0; side < 2; side++)
            {
                VisualElement end = Piece(side == 0 ? "from" : "to", End);
                end.style.width = EndWidth;
                if (side == 0)
                    end.style.left = -Edge;
                else
                    end.style.right = -Edge;
                end.style.backgroundColor = palette.Accent;
                _thumb.Add(end);
            }
            Show(0f, 1f);

            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0)
                    return;
                _pointer = e.pointerId;
                this.CapturePointer(e.pointerId);
                PressAt(e.localPosition.x / Width);
                e.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.pointerId != _pointer)
                    return;
                MoveBy(e.localPosition.x / Width - _pressX);
                e.StopPropagation();
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.pointerId != _pointer)
                    return;
                Ended(e.pointerId);
                e.StopPropagation();
            });
            // A drag lost rather than ended ends too, or a pointer later only passing over would go on dragging.
            RegisterCallback<PointerCancelEvent>(e => Ended(e.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(e => Ended(e.pointerId));
        }

        /// <summary>How busy each of its <see cref="Stretches"/> of the run is, from 0 to 1.</summary>
        public void Activity(float[] activity)
        {
            _activity = activity;
            _marks.MarkDirtyRepaint();
        }

        /// <summary>Where the stretch begins and ends, from 0 to 1 along the bar.</summary>
        public float From => _from;

        /// <inheritdoc cref="From"/>
        public float To => _to;

        private float Width => Mathf.Max(1f, layout.width);

        /// <summary>The thumb drawn from <paramref name="from"/> to <paramref name="to"/>, shares of the bar, when it moved.</summary>
        public void Show(float from, float to)
        {
            if (_drawn && Mathf.Approximately(from, _from) && Mathf.Approximately(to, _to))
                return;
            _drawn = true;
            _from = from;
            _to = to;
            _thumb.style.left = new Length(from * 100f, LengthUnit.Percent);
            _thumb.style.width = new Length(Mathf.Max(0f, to - from) * 100f, LengthUnit.Percent);
        }

        /// <summary>A press at <paramref name="at"/>, from 0 to 1 along the bar -- what a pointer's does, and a test's.</summary>
        public void PressAt(float at)
        {
            _pressX = Mathf.Clamp01(at);
            Pressed?.Invoke(WaveRange.At(_pressX, _from, _to, Reach / Width), _pressX);
        }

        /// <summary>The press dragged <paramref name="by"/>, a share of the bar's width.</summary>
        public void MoveBy(float by) => Moved?.Invoke(by);

        public void Release() => Released?.Invoke();

        private void Ended(int pointer)
        {
            if (pointer != _pointer)
                return;
            _pointer = -1;
            if (this.HasPointerCapture(pointer))
                this.ReleasePointer(pointer);
            Release();
        }

        /// <summary>A rounded piece, <paramref name="height"/> tall, across the bar's middle.</summary>
        private static VisualElement Piece(string pieceName, float height)
        {
            var piece = new VisualElement { name = pieceName, pickingMode = PickingMode.Ignore };
            piece.style.position = Position.Absolute;
            piece.style.height = height;
            piece.style.top = new Length(50f, LengthUnit.Percent);
            piece.style.marginTop = -height * 0.5f;
            piece.style.borderTopLeftRadius = piece.style.borderTopRightRadius = piece.style.borderBottomLeftRadius =
                piece.style.borderBottomRightRadius = 3f;
            return piece;
        }
    }
}
