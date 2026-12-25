using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// The settings: a frame-rate counter; the look; reporting; starting over; the credits. A page of the workbench's own since Part
    /// 15g, over what is open and under the header, in the style's own colours -- it was a uGUI screen over everything, in
    /// the 4.x board's colours whatever the style, and Ahmad asked that it look like the start page and that a change of
    /// style through it change everything (2026-10-28). BACK and Escape take it down again.
    /// </summary>
    /// <remarks>
    /// A section is a heading, a line saying what the setting does, and the control. Data used to be a row of the 4.x
    /// main menu itself, which had room for a caption and nothing else -- the data switch could say ON or OFF but not what
    /// it was switching. Starting over could not be a menu row at all: it needs a sentence saying what goes, and a question
    /// before it goes.
    ///
    /// **Resetting asks first, and the question cannot be answered by accident.** Pressing RESET PROGRESS puts the
    /// question where the button was and the two answers under it, so a double-click lands on the question, which is not a
    /// button. Enter answers nothing; Escape backs out of the question before it backs out of the page.
    ///
    /// The page scrolls in a short window. As a uGUI screen it had no scroll and shrank to fit instead (<c>FitScale</c>,
    /// which Part 16b removed: nothing shrank to fit once Settings scrolled and the 4.x panels were gone).
    /// </remarks>
    public sealed class SettingsPanel : MonoBehaviour, IHoldsEscape
    {
        [SerializeField] private ProgressTracker _progress;
        [SerializeField] private CreditsPanel _credits;
        [SerializeField] private WorkbenchPanel _workbench;

        private VisualElement _page;
        private ShellButton _data, _counter, _motion, _keys, _reset;
        private Label _status;
        private VisualElement _question;
        private SchematicPalette _palette;

        /// <summary>The frames it last came up and went down in: neither answers that frame's keys twice.</summary>
        private int _openedFrame = -1, _closedFrame = -1;

        /// <summary>Whether the page is up.</summary>
        public bool IsShowing => _page != null && _page.style.display == DisplayStyle.Flex;

        /// <inheritdoc cref="IsShowing"/>
        public bool IsOpen => IsShowing;

        /// <summary>Whether RESET PROGRESS has been pressed and is waiting for an answer.</summary>
        public bool Confirming { get; private set; }

        /// <summary>The page's name in the shell.</summary>
        public const string PageName = "Workbench settings page";

        /// <summary>The controls' names in the shell, which the tests look for.</summary>
        public const string CounterButton = "FPS counter setting";

        /// <inheritdoc cref="CounterButton"/>
        public const string DataButton = "Data setting";

        /// <inheritdoc cref="CounterButton"/>
        public const string ResetButton = "Reset progress";

        /// <inheritdoc cref="CounterButton"/>
        public const string ConfirmButton = "Confirm reset";

        /// <inheritdoc cref="CounterButton"/>
        public const string CancelButton = "Cancel reset";

        /// <inheritdoc cref="CounterButton"/>
        public const string BackButton = "Settings back";

        /// <inheritdoc cref="CounterButton"/>
        public const string CreditsButton = "Credits";

        /// <inheritdoc cref="CounterButton"/>
        public const string MotionButton = "Motion setting";

        /// <inheritdoc cref="CounterButton"/>
        public const string KeysButton = "Keys setting";

        /// <summary>The line RESET PROGRESS's answer is said in, and the question's.</summary>
        public const string StatusName = "Settings status", QuestionName = "Settings question";

        /// <summary>What SHORTCUT KEYS says for its setting.</summary>
        public static string KeysCaption(bool shown) => shown ? "SHORTCUT KEYS  SHOWN" : "SHORTCUT KEYS  HIDDEN";

        /// <summary>The name of the button that chooses a look.</summary>
        public static string LookButton(Look look) => "Look " + look.Name;

        public const string DisplayHeading = "DISPLAY";
        public const string StyleHeading = "STYLE";
        public const string PrivacyHeading = "PRIVACY";
        public const string ProgressHeading = "PROGRESS";
        public const string AboutHeading = "ABOUT";

        /// <summary>The section headings, in order down the page.</summary>
        public static IReadOnlyList<string> Headings => Sections;

        private static readonly string[] Sections =
            { DisplayHeading, StyleHeading, PrivacyHeading, ProgressHeading, AboutHeading };

        /// <remarks>
        /// Each section says only what its buttons cannot: they already say what they switch, and the screen once read as
        /// a wall of words (2026-09-30).
        /// </remarks>
        public const string DisplayText =
            "The browser sets the frame rate here. The counter shows what it is.";

        /// <summary>STYLE's line: what a look changes, that choosing one loads BitSorter again, and what reduced motion leaves out.</summary>
        public const string StyleText =
            "How the workbench is drawn; BitSorter loads again to switch. Reduced motion drops its glow and flashes.";

        public const string PrivacyText =
            "Reports which exercises people get stuck on. The README lists exactly what is sent.";

        /// <summary>What RESET PROGRESS forgets, and what it keeps (Part 15g: it emptied the whole save, circuits included).</summary>
        public const string ProgressText =
            "Start the exercises over: every solved exercise, its saved answer and best, and the first-time hints " +
            "are forgotten. Your circuits and settings are kept.";

        /// <summary>The question RESET PROGRESS asks.</summary>
        public const string Question = "Start the exercises over? This cannot be undone.";

        /// <summary>What the page says once the exercises have been forgotten.</summary>
        public const string Done = "The exercises start over. Your circuits are kept.";

        /// <summary>The line at the page's foot saying how to leave it.</summary>
        public const string HelpText = "escape to go back";

        private void Awake()
        {
            if (_progress == null) _progress = FindFirstObjectByType<ProgressTracker>();
            if (_credits == null) _credits = FindFirstObjectByType<CreditsPanel>();
            if (_workbench == null) _workbench = FindFirstObjectByType<WorkbenchPanel>();
            UiEscape.Join(this);
        }

        private void OnDestroy() => UiEscape.Leave(this);

        /// <inheritdoc/>
        public bool HoldsEscapeNow => IsShowing || _closedFrame == Time.frameCount;

        private void Update()
        {
            if (!IsShowing)
                return;

            Refresh();

            Keyboard keyboard = UiText.Keyboard;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && _openedFrame != Time.frameCount && UiEscape.TryTake(this))
            {
                if (Confirming)
                    Cancel();
                else
                    Back();
            }
        }

        // -----------------------------------------------------------------
        // Building
        // -----------------------------------------------------------------

        /// <summary>How wide the column of sections is.</summary>
        public const float ColumnWidth = 600f;

        /// <summary>The room between the two columns.</summary>
        public const float ColumnGap = 80f;

        private const float SwitchWidth = 190f, ControlHeight = 44f, ButtonWidth = 240f, AnswerWidth = 200f;
        private const float LookGap = 12f, LookWidth = (ColumnWidth - LookGap) / 2f;
        private const float SectionGap = 26f, RowGap = 10f;

        private void Build()
        {
            _page = _workbench != null ? _workbench.AddPage(PageName, () => Show(false)) : null;
            if (_page == null)
                return;
            _palette = SchematicPalette.Current;

            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "settings scroll" };
            scroll.style.position = Position.Absolute;
            scroll.style.left = scroll.style.right = scroll.style.top = scroll.style.bottom = 0f;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            // The default theme clips a scroll view's viewport, and the shell has no theme: scrolled down, the sections
            // above the page were drawn over the workbench's header.
            scroll.contentViewport.style.overflow = Overflow.Hidden;
            _page.Add(scroll);

            // Two columns under the title (Part 15h): how the game is shown on the left, and what it keeps and
            // where it came from on the right. One column ran past the foot of a 1080 window, and CREDITS, last, was found
            // only by scrolling (Ahmad, 2026-10-28).
            var page = new VisualElement { name = "sections", pickingMode = PickingMode.Ignore };
            page.style.alignSelf = Align.Center;
            page.style.paddingTop = 28f;
            page.style.paddingBottom = 28f;
            page.style.flexShrink = 0f;
            scroll.Add(page);

            Label title = ShellTheme.Label("title", "SETTINGS", UiType.Title, _palette.Accent, TextAnchor.MiddleCenter, bold: true);
            title.style.marginBottom = 24f;
            title.style.flexShrink = 0f;
            page.Add(title);

            var columns = new VisualElement { name = "columns", pickingMode = PickingMode.Ignore };
            columns.style.flexDirection = FlexDirection.Row;
            columns.style.alignItems = Align.FlexStart;
            columns.style.flexShrink = 0f;
            page.Add(columns);
            VisualElement column = Column(columns), right = Column(columns);
            right.style.marginLeft = ColumnGap;

            Section(column, DisplayHeading, DisplayText);
            _counter = Control(Row(column), CounterButton, "", ToggleCounter, SwitchWidth);
            Gap(column);

            BuildStyle(column);
            Gap(column);

            Section(right, PrivacyHeading, PrivacyText);
            _data = Control(Row(right), DataButton, "", ToggleData, ButtonWidth);
            Gap(right);

            Section(right, ProgressHeading, ProgressText);
            BuildReset(right);
            Gap(right);

            // Last, below everything that changes how the game behaves. THE 4.x GAME stood beside CREDITS until Part 16a
            // deleted the game.
            Section(right, AboutHeading, null);
            Control(Row(right), CreditsButton, "CREDITS", OpenCredits, ButtonWidth);

            Label help = ShellTheme.Label("help", HelpText, UiType.Caption, _palette.Muted, TextAnchor.MiddleCenter);
            help.style.marginTop = 20f;
            help.style.flexShrink = 0f;
            page.Add(help);

            // Nothing in a column gives up its height to fit the page: the page scrolls instead. UI Toolkit shrinks a
            // column's children by default, and every row came out ten units short, a slider over the switches above it.
            foreach (VisualElement child in column.Children())
                child.style.flexShrink = 0f;
            foreach (VisualElement child in right.Children())
                child.style.flexShrink = 0f;
            foreach (VisualElement child in _question.Children())
                child.style.flexShrink = 0f;

            // Where the start page has nothing, at the page's top right: the way back.
            ShellButton back = ShellTheme.Button(BackButton, "BACK", _palette, Back);
            back.style.position = Position.Absolute;
            back.style.top = 16f;
            back.style.right = 24f;
            back.style.width = 120f;
            back.style.height = ControlHeight;
            _page.Add(back);
        }

        /// <summary>
        /// STYLE: a button for every look, two to a row, the one in use chosen; then reduced motion and the shortcut keys.
        /// Choosing a look loads BitSorter again in it (<see cref="LookSwitch"/>), so its buttons are coloured once, as they
        /// are built.
        /// </summary>
        private void BuildStyle(VisualElement column)
        {
            Section(column, StyleHeading, StyleText);
            IReadOnlyList<Look> looks = Look.All;
            VisualElement row = null;
            for (int i = 0; i < looks.Count; i++)
            {
                if (i % 2 == 0)
                    row = Row(column);
                Look look = looks[i];
                ShellButton button = Control(row, LookButton(look), look.Title, () => LookSwitch.To(look), LookWidth);
                if (i % 2 == 0)
                    button.style.marginRight = LookGap;
                if (look == Look.Current)
                {
                    ShellTheme.Outline(button, _palette.Accent, _palette.Ground);
                    button.style.color = _palette.Accent;
                }
            }

            VisualElement switches = Row(column);
            _motion = Control(switches, MotionButton, "", () => ReducedMotion.Set(!ReducedMotion.IsOn), LookWidth);
            _motion.style.marginRight = LookGap;
            _keys = Control(switches, KeysButton, "", () => KeyCaps.SetShown(!KeyCaps.Shown), LookWidth);
        }

        /// <summary>The reset button, and in its place once pressed the question it asks and the two answers under it.</summary>
        private void BuildReset(VisualElement column)
        {
            VisualElement row = Row(column);
            _reset = Control(row, ResetButton, "RESET PROGRESS", Ask, ButtonWidth);
            Destructive(_reset);

            // The question takes exactly the button's height, so the answers start below where the button was. Shorter,
            // and the answers came up under the pointer that had just pressed it -- a double-click would have reset.
            _question = new VisualElement { name = QuestionName, pickingMode = PickingMode.Ignore };
            Label text = ShellTheme.Label("text", Question, UiType.Body, _palette.Text);
            text.style.height = ControlHeight;
            _question.Add(text);
            VisualElement answers = Row(_question);
            Control(answers, CancelButton, "CANCEL", Cancel, AnswerWidth).style.marginRight = LookGap * 2f;
            Destructive(Control(answers, ConfirmButton, "YES, RESET", Confirm, AnswerWidth));
            _question.style.display = DisplayStyle.None;
            column.Add(_question);

            _status = ShellTheme.Label(StatusName, "", UiType.Body, _palette.Accent);
            _status.style.height = 24f;
            column.Add(_status);
        }

        /// <summary>A column of sections, the column's width, side by side with the other.</summary>
        private static VisualElement Column(VisualElement columns)
        {
            var column = new VisualElement { name = "column", pickingMode = PickingMode.Ignore };
            column.style.width = ColumnWidth;
            column.style.flexShrink = 0f;
            columns.Add(column);
            return column;
        }

        /// <summary>A heading with a rule under it, then the line saying what the section is for.</summary>
        private void Section(VisualElement column, string heading, string text)
        {
            Label label = ShellTheme.Label("heading", heading, UiType.Label, _palette.Text, TextAnchor.LowerLeft, bold: true);
            label.style.letterSpacing = 6f;
            column.Add(label);

            var rule = new VisualElement { name = "rule", pickingMode = PickingMode.Ignore };
            rule.style.height = 1f;
            rule.style.marginTop = 4f;
            rule.style.marginBottom = 8f;
            rule.style.backgroundColor = _palette.Outline;
            column.Add(rule);

            // A section can be a heading over a single button that says what it does.
            if (string.IsNullOrEmpty(text))
                return;
            Label description = ShellTheme.Label("description", text, UiType.Body, _palette.Text, TextAnchor.UpperLeft);
            description.style.whiteSpace = WhiteSpace.Normal;
            description.style.marginBottom = 12f;
            column.Add(description);
        }

        private static VisualElement Row(VisualElement column)
        {
            var row = new VisualElement { name = "row", pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginBottom = RowGap;
            column.Add(row);
            return row;
        }

        private static void Gap(VisualElement column)
        {
            var gap = new VisualElement { name = "gap", pickingMode = PickingMode.Ignore };
            gap.style.height = SectionGap - RowGap;
            column.Add(gap);
        }

        private ShellButton Control(VisualElement row, string name, string caption, System.Action clicked, float width)
        {
            ShellButton button = ShellTheme.Button(name, caption, _palette, clicked);
            button.style.width = width;
            button.style.height = ControlHeight;
            button.style.marginLeft = button.style.marginTop = button.style.marginBottom = 0f;
            row.Add(button);
            return button;
        }

        /// <summary>A button that destroys something, in the colour the waves draw an x in (<see cref="ShellTheme.Destructive"/>).</summary>
        private void Destructive(ShellButton button) => ShellTheme.Destructive(button, _palette);

        // -----------------------------------------------------------------
        // Contents
        // -----------------------------------------------------------------

        /// <summary>
        /// Every frame the page is up, because a setting can change from outside it and the button has to agree. The captions are constants, and a text the same as it was is
        /// not set again.
        /// </summary>
        private void Refresh()
        {
            Caption(_data, GameAnalytics.Reporting ? "DATA  ON" : "DATA  OFF");
            Caption(_motion, ReducedMotion.IsOn ? "REDUCED MOTION  ON" : "REDUCED MOTION  OFF");
            Caption(_keys, KeysCaption(KeyCaps.Shown));
            Caption(_counter, CounterCaption(FrameRate.ShowsCounter));
        }

        private static void Caption(ShellButton button, string caption)
        {
            if (button != null && button.text != caption)
                button.text = caption;
        }

        private static void ToggleData() => GameAnalytics.SetReporting(!GameAnalytics.Reporting);

        /// <summary>What the counter's switch says.</summary>
        /// <remarks>It names the counter, not the frame rate: "FPS OFF" read as though the frames themselves could be switched off.</remarks>
        public static string CounterCaption(bool on) => on ? "FPS COUNTER  ON" : "FPS COUNTER  OFF";

        private static void ToggleCounter() => FrameRate.SetCounter(!FrameRate.ShowsCounter);

        // -----------------------------------------------------------------
        // Starting over
        // -----------------------------------------------------------------

        private void Ask()
        {
            SetConfirming(true);
            _status.text = string.Empty;
        }

        private void Cancel() => SetConfirming(false);

        private void Confirm()
        {
            if (!Confirming)
                return;
            SetConfirming(false);
            bool reset = _progress != null && _progress.ResetProgress();
            _status.text = reset ? Done : "Nothing to reset.";
        }

        private void SetConfirming(bool confirming)
        {
            Confirming = confirming;
            _reset.parent.style.display = confirming ? DisplayStyle.None : DisplayStyle.Flex;
            _question.style.display = confirming ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // -----------------------------------------------------------------
        // Showing
        // -----------------------------------------------------------------

        /// <summary>Opens the settings over the simulator, as it is, which BACK goes back to (Part 15a; a page of it since 15g).</summary>
        public void OpenOver(WorkbenchPanel workbench)
        {
            _over = workbench;
            Show(true);
        }

        /// <summary>
        /// Opens the settings again where they were, after a change of look has loaded the game again (<see cref="LookSwitch"/>):
        /// over the simulator, which the reload opened.
        /// </summary>
        public void OpenAgain()
        {
            if (_workbench == null)
                return;
            _workbench.Resume();
            OpenOver(_workbench);
        }

        /// <summary>The simulator Settings went over, which BACK goes back to.</summary>
        private WorkbenchPanel _over;

        /// <summary>Settings again, as it was: the credits roll coming back.</summary>
        public void Reopen() => Show(true);

        /// <summary>The credits roll, which comes back here.</summary>
        private void OpenCredits()
        {
            if (_credits == null)
                return;
            Show(false);
            _credits.Open();
        }

        /// <summary>Back to the simulator Settings was opened over.</summary>
        private void Back()
        {
            Show(false);

            WorkbenchPanel over = _over != null ? _over : _workbench;
            _over = null;
            if (over != null)
                over.Resume();   // a reset made from here is shown on what is under it
        }

        /// <summary>
        /// The page up or down. Every visit starts with no question pending and nothing reported, so a reset reported last
        /// time is not mistaken for one just made.
        /// </summary>
        private void Show(bool visible)
        {
            if (visible)
            {
                if (_page == null)
                    Build();
                if (_page == null || _workbench == null)
                    return;
                _workbench.ShowPage(_page);
                SetConfirming(false);
                _status.text = string.Empty;
                _openedFrame = Time.frameCount;
                UiEscape.Opened(this);
                Refresh();
                return;
            }

            if (!IsShowing)
                return;
            _workbench.HidePage(_page);
            _closedFrame = Time.frameCount;
        }
    }
}
