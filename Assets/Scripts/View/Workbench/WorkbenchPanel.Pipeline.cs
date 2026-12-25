using System.Globalization;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// The dock's PIPELINE tab: which instruction is in which stage, cycle by cycle (<see cref="PipelineTrace"/>), drawn as a textbook
    /// draws it (<see cref="PipelineView"/>), with a line under it on what waits, what is dropped and what is forwarded in the cycle
    /// shown. It follows the run, and a press on a cycle goes to it.
    /// </summary>
    /// <remarks>
    /// **There only for a circuit it can show**: a five-stage RISC-V processor, the start page's or a student's own. Every other circuit
    /// keeps the dock as it was. The run is read as it is made, some cycles a frame.
    /// </remarks>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>The tab's name and its parts', which a test finds them by.</summary>
        public const string PipelineTabName = "Workbench pipeline tab", PipelineSaysName = "Workbench pipeline says", PipelineCycleName = "Workbench pipeline cycle",
            PipelineViewName = "Workbench pipeline diagram";

        private const float PipelineTabWidth = 108f, PipelineTabNarrow = 88f, PipelineLineHeight = 26f;
        private const int PipelineCyclesAFrame = 200;

        private ShellButton _pipelineTabButton;
        private VisualElement _pipelineTools, _pipelineList;
        private Label _pipelineSays, _pipelineCycle;
        private PipelineView _pipelineView;
        private PipelineTrace _pipeline;
        private WorkbenchModel _pipelineOf;
        private int _pipelineRun = -1, _pipelineShown = -2;
        private bool _pipelineDrawn;

        /// <summary>Whether the circuit has a pipeline the tab can show, and whether the dock shows it.</summary>
        public bool HasPipeline => _pipeline != null;
        public bool PipelineShown => _dockTab == DockTab.Pipeline;

        /// <summary>The pipeline as read off the run so far; null for a circuit that has none.</summary>
        public PipelineTrace Pipeline => _pipeline;

        /// <summary>How much further right the dock's tools stand for the tab.</summary>
        private float PipelineRoom => _pipeline == null ? 0f : ShellLayout.IsShort(Window) ? PipelineTabNarrow + ShortTabGap : PipelineTabWidth + 4f;

        /// <summary>Shows PIPELINE, as its tab does; nothing for a circuit without one.</summary>
        public void ShowPipeline()
        {
            if (HasPipeline)
                ShowDockTab(DockTab.Pipeline);
        }

        private void BuildPipelineTab(VisualElement header, SchematicPalette palette)
        {
            _pipelineTabButton = Tab(PipelineTabName, "PIPELINE", palette, () => ShowDockTab(DockTab.Pipeline));
            ShellTheme.Place(_pipelineTabButton, ToolsLeft - 8f, 6f, PipelineTabWidth, TabHeight);
            _pipelineTabButton.style.display = _pipeline == null ? DisplayStyle.None : DisplayStyle.Flex;
            header.Add(_pipelineTabButton);

            _pipelineTools = new VisualElement { name = "pipeline tools", pickingMode = PickingMode.Ignore };
            ShellTheme.Place(_pipelineTools, 0f, 0f, -1f, ShellLayout.DockHeaderHeight);
            _pipelineTools.style.right = 0f;
            header.Add(_pipelineTools);
            _pipelineSays = ShellTheme.Label(PipelineSaysName, "", UiType.Caption, palette.TextDim);
            ShellTheme.Place(_pipelineSays, ToolsLeft, 0f, -1f, ShellLayout.DockHeaderHeight);
            _pipelineSays.style.right = 14f;
            ShellTheme.Ellipsis(_pipelineSays);
            _pipelineTools.Add(_pipelineSays);
        }

        private void BuildPipelineList()
        {
            SchematicPalette palette = SchematicPalette.Current;
            _pipelineList = new VisualElement { name = "pipeline" };
            _pipelineList.style.position = Position.Absolute;
            _pipelineList.style.overflow = Overflow.Hidden;
            _pipelineList.style.display = DisplayStyle.None;
            _pipelineView = new PipelineView { name = PipelineViewName };
            _pipelineView.RegisterCallback<WheelEvent>(e =>
            {
                _pipelineView.ScrollBy(e.delta.y > 0f ? 3 : -3);
                e.StopPropagation();
            });
            _pipelineView.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0)
                    return;
                GoToCycle(_pipelineView.CycleAt(e.localPosition.x));
                e.StopPropagation();
            });
            _pipelineList.Add(_pipelineView);
            _pipelineCycle = ShellTheme.Label(PipelineCycleName, "", UiType.Caption, palette.Text);
            ShellTheme.Ellipsis(_pipelineCycle);
            _pipelineList.Add(_pipelineCycle);
            _dockPanel.Add(_pipelineList);
        }

        private void PlacePipeline()
        {
            if (_pipelineList == null)
                return;
            float height = Mathf.Max(0f, _regions.Dock.height - ShellLayout.DockHeaderHeight), width = _regions.Dock.width;
            ShellTheme.Place(_pipelineList, 0f, ShellLayout.DockHeaderHeight, width, height);
            ShellTheme.Place(_pipelineCycle, 14f, 0f, Mathf.Max(0f, width - 28f), PipelineLineHeight);
            _pipelineView.PlaceAt(0f, PipelineLineHeight, width, Mathf.Max(0f, height - PipelineLineHeight));
            _pipelineDrawn = false;
        }

        /// <summary>Pauses at a cycle's end, where every stage has settled: what a press on its column does.</summary>
        public void GoToCycle(int cycle)
        {
            if (_pipeline == null || cycle < 0 || cycle >= _pipeline.Cycles.Count)
                return;
            Pause();
            Seek(System.Math.Min(_pipeline.Cycles[cycle].To - 1, _model.End));
        }

        /// <summary>Each frame: a new run looked through for a pipeline, and with the tab up as much of it read as has been made, and drawn.</summary>
        private void RefreshPipeline()
        {
            if (_session == null || _pipelineList == null || _model == null)
                return;

            // The run made longer is read again from its start: its last cycle was cut off where it ended.
            if (!ReferenceEquals(_model, _pipelineOf) || _pipeline != null && _pipeline.Done && _pipelineRun != _model.RunVersion)
            {
                bool had = _pipeline != null;
                _pipelineOf = _model;
                _pipeline = PipelineTrace.Find(_model);
                _pipelineDrawn = false;
                if (had != (_pipeline != null))
                {
                    _pipelineTabButton.style.display = _pipeline == null ? DisplayStyle.None : DisplayStyle.Flex;
                    if (_pipeline == null && PipelineShown)
                        _dockTab = DockTab.Waves;
                    _tabsShort = null;
                    LayDockTabs();
                }
            }
            _pipelineRun = _model.RunVersion;
            if (_pipeline == null || !PipelineShown)
                return;

            if (_pipeline.Read(PipelineCyclesAFrame))
                _pipelineDrawn = false;
            int cycle = _pipeline.CycleAt(_model.Time);
            if (_pipelineDrawn && cycle == _pipelineShown)
                return;
            _pipelineDrawn = true;
            _pipelineShown = cycle;
            _pipelineView.Show(_pipeline, cycle);

            string N(int value) => value.ToString(CultureInfo.InvariantCulture);
            SetText(_pipelineSays, _pipeline.Problem ?? (N(_pipeline.Cycles.Count) + " cycles, " + N(_pipeline.Finished) + " instructions finished"
                + (_pipeline.Finished > 0 ? " (" + ((double)_pipeline.Cycles.Count / _pipeline.Finished).ToString("0.00", CultureInfo.InvariantCulture) + " cycles each)" : "")
                + ", " + N(_pipeline.Waited) + (_pipeline.Waited == 1 ? " wait, " : " waits, ") + N(_pipeline.Dropped) + " dropped."));
            SetText(_pipelineCycle, _pipeline.Say(cycle));
        }
    }
}
