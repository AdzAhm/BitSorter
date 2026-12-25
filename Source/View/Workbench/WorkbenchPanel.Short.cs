using System.Collections.Generic;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// The workbench in a short window, a laptop's (<see cref="ShellLayout.IsShort"/>): the same controls, closer together, so
    /// words can be a size that reads and the circuit still has more room. The timeline goes beside the run's buttons, in one
    /// row; what the run is doing takes the place of the line describing the circuit, in the header; and the dock's tabs stand
    /// closer, so each one's tools fit beside them -- as they do in a tall window too narrow for the tools beside wide tabs.
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>Where the timeline starts in the buttons' row: a gap past STEP.</summary>
        private const float TimelineBeside = ChipLeft - 4f;

        /// <summary>Where the header is free past its menus, and how much of its right end SAMPLE takes.</summary>
        private float _headerFree, _headerEnd;

        /// <summary>How far left the dock's tools stand of where they do in a wide window with no PIPELINE tab.</summary>
        private float ToolsShift => (NarrowTabs ? ToolsLeft - ShortToolsLeft : 0f) - PipelineRoom;

        /// <summary>
        /// Whether the dock's tabs stand close together: in a short window, and in any whose dock is too narrow for the waves'
        /// buttons beside tabs at their full width -- one nearer square, 1440 by 900, where EXPORT ran off the window's edge.
        /// </summary>
        private bool NarrowTabs => ShellLayout.IsShort(Window)
            || ToolsLeft + (HasPipeline ? PipelineTabWidth + 4f : 0f) + WaveButtonsWidth(1f, 12f, keys: true) + ToolsEnd > _regions.DockHeader.width;

        /// <summary>What the dock's tools leave at its right end.</summary>
        private const float ToolsEnd = 14f;

        /// <summary>How wide the waves' buttons are together, each <paramref name="share"/> of its width and <paramref name="gap"/> from the next.</summary>
        private float WaveButtonsWidth(float share, float gap, bool keys)
        {
            float wide = -gap;
            foreach ((ShellButton _, float width) in _waveButtons)
                wide += Mathf.Round(width * share) + gap + (keys ? KeyRoom : 0f);
            return wide;
        }

        private const float ShortTabGap = 2f, ShortToolsLeft = 630f;

        /// <summary>What a fitted circuit leaves at its window's top in a short window: the strip TIDY and CODE stand in.</summary>
        private float FitClear => ShellLayout.IsShort(Window) ? 36f : 0f;

        /// <summary>
        /// The fit made over the strip as a hint or the tutorial comes up, and as before once it is down -- but never under a
        /// press or a part in hand, which would be let go somewhere else than they were aimed.
        /// </summary>
        private void TickFoot()
        {
            if (_viewState == null || _canvasPointer.Held || _editor?.InHand != null)
                return;
            float foot = LessonInset();
            if (Mathf.Approximately(foot, _viewState.Foot))
                return;
            _viewState.Resize(_viewState.Window, FitClear, foot);
            ApplyView();
        }

        /// <summary>What the dock was last laid out for: its width, and whether it had a PIPELINE tab.</summary>
        private (float Width, bool Short, bool Pipeline)? _tabsLaid;

        /// <summary>The waves' buttons in their order, each with its width.</summary>
        private readonly List<(ShellButton Button, float Width)> _waveButtons = new List<(ShellButton, float)>();

        /// <summary>
        /// The controls' row, the timeline, and the chip saying what the run is doing, for the window as it is and for what
        /// stands at the row's right end: GOAL and CHECK, the PROGRAM chip, or nothing.
        /// </summary>
        private void LayToolbar()
        {
            if (Chip == null || _timeline == null || _header == null || Root == null)
                return;

            bool isShort = ShellLayout.IsShort(Window);
            float width = Mathf.Max(0f, Window.x - 2f * UiTheme.Margin);
            float end = ExerciseControlsShown ? ExerciseControlsWidth + RowGap : ProgramChipRoom();

            float left = isShort ? TimelineBeside : 0f;
            _timeline.style.left = UiTheme.Margin + left;
            _timeline.style.top = isShort ? ControlsTop : TimelineTop;
            _timeline.style.width = Mathf.Max(0f, width - left - (isShort ? end : 0f));

            VisualElement row = isShort ? _header : _controls;
            if (Chip.parent != row)
                row.Add(Chip);
            Chip.style.left = isShort ? _headerFree : ChipLeft;
            Chip.style.top = isShort ? 0.5f * (HeaderHeight - ChipLineHeight) : 9f;
            Chip.style.right = isShort ? _headerEnd : end;
            ShowChipOrDescription();
        }

        /// <summary>In a short window the header has room for one of the two: the run's chip, and over a page the page's line.</summary>
        private void ShowChipOrDescription()
        {
            if (Chip == null || _description == null || Root == null)
                return;
            bool isShort = ShellLayout.IsShort(Window), page = PageShowing || AnotherPageShowing;
            // A page starts at the header's foot and the keys over the controls stand a little above it: their tops showed there.
            _controls.style.opacity = _timeline.style.opacity = page ? 0f : 1f;
            Show(Chip, !isShort || !page);
            Show(_description, !isShort || page);
        }

        private static void Show(VisualElement element, bool shown)
        {
            DisplayStyle display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != display)
                element.style.display = display;
        }

        /// <summary>The strip along the circuit's foot: a line of it in a short window, where two would stand on the circuit.</summary>
        private void FitLesson()
        {
            if (_lesson == null)
                return;
            bool isShort = ShellLayout.IsShort(Window);
            _lessonText.style.fontSize = UiTheme.SizeOf(isShort ? UiType.Caption : UiType.Body);
            _lessonButton.style.height = isShort ? 28f : 34f;
            _lesson.style.paddingTop = _lesson.style.paddingBottom = isShort ? 4f : 8f;
            _lesson.style.bottom = isShort ? 6f : 12f;
        }

        /// <summary>The dock's tabs and their tools where the window has room for them, moved only when that changes.</summary>
        private void LayDockTabs()
        {
            var room = (_regions.DockHeader.width, ShellLayout.IsShort(Window), HasPipeline);
            if (_statesTabButton == null || _tabsLaid == room)
                return;
            _tabsLaid = room;
            FitLesson();

            bool narrowTabs = NarrowTabs;
            float next = 8f;
            foreach ((ShellButton tab, float at, float wide, float narrow) in new[]
                     {
                         (_wavesTabButton, 8f, 92f, 74f), (_inputsTabButton, InputsTabLeft, InputsTabWidth, 76f),
                         (_transcriptTabButton, TranscriptTabLeft, TranscriptTabWidth, 176f), (_codeTabButton, CodeTabLeft, CodeTabWidth, 62f),
                         (_timingTabButton, TimingTabLeft, TimingTabWidth, 76f), (_logicTabButton, LogicTabLeft, LogicTabWidth, 66f),
                         (_statesTabButton, StatesTabLeft, StatesTabWidth, 74f), (_pipelineTabButton, ToolsLeft - 8f, PipelineTabWidth, PipelineTabNarrow),
                     })
            {
                ShellTheme.Place(tab, narrowTabs ? next : at, 6f, narrowTabs ? narrow : wide, TabHeight);
                next += narrow + ShortTabGap;
            }

            foreach (VisualElement tools in new[] { _wavesTools, _inputsTools, _transcriptTools, _codeTools, _timingTools, _logicTools, _statesTools, _pipelineTools })
                tools.style.left = -ToolsShift;

            float end = _regions.DockHeader.width + ToolsShift - ToolsEnd;   // in the tools' own places
            LayWaveButtons(end - ToolsLeft);
            LayInputTools(end);
            _transcriptSearch.style.width = Mathf.Clamp(end - _transcriptSearchLeft, 0f, TranscriptSearchWidth);
            ShowDockTab(_dockTab);
        }

        /// <summary>
        /// The waves' buttons in <paramref name="room"/>: at their own widths where they fit; else closer; else closer and with
        /// no keys beside them, which still work and are in the keyboard map. A button off the window's edge is no button at all.
        /// </summary>
        private void LayWaveButtons(float room)
        {
            float share = 1f, gap = 12f;
            bool keys = true;
            if (WaveButtonsWidth(share, gap, keys) > room)
                (share, gap) = (0.86f, 4f);
            if (WaveButtonsWidth(share, gap, keys) > room)
                (keys, gap) = (false, 8f);

            float x = ToolsLeft;
            foreach ((ShellButton button, float width) in _waveButtons)
            {
                x += keys ? KeyRoom : 0f;
                button.style.left = x;
                button.style.width = Mathf.Round(width * share);
                button.Query(className: ShellTheme.KeyCapClass).ForEach(cap => Show(cap, keys));
                x += Mathf.Round(width * share) + gap;
            }
        }

        /// <summary>INPUTS' tools as they were made, or all of them closer where the last would run past <paramref name="end"/>.</summary>
        private void LayInputTools(float end)
        {
            float share = Mathf.Clamp((end - ToolsLeft) / (_inputsSaysLeft - 12f - ToolsLeft), 0.8f, 1f);
            foreach ((VisualElement tool, float left, float width) in _inputToolPlaces)
            {
                tool.style.left = ToolsLeft + (left - ToolsLeft) * share;
                tool.style.width = width * share;
            }
        }
    }
}
