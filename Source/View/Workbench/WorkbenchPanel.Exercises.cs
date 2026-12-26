using System.Collections.Generic;
using BitSorter.Board;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// The exercises on the workbench (Part 15d): EXERCISES in the header lists them, chapter by chapter, solved ones and
    /// the next one marked, and the start page has a column of its own to carry on from. An exercise open is a document
    /// like a circuit, kept under its id -- for the thirty, the 4.x level's name -- with its test, its library
    /// and the blocks it stocks locked (<see cref="BoardEditor"/>). The header says its number, title and goal; GOAL opens
    /// its brief, the hint behind an item; CHECK grades it, every failed check a TRANSCRIPT line that goes to its moment,
    /// and once it is solved a card says what it took and the student's best, and offers the next.
    /// </summary>
    /// <remarks>
    /// Only the student's own numbers are shown: what this design took, and what theirs did before (CLAUDE.md, "The line
    /// is ranking, not measurement"). An exercise opened and an exercise solved are reported as a level started and solved,
    /// under its id, once a session -- the same two events and the same parameter as ever.
    /// </remarks>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>
        /// The EXERCISES chip, the page's name, and the names of GOAL and CHECK. WRITE IT and DRAW IT stood beside them (Part
        /// 15e) until 5.1, when the CODE / DRAWING switch every circuit has took their place (Ahmad's choice, 2026-11-11).
        /// </summary>
        public const string ExercisesButton = "Workbench exercises", ExercisesPageName = "Workbench exercises page",
            GoalButton = "Workbench goal", CheckButton = "Workbench check";

        /// <summary>What is said the first time an exercise's answer becomes code: what it is held to (it was WRITE IT's).</summary>
        public const string AnsweredInCode =
            "written as code: gates only, as the header says. Ctrl+Enter applies what you type, and CHECK grades it as a drawing";

        /// <summary>The start page's items for the exercises: carry on with the next, and the whole list.</summary>
        public const string StartContinueItem = StartItem + "continue", StartExercisesItem = StartItem + "exercises";

        /// <summary>The name of the EXERCISES page's item for <paramref name="id"/>.</summary>
        public static string ExerciseItem(string id) => "Workbench exercise " + id;

        /// <summary>What the header's line says while the EXERCISES page is up.</summary>
        public const string ExercisesSays = "Pick an exercise: each is a circuit to build and CHECK.";

        private Exercise _exercise;
        private VisualElement _exercisesPage;
        private Label _exercisesProgress, _exercisesNotice, _startProgress;
        private ShellButton _goalButton, _checkButton, _startContinue;
        private readonly Dictionary<string, (ShellButton Item, Label Status)> _exerciseItems = new Dictionary<string, (ShellButton, Label)>();
        private ExerciseCard _exerciseCard;
        private string _exerciseNote;

        /// <summary>The exercise open, or null for a circuit of the student's own.</summary>
        public Exercise ExerciseOpen => _exercise;

        /// <summary>The exercise's card: its brief, and the solved card.</summary>
        public ExerciseCard ExerciseCard => _exerciseCard;

        /// <summary>The grade the last CHECK gave, or null.</summary>
        public Grade LastGrade { get; private set; }

        /// <summary>What the header's line says now: the goal of the exercise open, a sample's line, or a page's.</summary>
        public string Description => _description != null ? _descriptionSays : null;

        /// <summary>Whether the EXERCISES page is up.</summary>
        public bool ExercisesShowing => _exercisesPage != null && _exercisesPage.style.display == DisplayStyle.Flex;

        /// <summary>Whether a page covers the circuit -- the start page or EXERCISES -- so nothing under it takes a key.</summary>
        private bool PageShowing => StartPageShowing || ExercisesShowing || AnotherPageShowing;

        /// <summary>What the EXERCISES page says under its lists: the last notice given while it was up.</summary>
        public string ExercisesNotice => _exercisesNotice != null ? _exercisesNotice.text : null;

        /// <summary>What the start page says of the next exercise, on its CONTINUE item.</summary>
        public string StartContinueCaption => _startContinue != null ? _startContinue.text : null;

        /// <summary>What the EXERCISES page's item for <paramref name="id"/> says beside it: SOLVED, NEXT or nothing.</summary>
        public string ExerciseStatus(string id) => _exerciseItems.TryGetValue(id, out var item) ? item.Status.text : null;

        private static bool Solved(string id)
        {
            ProgressStore store = Store();
            return store != null && store.IsComplete(id);
        }

        /// <summary>Whether an exercise is solved, by a store found once rather than once an exercise.</summary>
        private static System.Func<string, bool> SolvedIn(ProgressStore store) => id => store != null && store.IsComplete(id);

        /// <summary>The header's line: the exercise's goal while one is open in place 0, or the sample's line.</summary>
        private string Says() => _sample == 0 && _exercise != null ? _exercise.Goal : WorkbenchSamples.Chip[_sample].Says;

        /// <summary>CHECK's last verdict, which the chip wears its colour for while it says it.</summary>
        private string _verdict;
        private int _chipWears = -1;

        /// <summary>
        /// The chip's edge and words for what it says: CHECK's verdict bold, in the error's colour where it failed and the
        /// accent where it is solved. A failed check was in the same small grey as "waiting", and went unseen. **What the run is
        /// doing wears no box** (2026-12-26), only a dot, lit while changes are on their way: "waiting" stood in a box as wide as a
        /// long refusal needs. Anything else said -- a notice, why playing stopped -- has the box.
        /// </summary>
        private void DressChip(string says)
        {
            int running = InFlightWords(says);
            int wears = running > 0 ? 4 : running == 0 ? 3
                : _verdict == null || !ReferenceEquals(says, _verdict) ? 0 : LastGrade != null && LastGrade.Solved ? 1 : 2;
            if (wears == _chipWears || Chip == null)
                return;
            _chipWears = wears;
            SchematicPalette palette = SchematicPalette.Current;
            bool status = wears >= 3, verdict = wears == 1 || wears == 2;
            Color colour = wears == 1 ? palette.Accent : palette.Unknown;
            ShellTheme.Outline(Chip, status ? palette.Ground : verdict ? colour : palette.ChipEdge, status ? palette.Ground : palette.Chip);
            _chipLabel.style.color = verdict ? palette.Legible(colour, palette.Chip) : palette.TextDim;
            ShellTheme.Bold(_chipLabel, verdict);
            _chipDot.style.display = status ? DisplayStyle.Flex : DisplayStyle.None;
            _chipDot.style.backgroundColor = wears == 4 ? palette.Playhead : palette.Muted;
        }

        /// <summary>Whether the chip's words are the run's own: 1 for changes on their way, 0 for none and for a run settled, -1 for anything else.</summary>
        private int InFlightWords(string says)
        {
            if (ReferenceEquals(says, _settledText))
                return 0;
            for (int i = 0; i < _inFlightTexts.Length; i++)
                if (ReferenceEquals(says, _inFlightTexts[i]))
                    return i == 0 ? 0 : 1;
            return -1;
        }

        /// <summary>How the exercise open is headed: its number in the run and its title.</summary>
        private string ExerciseHeading(Exercise exercise) => ExerciseRun.Heading(ExerciseRun.NumberOf(ExerciseCatalog.Run, exercise.Id), exercise);

        // -----------------------------------------------------------------
        // Opening one
        // -----------------------------------------------------------------

        /// <summary>
        /// Opens the exercise <paramref name="id"/>: the circuit open kept first, under its own key, and the exercise's own
        /// document built -- the student's answer kept from before, made the exercise's again, or the exercise as it starts --
        /// and its brief put up.
        /// </summary>
        public void OpenExercise(string id)
        {
            if (Root == null)
                return;
            Exercise exercise = ExerciseRun.Find(ExerciseCatalog.Run, id);
            if (exercise == null)
            {
                Notice("there is no exercise " + id);
                return;
            }

            if (exercise == _exercise && _sample == 0)
            {
                HideExercises();
                HideOtherPages();   // Settings or the credits, HELP's TUTORIAL chosen over them (the 15g-2 review)
                LeaveHome();   // open already: building it again would lose its selection and undo
                return;
            }
            LeaveTheTypedCode();   // the code on screen kept with the circuit (Part 16d's sweep)

            KeepMyCircuit(now: true);
            MarkKept();   // kept: nothing of it, nor what is typed into it, is written under the exercise's key
            _exercise = exercise;
            _documentKey = exercise.Id;
            _exerciseNote = null;

            HideExercises();
            ShowSample(0, underThePage: false);   // asked already, before the key changed: never asked under the new one
            if (_session != null && _session.Project.TopModule?.IsWritten == true)
                _session.ShowCodeOf(_session.Project.Top);   // an answer written in code reopens on its code (the review of #111)
            OpenGoal();
            if (_exerciseNote != null)
                Notice(_exerciseNote);
        }

        /// <summary>
        /// The exercise's document: the student's answer the save keeps under its id, made the exercise's again
        /// (<see cref="Exercise.Adopt"/>); or, with none, the exercise as it starts. A kept circuit that is no answer to it
        /// is not lost: it is moved to a circuit of its own, with the code typed into it and not applied, and the notice says
        /// where. (A 4.x board of the exercise's level
        /// was migrated here too, until Part 16a.)
        /// </summary>
        private Project ExerciseDocument(Exercise exercise)
        {
            var problems = new List<string>();
            ProgressStore store = Store();
            if (store != null)
            {
                if (store.TryGetProject(exercise.Id, out Project kept, problems) && kept.TopModule != null)
                {
                    Project adopted = exercise.Adopt(kept, problems);
                    if (adopted != null)
                        return adopted;

                    // No answer to it now -- the exercise changed under it -- so a circuit of the student's own, unlocked,
                    // with its test as it was (the #88 review: renamed, it kept the exercise's lock and could not be edited).
                    string name = Documents.FreeName(DocumentKeys(), exercise.Title + " old");
                    Project own = kept with
                    {
                        Settings = (kept.Settings ?? new ProjectSettings()) with { Exercise = null, Library = null, RegisterStart = null },
                    };
                    store.SetProject(Documents.KeyOf(name), own);
                    store.SetDrafts(Documents.KeyOf(name), store.Drafts(exercise.Id));   // what was typed into it goes with it
                    store.RemoveProject(exercise.Id);
                    store.Save();
                    _exerciseNote = "the circuit kept for " + exercise.Title + " no longer fits it, so it opens fresh: yours is kept as " +
                                    name + ", in FILE, OPEN";
                }
            }

            problems.Clear();
            Project fresh = exercise.ToProject(problems);
            if (fresh == null)
                Debug.LogError($"BitSorter: the exercise {exercise.Id} did not open: {string.Join(" ", problems)}");
            return fresh ?? WorkbenchSamples.Blank();
        }

        /// <summary>Back to a circuit of the student's own: what opening one, or making one, does first.</summary>
        private void LeaveTheExercise()
        {
            _exercise = null;
            _goalPending = false;
            _exerciseCard?.Close();
        }

        /// <summary>GOAL and CHECK on the controls' row while an exercise is open in place 0, the chip beside them made room for.</summary>
        private void ShowExerciseControls()
        {
            bool shown = _exercise != null && _sample == 0;
            DisplayStyle display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (_goalButton != null)
                _goalButton.style.display = display;
            if (_checkButton != null)
                _checkButton.style.display = display;
            LayToolbar();
        }

        /// <summary>The session whose answer was last seen written as code, and how many times (5.1).</summary>
        private WorkbenchSession _writtenSeenOf;
        private int _writtenSeen;

        /// <summary>
        /// What a written answer is held to, said once each time an exercise's drawn answer becomes code (5.1): typed into
        /// through the CODE switch and applied, where WRITE IT said it as it wrote the answer.
        /// </summary>
        private void TickAnsweredInCode()
        {
            if (_session == null)
                return;
            if (!ReferenceEquals(_writtenSeenOf, _session))
            {
                _writtenSeenOf = _session;
                _writtenSeen = _session.DrawnWritten;
                return;
            }
            if (_session.DrawnWritten == _writtenSeen)
                return;
            _writtenSeen = _session.DrawnWritten;
            if (_exercise != null && _sample == 0 && _session.Project.TopModule?.IsWritten == true)
                Notice(AnsweredInCode);
        }

        // -----------------------------------------------------------------
        // GOAL and CHECK
        // -----------------------------------------------------------------

        /// <summary>
        /// The exercise's brief, under GOAL: its heading, its goal, and its hint behind an item. GOAL shown in this frame has no
        /// place yet -- UI Toolkit lays it out the next -- so the brief waits for it (<see cref="OpenPendingGoal"/>): opened
        /// at once, it went up at the window's left edge (the 15d shots).
        /// </summary>
        public void OpenGoal()
        {
            if (_exercise == null || _exerciseCard == null)
                return;
            if (_goalButton == null || float.IsNaN(_goalButton.layout.width) || _goalButton.layout.width <= 0f)
            {
                _goalPending = true;
                return;
            }

            _goalPending = false;
            _exerciseCard.Opener = _goalButton;
            _exerciseCard.Brief(UnderTheChip(GoalButton), ExerciseHeading(_exercise), _exercise.Goal, _exercise.Hint);
        }

        /// <summary>GOAL: the brief put up, or taken down again.</summary>
        private void GoalPressed()
        {
            if (_exerciseCard != null && _exerciseCard.IsOpen && !_exerciseCard.Solved)
                _exerciseCard.Close();
            else
                OpenGoal();
        }

        /// <summary>The brief asked for before GOAL had its place, up once it has; dropped if the exercise was left meanwhile.</summary>
        private void OpenPendingGoal()
        {
            if (!_goalPending)
                return;
            if (_exercise == null || _sample != 0 || PageShowing)
                _goalPending = false;
            else
                OpenGoal();
        }

        /// <summary>Whether the brief is waiting for GOAL to be laid out.</summary>
        public bool GoalPending => _goalPending;

        private bool _goalPending;

        /// <summary>
        /// Grades the exercise open: the verdict on the chip, every reason it is not solved at the head of the TRANSCRIPT --
        /// a failed check at its moment, and the run taken to the first -- or, solved, the solved card. **What it grades is
        /// what the student typed**: code typed and not yet applied is applied first, as EXPORT applies it, and code that does
        /// not apply is not checked, the chip saying why (<see cref="ExerciseRun.Check"/>) -- it graded the document alone, the
        /// last code that applied, and could mark that solved under broken code (the 16d sweep).
        /// </summary>
        public void Check()
        {
            if (_session == null || _exercise == null || _sample != 0)
                return;
            Grade grade = ExerciseRun.Check(_session, _exercise, out string refused);
            if (grade == null)
            {
                Notice(refused);
                return;
            }

            KeepMyCircuit(now: true);
            LastGrade = grade;
            string unit = _session.Unit;

            _transcript.Notes = ExerciseRun.Lines(_exercise, grade, unit);
            _notesAbout = _session.Project;
            _transcriptDrawn = -1;
            _verdict = ExerciseRun.Verdict(_exercise, grade, unit);
            Notice(_verdict);
            LessonsAfterCheck(grade);

            if (!grade.Solved)
            {
                OpenDock();   // what failed is said in the TRANSCRIPT, which a folded dock would hide (Part 16d)
                ShowDockTab(DockTab.Transcript);
                if (grade.Failures.Count > 0)
                {
                    Pause();
                    Seek(grade.Failures[0].Time);
                }
                return;
            }

            ShowSolved(grade, unit);
        }

        /// <summary>The solve kept -- the exercise done, the student's best -- and the solved card up, offering the next.</summary>
        private void ShowSolved(Grade grade, string unit)
        {
            Exercise solved = _exercise;
            ProgressStore store = Store();
            bool hadBest = false, fewer = false, quicker = false;
            int bestGates = 0;
            long? bestSettle = null;
            if (store != null)
            {
                hadBest = store.TryGetExerciseBest(solved.Id, out bestGates, out bestSettle);
                store.MarkComplete(solved.Id);
                (fewer, quicker) = store.RecordExerciseBest(solved.Id, grade.Gates, grade.Settle);
                store.Save();
            }

            string took = "It took " + ExerciseRun.Took(solved, grade, unit) + ".";
            string best = !hadBest ? "Your first solve of it."
                : fewer || quicker ? "Your best before: " + ExerciseRun.Best(solved, bestGates, bestSettle, unit) + ". This one beats it."
                : "Your best: " + ExerciseRun.Best(solved, bestGates, bestSettle, unit) + ".";
            Exercise next = ExerciseRun.Next(ExerciseCatalog.Run, Solved, after: solved.Id);
            _exerciseCard.Solve(UnderTheChip(GoalButton), ExerciseHeading(solved), took, best,
                next != null ? "NEXT: " + ExerciseHeading(next) : null,
                next != null ? () => OpenExercise(next.Id) : (System.Action)null,
                ShowExercises);
        }

        // -----------------------------------------------------------------
        // The EXERCISES page
        // -----------------------------------------------------------------

        /// <summary>Puts EXERCISES up over what is open, the run under it paused; Escape takes it down again.</summary>
        public void ShowExercises()
        {
            HideOtherPages();   // Settings or the credits, under the header it was chosen from (Part 15g)
            if (Root == null || _exercisesPage == null)
                return;
            _homeWhenBack = false;

            CloseThePopups();
            LetGoOnCanvas();
            _codeView?.Bind(null);   // a written block's code, CodeMirror's box in a browser among it, is under the page
            Pause();
            FillExercises();
            _exercisesNotice.text = "";
            _exercisesPage.style.display = DisplayStyle.Flex;
            _exercisesPage.BringToFront();
            Describe(ExercisesSays);
        }

        /// <summary>Takes EXERCISES down, back to what is under it: the start page, or what is open.</summary>
        private void HideExercises()
        {
            if (!ExercisesShowing)
                return;
            _exercisesPage.style.display = DisplayStyle.None;
            Describe(StartPageShowing ? StartSays : Says());
        }

        private void BuildExercises(SchematicPalette palette)
        {
            _exerciseCard = ExerciseCard.Build(_shell, transform, palette);

            _exercisesPage = new VisualElement { name = ExercisesPageName, pickingMode = PickingMode.Position };
            _exercisesPage.style.position = Position.Absolute;
            _exercisesPage.style.left = 0f;
            _exercisesPage.style.right = 0f;
            _exercisesPage.style.top = TitleTop + HeaderHeight;
            _exercisesPage.style.bottom = 0f;
            _exercisesPage.style.backgroundColor = palette.Ground;
            _exercisesPage.style.flexDirection = FlexDirection.Column;
            _exercisesPage.style.alignItems = Align.Center;
            _exercisesPage.style.paddingTop = 40f;
            _exercisesPage.style.display = DisplayStyle.None;

            Label title = ShellTheme.Label("title", "EXERCISES", UiType.Title, palette.Accent, TextAnchor.MiddleCenter, bold: true);
            _exercisesPage.Add(title);
            _exercisesProgress = ShellTheme.Label("progress", "", UiType.Lead, palette.TextDim, TextAnchor.MiddleCenter);
            _exercisesProgress.style.marginTop = 4f;
            _exercisesPage.Add(_exercisesProgress);

            var columns = new VisualElement { name = "columns", pickingMode = PickingMode.Ignore };
            columns.style.flexDirection = FlexDirection.Row;
            columns.style.marginTop = 28f;
            _exercisesPage.Add(columns);

            IReadOnlyList<Exercise> run = ExerciseCatalog.Run;
            var chapters = ExerciseRun.Chapters(run);
            bool firstColumn = true;
            foreach (IReadOnlyList<int> placed in ExerciseRun.Columns(chapters, ExerciseColumns))
            {
                var column = new VisualElement { name = "column", pickingMode = PickingMode.Ignore };
                column.style.width = ExerciseColumnWidth;
                column.style.marginLeft = firstColumn ? 0f : HomeColumnGap;
                columns.Add(column);
                firstColumn = false;

                bool firstChapter = true;
                foreach (int at in placed)
                {
                    Heading(column, chapters[at].Chapter + "  " + ExerciseRun.ChapterName(chapters[at].Chapter), palette, firstChapter ? 0f : 18f);
                    firstChapter = false;
                    foreach (Exercise exercise in chapters[at].Exercises)
                        ExerciseEntry(column, exercise, palette);
                }
            }

            _exercisesNotice = ShellTheme.Label("notice", "", UiType.Body, palette.Accent, TextAnchor.MiddleCenter);
            _exercisesNotice.style.whiteSpace = WhiteSpace.Normal;
            _exercisesNotice.style.marginTop = 24f;
            _exercisesNotice.style.maxWidth = ExerciseColumns * ExerciseColumnWidth + (ExerciseColumns - 1) * HomeColumnGap;
            _exercisesPage.Add(_exercisesNotice);

            _shell.Root.Add(_exercisesPage);
        }

        /// <summary>An exercise's item on the page: its heading, opening it, and beside it whether it is solved or next.</summary>
        private void ExerciseEntry(VisualElement column, Exercise exercise, SchematicPalette palette)
        {
            string id = exercise.Id;
            ShellButton item = ShellTheme.Button(ExerciseItem(id), "", palette, () => OpenExercise(id));
            item.text = UiTheme.Shortened(ExerciseHeading(exercise), ExerciseColumnWidth - 120f, UiType.Label);
            ShellTheme.Text(item, UiType.Label, palette.Text, TextAnchor.MiddleLeft);
            item.style.height = 30f;
            item.style.marginBottom = 4f;
            item.style.paddingLeft = 12f;

            Label status = ShellTheme.Label("status", "", UiType.Caption, palette.TextDim, TextAnchor.MiddleRight, bold: true);
            status.pickingMode = PickingMode.Ignore;
            status.style.position = Position.Absolute;
            status.style.right = 12f;
            status.style.top = 0f;
            status.style.bottom = 0f;
            item.Add(status);

            column.Add(item);
            _exerciseItems[id] = (item, status);
        }

        /// <summary>The page and the start page's column made again from the save: what is solved, and what is next.</summary>
        private void FillExercises()
        {
            IReadOnlyList<Exercise> run = ExerciseCatalog.Run;
            System.Func<string, bool> isSolved = SolvedIn(Store());
            Exercise next = NextToDo(isSolved);
            int solved = ExerciseRun.SolvedCount(run, isSolved);
            string progress = solved + " of " + run.Count + " solved";

            SchematicPalette palette = SchematicPalette.Current;
            foreach (Exercise exercise in run)
            {
                if (!_exerciseItems.TryGetValue(exercise.Id, out var entry))
                    continue;
                bool done = isSolved(exercise.Id), isNext = next != null && exercise.Id == next.Id;
                entry.Status.text = done ? "SOLVED" : isNext ? "NEXT" : "";
                entry.Status.style.color = isNext ? palette.Accent : palette.TextDim;
            }

            if (_exercisesProgress != null)
                _exercisesProgress.text = progress;
            if (_startProgress != null)
                _startProgress.text = progress;
            _startMarks?.MarkDirtyRepaint();
            if (_startContinue != null)
            {
                _startContinue.text = next == null ? "EVERY ONE SOLVED"
                    : UiTheme.Shortened((solved == 0 ? "START: " : "NEXT: ") + ExerciseHeading(next), _homeLook.Width - 40f, _homeLook.Item);
                _startContinue.SetEnabled(next != null);
                // One thing to do next, out of a page of buttons alike: the tutorial until an exercise is solved, then the next.
                ShellTheme.MarkPrimary(_startTutorial, solved == 0, palette);
                _startTutorial.text = solved == 0 ? "START HERE: TUTORIAL" : "TUTORIAL";
                ShellTheme.MarkPrimary(_startContinue, solved > 0 && next != null, palette);
            }
        }

        /// <summary>
        /// The exercise to do next: the one open, while it is unsolved, or the first unsolved after it. It was always the one
        /// after, so the page marked the next exercise while the student was still on this one (the 15f browser smoke test).
        /// </summary>
        private Exercise NextToDo(System.Func<string, bool> solved) =>
            _exercise != null && !solved(_exercise.Id) ? _exercise : ExerciseRun.Next(ExerciseCatalog.Run, solved, after: _exercise?.Id);

        /// <summary>The start page's EXERCISES column: carry on with the next, the whole list, and how far the student is.</summary>
        private void BuildStartExercises(VisualElement columns, SchematicPalette palette)
        {
            VisualElement column = Section(columns, "EXERCISES", palette);
            _startContinue = Item(column, StartContinueItem, "", ContinueExercises, palette);
            Item(column, StartExercisesItem, "ALL EXERCISES", ShowExercises, palette);

            // A mark an exercise, a gap between two chapters: a tall one in the accent for one solved, a low one for one not.
            float tall = _homeLook.Big ? 24f : 10f;
            var marks = new VisualElement { name = "marks", pickingMode = PickingMode.Ignore };
            marks.style.height = tall;
            marks.style.marginTop = 2f;
            marks.style.marginBottom = 6f;
            _startMarks = new DrawnSheet("solved", (painter, width, height) => PaintSolved(painter, width, height, palette));
            marks.Add(_startMarks);
            column.Add(marks);

            _startProgress = ShellTheme.Label("progress", "", _homeLook.Big ? UiType.Heading : UiType.Label, palette.TextDim);
            column.Add(_startProgress);
        }

        private DrawnSheet _startMarks;

        private static void PaintSolved(Painter2D painter, float width, float height, SchematicPalette palette)
        {
            System.Func<string, bool> isSolved = SolvedIn(Store());
            var chapters = ExerciseRun.Chapters(ExerciseCatalog.Run);
            const float chapterGap = 0.9f;   // beside a mark and the gap after it, 1
            float each = width / (ExerciseCatalog.Run.Count + (chapters.Count - 1) * chapterGap), mark = each * 0.7f, x = 0f;
            foreach ((int _, IReadOnlyList<Exercise> exercises) in chapters)
            {
                foreach (Exercise exercise in exercises)
                {
                    bool solved = isSolved(exercise.Id);
                    float top = solved ? 0f : height * 0.65f;
                    painter.fillColor = solved ? palette.Accent : palette.Muted;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(x, top));
                    painter.LineTo(new Vector2(x + mark, top));
                    painter.LineTo(new Vector2(x + mark, height));
                    painter.LineTo(new Vector2(x, height));
                    painter.ClosePath();
                    painter.Fill();
                    x += each;
                }
                x += each * chapterGap;
            }
        }

        /// <summary>CONTINUE on the start page: the next exercise to do, after the one open last.</summary>
        private void ContinueExercises()
        {
            Exercise next = NextToDo(SolvedIn(Store()));
            if (next != null)
                OpenExercise(next.Id);
        }

        /// <summary>How many columns the EXERCISES page has, and how wide each is.</summary>
        private const int ExerciseColumns = 3;

        /// <inheritdoc cref="ExerciseColumns"/>
        private const float ExerciseColumnWidth = 400f;

        /// <summary>How wide GOAL and CHECK are on the controls' row, together.</summary>
        private const float ExerciseControlsWidth = GoalWidth + RowGap + CheckWidth;

        private const float GoalWidth = 100f, CheckWidth = 120f;

        /// <summary>GOAL and CHECK, at the controls' row's right end, shown while an exercise is open.</summary>
        private void BuildExerciseControls(SchematicPalette palette)
        {
            _checkButton = ShellTheme.Button(CheckButton, "CHECK", palette, Check);
            ShellTheme.MarkPrimary(_checkButton, true, palette);
            ShellTheme.PlaceRight(_checkButton, 0f, 0f, CheckWidth, UiTheme.ButtonHeight);
            _controls.Add(_checkButton);

            _goalButton = ShellTheme.Button(GoalButton, "GOAL", palette, GoalPressed);
            ShellTheme.PlaceRight(_goalButton, CheckWidth + RowGap, 0f, GoalWidth, UiTheme.ButtonHeight);
            _controls.Add(_goalButton);

            ShowExerciseControls();
        }
    }
}
