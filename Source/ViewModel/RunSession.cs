using System;
using BitSorter.Board;
using BitSorter.Sim;

namespace BitSorter.ViewModel
{
    /// <summary>
    /// A document compiled and run a slice a frame, with the model that shows it following the run as
    /// it is made.
    /// </summary>
    /// <remarks>
    /// <see cref="WorkbenchModel.Of"/> makes the whole run before anything is shown, which is right for
    /// a test and wrong for the course's processor, whose run takes seconds. This makes it a slice at a
    /// time instead (<see cref="RunSlicer"/>), and the model shows each moment as soon as it has run.
    ///
    /// **The first slice runs inside <see cref="Open"/>**, so a small document is made before the
    /// first frame is drawn -- the reference circuit is, and opens exactly as it did when it was made
    /// in one go -- and the model never reads a history whose first step has not run.
    ///
    /// **A <c>$stop</c> suspends it** (Part 9b-3), and <see cref="RunOn"/> carries it on, the timeline
    /// growing with it when it runs past its end. The timeline is made only once the run has reached its
    /// end: a run suspended short of it is not, and a moment past where it was suspended waits for it to
    /// be run on.
    ///
    /// **A run made already is shown, not made again** (<see cref="MadeRun"/>): an import runs its testbench to find where it
    /// stops, and opening made the same run a second time. The model still reads it a stretch a frame, since reading a long
    /// one takes about as long as half of making it, and until it has read the end the run is still being made to all who ask.
    /// </remarks>
    public sealed class RunSession
    {
        private RunSession(WorkbenchModel model, RunSlicer slicer)
        {
            Model = model;
            Slicer = slicer;
        }

        /// <summary>
        /// Compiles <paramref name="project"/> and makes the first slice of its run, timed by
        /// <paramref name="nowMilliseconds"/>, drawn as <paramref name="layoutOf"/> lays it out (the top without
        /// one). Throws when the document does not compile.
        /// </summary>
        public static RunSession Open(Project project, Func<double> nowMilliseconds,
            int chunkEvents = RunSlicer.ChunkEvents, double budgetMilliseconds = RunSlicer.BudgetMilliseconds,
            Func<Project, CompiledProject, SchematicLayout> layoutOf = null, MadeRun made = null)
        {
            (Design design, SchematicLayout layout, long horizon) = WorkbenchModel.Prepare(project, layoutOf, out CompiledProject compiled);
            if (made != null && made.IsOf(project, compiled, horizon))
            {
                var whole = RunSlicer.OfMade(made.Session, horizon, made.Ended, nowMilliseconds, chunkEvents, budgetMilliseconds);
                var opened = new RunSession(new WorkbenchModel(made.Session, layout, horizon, complete: false, readTo: 0), whole)
                {
                    _reading = true,
                    _now = nowMilliseconds,
                    _budget = budgetMilliseconds,
                    _stretch = Math.Max(1, horizon / 256),
                };
                opened.Read();
                return opened;
            }

            var session = new SimSession(design, null, new SimOptions { Files = ProjectFiles.ForRun(project) });
            var slicer = new RunSlicer(session, horizon, nowMilliseconds, chunkEvents, budgetMilliseconds);

            slicer.Slice();
            return new RunSession(new WorkbenchModel(session, layout, horizon, Made(slicer, horizon)), slicer);
        }

        // A run made already, being read: how much of its time the next stretch takes, by how long the last took.
        private bool _reading;
        private long _stretch;
        private double _budget;
        private Func<double> _now;

        /// <summary>One frame's share of reading a run made already; true when the model has anything new to show.</summary>
        private bool Read()
        {
            double start = _now(), before = start;
            bool grew = false;
            do
            {
                long left = Slicer.Reached - Model.Reached;
                if (_stretch >= left)
                {
                    _reading = false;
                    return Model.ReadOn(long.MaxValue, Made(Slicer, Model.End)) || grew;
                }
                grew |= Model.ReadOn(Model.Reached + _stretch, complete: false);

                double now = _now(), took = now - before;
                before = now;
                if (took < _budget / 4)
                    _stretch *= 2;
                else if (took > _budget)
                    _stretch = Math.Max(1, _stretch / 2);
            }
            while (before - start < _budget);
            return grew;
        }

        /// <summary>Whether the slicer has made the whole of a timeline to <paramref name="end"/>: done, and not suspended short of it.</summary>
        private static bool Made(RunSlicer slicer, long end) =>
            slicer.Done && (slicer.Ended != RunStatus.Suspended || slicer.Reached >= end);

        /// <summary>What shows the run: made again round a new drawing by <see cref="Relayout"/>, the run going on underneath.</summary>
        public WorkbenchModel Model { get; private set; }

        /// <summary>
        /// The run shown round another drawing (Part 10a): an edit that moved a part, or one whose replay is still
        /// being made, is drawn at once over the run there is. The simulation is the same one, read again from
        /// the start of its history, and the moment and the speed stay. A net the drawing has and the run does not
        /// -- a gate just placed -- shows no value until the replay takes over.
        /// </summary>
        public void Relayout(SchematicLayout layout)
        {
            WorkbenchModel old = Model;
            _reading = false;   // read whole, as any drawing of a run there is
            var model = new WorkbenchModel(old.Session, layout, old.End, Made(Slicer, old.End)) { UnitsPerSecond = old.UnitsPerSecond };
            model.Seek(old.Time);
            Model = model;
        }

        public RunSlicer Slicer { get; }

        /// <summary>Whether the run is made and the model has read all of it.</summary>
        public bool Done => Model.Complete;

        /// <summary>Whether a <c>$stop</c> has suspended the run where it has got to: <see cref="RunOn"/> carries it on.</summary>
        public bool Suspended => !_reading && Slicer.Done && Slicer.Ended == RunStatus.Suspended;

        /// <summary>How the run ended, once it has -- for now, if a <c>$stop</c> suspended it; null while it is being made.</summary>
        public RunStatus? Ended => _reading ? null : Slicer.Ended;

        /// <summary>
        /// Carries the run on to <paramref name="horizon"/> or its own end, whichever is later, the timeline
        /// growing to it: after a <c>$stop</c>, or once the run reached its end. False when it cannot go on.
        /// </summary>
        public bool RunOn(long horizon)
        {
            if (_reading || !Slicer.RunOn(horizon))
                return false;

            if (Slicer.Horizon > Model.End)
            {
                Model.Extend(Slicer.Horizon);
                RanOn = true;
            }
            return true;
        }

        /// <summary>
        /// Whether the run has been carried on past its own end: a replay of it goes as far (Part 15h-6c's review). One that
        /// ends where its own testbench does -- another program's, or an undo's -- is never run on to the last one's end.
        /// </summary>
        public bool RanOn { get; private set; }

        /// <summary>
        /// One frame's share of making the run: a slice, then the model reads what it recorded. True
        /// when the model has anything new to show; false once the run is made.
        /// </summary>
        public bool Frame()
        {
            if (Model.Complete)
                return false;
            if (_reading)
                return Read();

            Slicer.Slice();
            return Model.Grow(Made(Slicer, Model.End));
        }

        /// <summary>Makes the rest of the run now: what a capture or a test that needs all of it does.</summary>
        public void Finish()
        {
            if (Model.Complete)
                return;

            _reading = false;
            Slicer.Finish();
            Model.ReadOn(long.MaxValue, Made(Slicer, Model.End));
        }
    }
}
