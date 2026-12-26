using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// The workbench's toolbar, in the shell (Part 11a): the app's name and its menus, SAMPLE, the run's controls and the
    /// chip that says what the run is doing, and the timeline -- the slider, the speed and RUN TO. The first of the shell's
    /// panels, and the one its bridges are proved on (<see cref="ShellPanel"/>). Across the window, over the docked panels
    /// (Part 11b). Since Part 15a BitSorter opens here, so the header starts with the app's menus -- HOME, FILE, EXERCISES
    /// (Part 15d), HELP and SETTINGS -- as an IDE's does, and there is no BACK: nothing is behind the workbench to go back to.
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>The shell's panel object's name.</summary>
        public const string ShellName = "Workbench shell";

        private ShellPanel _shell;
        private VisualElement _header, _controls, _timeline;
        private Label _description, _chipLabel, _timeLabel, _speedLabel;
        private ShellButton _playButton, _sampleButton;
        private DrawnSheet _playSign;
        private bool _playSaysPause = true;
        private VisualElement _chipDot;

        /// <summary>The run's buttons: how wide each is, the room between two, and the sign at each one's left.</summary>
        private const float RestartWidth = 130f, PlayWidth = 116f, StepBackWidth = 146f, StepWidth = 98f, ControlGap = 8f, SignLeft = 14f, SignSize = 14f;
        private ShellSlider _slider;
        private TextField _runToField;

        /// <summary>The shell's panel: the toolbar, and in time the rest of the workbench's interface.</summary>
        public ShellPanel Shell => _shell;

        /// <summary>What the chip by the controls says now.</summary>
        public string ChipText => _chipLabel?.text;

        /// <summary>The chip by the controls, which a test measures.</summary>
        public VisualElement Chip => _chipLabel?.parent;

        /// <summary>What the speed between SLOWER and FASTER says now.</summary>
        public string SpeedText => _speedLabel?.text;

        /// <summary>What the time label beside the slider says now: <c>t = 11.0 ns</c>.</summary>
        public string MomentText => _timeLabel?.text;

        private void BuildToolbar(SchematicPalette palette)
        {
            _shell = ShellPanel.Create(ShellName, transform);
            _shell.Visible = false;

            // The timeline first, so the controls are drawn over it: a long notice on the chip runs down over its row.
            BuildHeader(palette);
            BuildTimeline(palette);
            BuildControls(palette);
            BuildExerciseControls(palette);
            BuildProgramChip(palette);
        }

        /// <summary>A strip across the top of the window, in from its edges (<see cref="FitToolbar"/>).</summary>
        private VisualElement Strip(string name, float top, float height)
        {
            VisualElement strip = ShellTheme.Box(name, UiTheme.Margin, top, 0f, height);
            _shell.Root.Add(strip);
            return strip;
        }

        /// <summary>
        /// The strips made as wide as a window <paramref name="window"/> wide leaves them: each its whole width in from the
        /// edges.
        /// </summary>
        private void FitToolbar(float window)
        {
            float width = Mathf.Max(0f, window - 2f * UiTheme.Margin);

            // A window too narrow for the menus and the whole of the open circuit's name gives the name what they leave.
            float chip = Mathf.Clamp(width - _headerFree - KeyRoom, SampleLeast, _chipTextWidth + 40f);
            if (_sampleButton != null)
            {
                _sampleButton.style.width = chip;
                if (chip < _chipTextWidth + 40f)
                    ShellTheme.Ellipsis(_sampleButton);   // which clips its key off it too: only where it is needed
                else
                    _sampleButton.style.overflow = Overflow.Visible;
            }
            _headerEnd = chip + KeyRoom + 16f;
            if (_description != null)
                _description.style.right = _headerEnd;
            if (_header != null)
                _header.style.width = width;
            if (_controls != null)
                _controls.style.width = width;
            LayToolbar();
        }

        /// <summary>The least the open circuit's name is given in the header.</summary>
        private const float SampleLeast = 120f;

        private void BuildHeader(SchematicPalette palette)
        {
            _header = Strip("header", TitleTop, HeaderHeight);

            VisualElement mark = BrandView.Mark(MarkSize), title = BrandView.Letters(TitleHeight, palette.Text);
            ShellTheme.Place(mark, 0f, 0.5f * (HeaderHeight - MarkSize), MarkSize, MarkSize);
            _header.Add(mark);
            float titleLeft = MarkSize + 10f;
            ShellTheme.Place(title, titleLeft, 0.5f * (HeaderHeight - TitleHeight), BrandView.LettersWidth(TitleHeight), TitleHeight);
            _header.Add(title);

            // The app's menus after its name (Part 15a).
            float left = titleLeft + BrandView.LettersWidth(TitleHeight) + 18f;
            left = MenuChip(HomeButton, "HOME", left, ShowHome, palette);
            left = MenuChip(FileButton, "FILE", left, OpenFileMenu, palette);
            left = MenuChip(ExercisesButton, "EXERCISES", left, ShowExercises, palette);
            left = MenuChip(HelpButton, "HELP", left, OpenHelpMenu, palette);
            left = MenuChip(SettingsButton, "SETTINGS", left, OpenSettings, palette);
            _headerFree = left + 12f;

            // What is open, at the header's right: a click lists the samples, and its key, beside it, steps to the next.
            float sampleWidth = 0f;
            for (int i = 0; i < WorkbenchSamples.Chip.Count; i++)
                sampleWidth = Mathf.Max(sampleWidth, UiTheme.TextWidth(SampleCaption(i), UiType.Body));
            float width = sampleWidth + 40f;
            _chipTextWidth = sampleWidth;
            _sampleButton = ShellTheme.Button(SampleButton, ChipCaption(_sample), palette, OpenSampleMenu);
            ShellTheme.PlaceRight(_sampleButton, 0f, (HeaderHeight - SampleHeight) * 0.5f, width, SampleHeight);
            ShellTheme.KeyBeside(_sampleButton, SampleHeight, "S", palette);
            _header.Add(_sampleButton);

            // What describes the sample, past the menus, as far as SAMPLE's key: two lines of it, cut short where it runs longer.
            _description = ShellTheme.Label("description", "", UiType.Caption, palette.TextDim);
            ShellTheme.Place(_description, left + 12f, 0f, -1f, HeaderHeight);
            _headerEnd = width + KeyRoom + 16f;
            _description.style.right = _headerEnd;
            _header.Add(_description);
            Describe(Says());
        }

        private string _descriptionSays = "";

        /// <summary>
        /// The header describes what is open in <paramref name="says"/>, on two lines, as many of its words as they hold. One
        /// line held some seventy characters and most samples' and exercises' run to twice that, so nearly every one was cut.
        /// </summary>
        private void Describe(string says)
        {
            _descriptionSays = says ?? "";
            FitDescription();
        }

        /// <summary>The description cut into its lines for the header's width as it is.</summary>
        private void FitDescription()
        {
            if (_description == null)
                return;
            float room = Window.x - 2f * UiTheme.Margin - _headerFree - _headerEnd;
            string fitted = room < 120f ? "" : string.Join("\n", UiTheme.Lines(_descriptionSays, room, UiType.Caption, most: 2));
            if (_description.text != fitted)
                _description.text = fitted;
        }

        /// <summary>How tall the header's row is: the title, its line and SAMPLE.</summary>
        private const float HeaderHeight = 40f;

        /// <summary>The logo in the header: the b's side, and how tall the name's letters are.</summary>
        private const float MarkSize = 36f, TitleHeight = 21f;

        /// <summary>One of the app's menus in the header, at <paramref name="left"/>, as wide as its word; where the next goes.</summary>
        private float MenuChip(string name, string caption, float left, System.Action chosen, SchematicPalette palette)
        {
            float width = UiTheme.TextWidth(caption, UiType.Body) + 36f;
            ShellButton chip = ShellTheme.Button(name, caption, palette, chosen);
            ShellTheme.Place(chip, left, (HeaderHeight - SampleHeight) * 0.5f, width, SampleHeight);
            _header.Add(chip);
            return left + width + 8f;
        }

        /// <summary>
        /// The first row of the controls: RESTART, PLAY, STEP BACK and STEP, each with its sign and its key over it, PLAY the
        /// one solid button of the row, and the chip saying what the run is doing, or why playing stopped.
        /// </summary>
        private void BuildControls(SchematicPalette palette)
        {
            _controls = Strip("controls", ControlsTop, UiTheme.ButtonHeight);

            float x = 0f;
            ShellButton Control(string name, string caption, string key, float width, System.Action chosen,
                System.Action<Painter2D, float, float, float> sign, bool solid = false)
            {
                ShellButton button = ShellTheme.Button(name, caption, palette, chosen);
                ShellTheme.Place(button, x, 0f, width, UiTheme.ButtonHeight);
                button.style.paddingLeft = SignLeft + SignSize - 4f;   // the words in the middle of what the sign leaves
                if (solid)
                {
                    ShellTheme.Outline(button, palette.Text, palette.Text);
                    button.style.color = palette.Ground;
                    ShellTheme.Bold(button, true);
                }
                button.Add(Glyphs.Beside(solid ? palette.Ground : palette.TextDim, SignLeft, SignSize, sign));
                ShellTheme.KeyOver(button, width, key, palette);
                _controls.Add(button);
                x += width + ControlGap;
                return button;
            }

            Control(RestartButton, "RESTART", "R", RestartWidth, Restart, Glyphs.Restart);
            _playButton = Control(PlayButton, "PAUSE", "SPACE", PlayWidth, TogglePlay, (painter, left, top, size) =>
            {
                if (_playSaysPause)
                    Glyphs.Pause(painter, left, top, size);
                else
                    Glyphs.Play(painter, left, top, size);
            }, solid: true);
            _playSign = UQueryExtensions.Q<DrawnSheet>(_playButton);
            Control(StepBackButton, "STEP BACK", ",", StepBackWidth, () => StepEdge(forward: false), Glyphs.StepBack);
            Control(StepButton, "STEP", ".", StepWidth, () => StepEdge(forward: true), Glyphs.Step);

            // The chip takes the row's room right of STEP, as far as a sentence needs, one line high. A notice longer than
            // that -- a refusal naming every cell of the library -- takes the lines it needs, down over the timeline's row
            // until the next thing is done, where it was cut short with an ellipsis after NAND2 (the Part 14g smoke test).
            // It takes no clicks, so the slider under it still does.
            VisualElement chip = ShellTheme.Chip("chip", palette);
            ShellTheme.Place(chip, ChipLeft, 9f, -1f, ChipLineHeight);
            chip.style.height = StyleKeyword.Auto;
            chip.style.minHeight = ChipLineHeight;
            chip.style.right = 0f;
            chip.style.maxWidth = ChipMostWidth;
            chip.style.flexDirection = FlexDirection.Row;
            chip.style.alignItems = Align.Center;
            _chipDot = new VisualElement { name = "dot", pickingMode = PickingMode.Ignore };
            _chipDot.style.width = _chipDot.style.height = 8f;
            _chipDot.style.marginLeft = 8f;
            _chipDot.style.flexShrink = 0f;
            _chipDot.style.borderTopLeftRadius = _chipDot.style.borderTopRightRadius = _chipDot.style.borderBottomLeftRadius = _chipDot.style.borderBottomRightRadius = 4f;
            chip.Add(_chipDot);
            _chipLabel = ShellTheme.Label("text", "", UiType.Caption, palette.TextDim, TextAnchor.MiddleLeft);
            _chipLabel.style.flexGrow = 1f;
            _chipLabel.style.flexShrink = 1f;
            _chipLabel.style.whiteSpace = WhiteSpace.Normal;
            _chipLabel.style.paddingTop = _chipLabel.style.paddingBottom = 2f;   // a line and these within the chip's one line
            _chipLabel.style.paddingLeft = _chipLabel.style.paddingRight = 8f;
            chip.Add(_chipLabel);
            _controls.Add(chip);
        }

        /// <summary>
        /// The second row of the controls: the slider through the run, the speed between SLOWER and FASTER with their keys
        /// beside them, the RUN TO field, and the moment it is at.
        /// </summary>
        private void BuildTimeline(SchematicPalette palette)
        {
            _timeline = Strip("timeline", TimelineTop, UiTheme.ButtonHeight);

            // Right to left: the moment, RUN TO, the speed; the slider takes what is left.
            _timeLabel = ShellTheme.Label("time", "", UiType.Body, palette.Text, TextAnchor.MiddleRight);
            ShellTheme.PlaceRight(_timeLabel, 0f, 0f, TimeWidth, UiTheme.ButtonHeight);
            _timeline.Add(_timeLabel);
            float right = TimeWidth + RowGap;

            // A time with a unit or without -- 40, 40 ns, 1.5 us -- read in the run's unit (TimeText).
            _runToField = ShellTheme.Field(RunToField, _model.Unit, SchematicPalette.Current, SetRunTo);
            ShellTheme.PlaceRight(_runToField, right, 4f, RunToFieldWidth, UiTheme.ButtonHeight - 8f);
            _timeline.Add(_runToField);

            Label runToCaption = ShellTheme.Label("run to caption", "RUN TO", UiType.Caption, palette.TextDim, TextAnchor.MiddleRight);
            ShellTheme.PlaceRight(runToCaption, right + RunToFieldWidth + 6f, 0f, RunToCaptionWidth, UiTheme.ButtonHeight);
            _timeline.Add(runToCaption);
            right += RunToFieldWidth + 6f + RunToCaptionWidth + RowGap * 2f;

            float small = UiTheme.ButtonHeight - 8f;
            ShellButton faster = ShellTheme.Button(FasterButton, "+", palette, () => ChangeSpeed(1));
            ShellTheme.PlaceRight(faster, right + KeyRoom, 4f, SpeedButtonWidth, small);
            ShellTheme.KeyAfter(faster, SpeedButtonWidth, small, "]", palette);
            _timeline.Add(faster);
            right += KeyRoom + SpeedButtonWidth;

            _speedLabel = ShellTheme.Label("speed", SpeedCaption(_speed, _model.Unit), UiType.Caption, palette.Text, TextAnchor.MiddleCenter);
            ShellTheme.PlaceRight(_speedLabel, right, 0f, SpeedLabelWidth, UiTheme.ButtonHeight);
            _timeline.Add(_speedLabel);
            right += SpeedLabelWidth;

            ShellButton slower = ShellTheme.Button(SlowerButton, "-", palette, () => ChangeSpeed(-1));
            ShellTheme.PlaceRight(slower, right, 4f, SpeedButtonWidth, small);
            ShellTheme.KeyBeside(slower, small, "[", palette);
            _timeline.Add(slower);
            right += SpeedButtonWidth + KeyRoom + RowGap;

            _slider = ShellTheme.Slider(TimeSlider, palette);
            _slider.Says = at => MomentWritten(at);
            _slider.highValue = (float)_model.End;
            ShellTheme.Place(_slider, 0f, 0f, -1f, UiTheme.ButtonHeight);
            _slider.style.right = right;
            _slider.Changed += value => { Pause(); Seek(value); };
            _timeline.Add(_slider);
        }

        // -----------------------------------------------------------------
        // What the rest of the panel says through the toolbar
        // -----------------------------------------------------------------

        private static void SetText(TextElement label, string text)
        {
            if (label != null && !ReferenceEquals(label.text, text))
                label.text = text;
        }

        /// <summary>RUN TO shows the moment playing stops at, from its start.</summary>
        private void ShowRunTo(string text) => _runToField?.SetValueWithoutNotify(text);

        private readonly char[] _momentChars = new char[64];

        /// <summary>A moment as the slider writes it: to a tenth, in the run's unit.</summary>
        private string MomentWritten(double at) =>
            new string(_momentChars, 0, TimeText.Write(TimeText.Tenths(at, _model.End) / 10.0, 1, _model.Unit, _momentChars));

        /// <summary>How many frames apart the busy stretches are found again while a run is still being made.</summary>
        private const int ActivityEvery = 30;

        /// <summary>The model, its run, its rows and the slider's bars that its heights were last found for.</summary>
        private (WorkbenchModel Model, int Run, int Rows, int Stretches) _activityOf;

        /// <summary>The time slider's bars and the waves' range bar's: how busy each stretch of the run is, as far as it is made.</summary>
        private void TickActivity()
        {
            if (_slider == null || _model == null)
                return;
            int stretches = _slider.Stretches;
            var of = (_model, _model.RunVersion, _model.RowsVersion, stretches);
            if (stretches == 0 || _activityOf == of)
                return;
            if (!_model.Complete && _activityOf.Model == _model && _activityOf.Stretches == stretches && UnityEngine.Time.frameCount % ActivityEvery != 0)
                return;
            _activityOf = of;
            var activity = new float[stretches];
            RunActivity.Fill(_model, activity);
            _slider.Activity(activity);
            activity = new float[WaveRangeBar.Stretches];
            RunActivity.Fill(_model, activity);
            _wavesRange?.Activity(activity);
        }

        /// <summary>The slider made for a run <paramref name="end"/> long.</summary>
        private void SliderEnd(double end)
        {
            if (_slider != null)
                _slider.highValue = (float)end;
        }

        /// <summary>The words carrying the unit that are not made again with the stage: the speed, and RUN TO's.</summary>
        private void Relabel()
        {
            SetText(_speedLabel, SpeedCaption(_speed, _model.Unit));
            ShellTheme.Placeholder(_runToField, _model.Unit);
        }
    }
}
