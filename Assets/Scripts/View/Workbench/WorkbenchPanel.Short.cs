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
    /// closer, so each one's tools fit beside them.
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>Where the timeline starts in the buttons' row: a gap past STEP.</summary>
        private const float TimelineBeside = ChipLeft - 4f;

        /// <summary>Where the header is free past its menus, and how much of its right end SAMPLE takes.</summary>
        private float _headerFree, _headerEnd;

        /// <summary>How far left the dock's tools stand of where they do in a tall window.</summary>
        private float ToolsShift => ShellLayout.IsShort(Window) ? ToolsLeft - ShortToolsLeft : 0f;

        private const float ShortTabGap = 2f, ShortToolsLeft = 630f;

        /// <summary>What a fitted circuit leaves at its window's top in a short window: the strip TIDY and CODE stand in.</summary>
        private float FitClear => ShellLayout.IsShort(Window) ? 36f : 0f;

        private bool? _tabsShort;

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

        /// <summary>The dock's tabs and their tools where the window's height has them, moved only when that changes.</summary>
        private void LayDockTabs()
        {
            bool isShort = ShellLayout.IsShort(Window);
            if (_tabsShort == isShort || _statesTabButton == null)
                return;
            _tabsShort = isShort;
            FitLesson();

            float next = 8f;
            foreach ((ShellButton tab, float at, float wide, float narrow) in new[]
                     {
                         (_wavesTabButton, 8f, 92f, 74f), (_inputsTabButton, InputsTabLeft, InputsTabWidth, 76f),
                         (_transcriptTabButton, TranscriptTabLeft, TranscriptTabWidth, 176f), (_codeTabButton, CodeTabLeft, CodeTabWidth, 62f),
                         (_timingTabButton, TimingTabLeft, TimingTabWidth, 76f), (_logicTabButton, LogicTabLeft, LogicTabWidth, 66f),
                         (_statesTabButton, StatesTabLeft, StatesTabWidth, 74f),
                     })
            {
                ShellTheme.Place(tab, isShort ? next : at, 6f, isShort ? narrow : wide, TabHeight);
                next += narrow + ShortTabGap;
            }

            foreach (VisualElement tools in new[] { _wavesTools, _inputsTools, _transcriptTools, _codeTools, _timingTools, _logicTools, _statesTools })
                tools.style.left = -ToolsShift;
            ShowDockTab(_dockTab);
        }
    }
}
