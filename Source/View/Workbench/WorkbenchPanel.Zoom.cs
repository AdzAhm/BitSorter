using System;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// The zoom controls (Part 15h-4d, asked 2026-10-29: "a small zoom slider ... not working on its own"), each the zoom its
    /// window already has, never one of its own, and so moved by the wheel, the keys, FIT, a step inside and a new run too:
    /// <list type="bullet">
    /// <item>the circuit's, a slider at its window's upper left between - and +, the zoom in percent beside them -- a drag zooms
    /// about the window's middle through <see cref="SchematicView.ZoomTo"/>, even in the zoom's ratio
    /// (<see cref="ZoomSlider"/>), from as far out as the wheel goes to as far in; down over code;</item>
    /// <item>the waves', a range bar at the right end of their legend's row (<see cref="WaveRangeBar"/>, Ahmad's drawing): a
    /// line for the whole run and the stretch shown on it, an end dragged zooming and the middle dragged moving through time
    /// (<see cref="WaveRange"/>); down on every dock tab but WAVES.</item>
    /// </list>
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        public const string CircuitZoomName = "Workbench circuit zoom", WavesRangeName = "Workbench waves range";
        public const string CircuitZoomOut = "Workbench zoom out", CircuitZoomIn = "Workbench zoom in", CircuitZoomSays = "Workbench zoom says";

        private const float ZoomSliderWidth = 140f, ZoomSliderHeight = 22f, ZoomButton = 22f, ZoomGap = 6f, WavesRangeWidth = 240f, WavesRangeHeight = 22f;

        private ShellSlider _circuitZoom;
        /// <summary>
        /// From the slider's left to the window's right end, what the slider, its percent and the buttons at the right (TIDY,
        /// GATES, the padlock, FIT and CODE) take: deep in blocks a narrow window has less, and the percent gives way.
        /// </summary>
        private const float ZoomSaysRoom = 230f + 460f;

        private Button _zoomOut, _zoomIn;

        /// <summary>The ground behind the zoom's controls: a circuit zoomed in ran its wires through the bars and the percent.</summary>
        private VisualElement _zoomBack;
        private Label _zoomSays;
        private int _zoomPercent = -1;
        private WaveRangeBar _wavesRange;

        // The press on the range bar: what it took, and the stretch shown then, in the run's own units.
        private WaveRange.Grip _rangeGrip;
        private double _rangeFrom, _rangeTo;
        private bool _rangeHeld;

        /// <summary>The circuit's zoom slider, at its window's upper left.</summary>
        public ShellSlider CircuitZoom => _circuitZoom;

        /// <summary>The waves' range bar, at the right end of their legend's row.</summary>
        public WaveRangeBar WavesRange => _wavesRange;

        private void BuildZoomSliders(SchematicPalette palette)
        {
            _zoomBack = new VisualElement { name = "zoom ground", pickingMode = PickingMode.Ignore };
            Absolute(_zoomBack, 0f, CrumbHeight + 4f);
            _zoomBack.style.top = 6f;
            ShellTheme.Outline(_zoomBack, palette.Ground, palette.Ground, 0f, 9f);
            _circuitPanel.Add(_zoomBack);
            _circuitZoom = ShellTheme.Slider(CircuitZoomName, palette, zoom: true);
            Absolute(_circuitZoom, ZoomSliderWidth, ZoomSliderHeight);
            _circuitZoom.style.top = 8f + (CrumbHeight - ZoomSliderHeight) * 0.5f;
            _circuitPanel.Add(_circuitZoom);
            _zoomOut = ZoomStep(CircuitZoomOut, "-", -1, palette);
            _zoomIn = ZoomStep(CircuitZoomIn, "+", 1, palette);
            _zoomSays = ShellTheme.Label(CircuitZoomSays, "", UiType.Caption, palette.TextDim);
            ShellTheme.Place(_zoomSays, 0f, 8f, 48f, CrumbHeight);
            _zoomSays.style.display = DisplayStyle.None;
            _circuitPanel.Add(_zoomSays);
            _circuitZoom.Changed += at =>
            {
                if (_viewState != null && _viewState.ZoomTo(_viewState.Window * 0.5f,
                        (float)ZoomSlider.FromSlider(at, _viewState.Floor, SchematicView.MaxZoom)))
                    ApplyView();
            };

            _wavesRange = new WaveRangeBar(WavesRangeName, palette);
            Absolute(_wavesRange, WavesRangeWidth, WavesRangeHeight);
            _dockPanel.Add(_wavesRange);
            _wavesRange.Pressed += (grip, at) =>
            {
                if (_wave == null)
                    return;
                WaveView view = _wave.View;
                if (grip == WaveRange.Grip.None)
                {
                    // A press on the line beside the stretch brings the stretch's middle there, and drags it from there.
                    if (WaveRange.Centre(view, at))
                        Redraw();
                    grip = WaveRange.Grip.Middle;
                }
                _rangeGrip = grip;
                _rangeFrom = view.Start;
                _rangeTo = Math.Min(view.End, view.Span);
                _rangeHeld = true;
            };
            _wavesRange.Moved += by =>
            {
                if (_rangeHeld && _wave != null && WaveRange.Drag(_wave.View, _rangeGrip, _rangeFrom, _rangeTo, by))
                    Redraw();
            };
            _wavesRange.Released += () => _rangeHeld = false;
        }

        /// <summary>- or + beside the slider: a notch of the wheel about the window's middle, and where Tab reaches the zoom.</summary>
        private Button ZoomStep(string name, string sign, int notches, SchematicPalette palette)
        {
            Button step = ShellTheme.Button(name, sign, palette, () =>
            {
                if (_viewState != null && _viewState.ZoomAbout(_viewState.Window * 0.5f, notches))
                    ApplyView();
            });
            ShellTheme.Place(step, 0f, 8f + (CrumbHeight - ZoomButton) * 0.5f, ZoomButton, ZoomButton);
            ShellTheme.Outline(step, palette.Outline, palette.Ground, 1.5f, 7f);
            step.style.display = DisplayStyle.None;
            _circuitPanel.Add(step);
            return step;
        }

        private static void Absolute(VisualElement element, float width, float height)
        {
            element.style.position = Position.Absolute;
            element.style.width = width;
            element.style.height = height;
            element.style.display = DisplayStyle.None;
        }

        /// <summary>Each control where its window is, up while its zoom means something, and showing its zoom unless held.</summary>
        private void TickZoomSliders()
        {
            if (_circuitZoom != null)
            {
                bool shown = _viewState != null && _session != null && !_session.ShowsCode && !PageShowing && !ControllerShown;
                Shown(_circuitZoom, shown);
                Shown(_zoomOut, shown);
                Shown(_zoomIn, shown);
                Shown(_zoomBack, shown);
                Shown(_zoomSays, shown && _circuitZoom.style.left.value.value + ZoomSaysRoom < SizeOf(_regions.Circuit).x);
                if (shown)
                {
                    // In the strip a fitted circuit leaves at the top (FitClear), past the way back out of a block: at the lower
                    // right it stood on the first exercise's output, and took the press that would have drawn a wire to it.
                    float crumbs = _breadcrumb != null && _breadcrumb.style.display != DisplayStyle.None ? _breadcrumb.layout.xMax : 0f;
                    float first = 12f + (float.IsNaN(crumbs) ? 0f : crumbs), left = first + ZoomButton + ZoomGap;
                    if (!Mathf.Approximately(_circuitZoom.style.left.value.value, left))
                    {
                        _zoomOut.style.left = first;
                        _circuitZoom.style.left = left;
                        _zoomIn.style.left = left + ZoomSliderWidth + ZoomGap;
                        _zoomSays.style.left = left + ZoomSliderWidth + ZoomGap + ZoomButton + 10f;
                    }
                    float back = 2f * (ZoomButton + ZoomGap) + ZoomSliderWidth + 8f + (_zoomSays.style.display == DisplayStyle.Flex ? 54f : 0f);
                    if (!Mathf.Approximately(_zoomBack.style.left.value.value, first - 4f) || !Mathf.Approximately(_zoomBack.style.width.value.value, back))
                    {
                        _zoomBack.style.left = first - 4f;
                        _zoomBack.style.width = back;
                    }
                    int percent = Mathf.RoundToInt(_viewState.Zoom * 100f);
                    if (_zoomPercent != percent)
                    {
                        _zoomPercent = percent;   // a string only when the number changes: this is asked every frame
                        _zoomSays.text = percent + "%";
                    }
                    if (!_circuitZoom.Dragging)   // derived from the drag, never a flag that a lost drag could leave set
                    {
                        float at = ZoomSlider.ToSlider(_viewState.Zoom, _viewState.Floor, SchematicView.MaxZoom);
                        if (Mathf.Abs(_circuitZoom.value - at) > 1e-4f)
                            _circuitZoom.SetValueWithoutNotify(at);
                    }
                }
            }

            if (_wavesRange != null)
            {
                bool shown = _wave != null && _dockTab == DockTab.Waves && !PageShowing;
                Shown(_wavesRange, shown);
                if (shown)
                {
                    Vector2 legend = CornerOf(_regions.Legend), size = SizeOf(_regions.Legend), dock = CornerOf(_regions.Dock);
                    float left = legend.x + size.x - WavesRangeWidth - 8f - dock.x;
                    float top = legend.y - dock.y + (size.y - WavesRangeHeight) * 0.5f;
                    if (!Mathf.Approximately(_wavesRange.resolvedStyle.left, left) || !Mathf.Approximately(_wavesRange.resolvedStyle.top, top))
                    {
                        _wavesRange.style.left = left;
                        _wavesRange.style.top = top;
                    }
                    (float from, float to) = WaveRange.Of(_wave.View);
                    _wavesRange.Show(from, to);
                }
            }
        }

        private static void Shown(VisualElement element, bool shown)
        {
            DisplayStyle display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != display)
                element.style.display = display;
        }
    }
}
