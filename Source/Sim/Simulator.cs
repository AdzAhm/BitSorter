using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BitSorter.SystemVerilog;

namespace BitSorter.Sim
{
    /// <summary>How a call to <see cref="Simulator.RunTo"/> ended.</summary>
    public enum RunStatus
    {
        /// <summary>Everything up to the time asked for has run.</summary>
        ReachedTime,

        /// <summary>The event budget ran out first; call again to go on. How the browser stays responsive.</summary>
        Paused,

        /// <summary>The run cannot go on: a zero-delay loop never settled, or a process never waited. The messages say where.</summary>
        Stopped,

        /// <summary>The design ended its own run: <c>$finish</c> or <c>$fatal</c>.</summary>
        Finished,

        /// <summary>
        /// The design called <c>$stop</c>: the run is suspended at the end of that time step, and the
        /// next call carries on from the statement after it, as ModelSim's <c>run</c> does.
        /// </summary>
        Suspended,
    }

    /// <summary>What <see cref="Simulator.RunTo"/> did.</summary>
    public readonly struct RunResult
    {
        public readonly RunStatus Status;

        /// <summary>How far time got.</summary>
        public readonly long Time;

        /// <summary>How many events it processed.</summary>
        public readonly long Events;

        internal RunResult(RunStatus status, long time, long events)
        {
            Status = status;
            Time = time;
            Events = events;
        }

        public override string ToString() => $"{Status} at {Time} after {Events} events";
    }

    /// <summary>What a simulator records and how far it lets a time step go.</summary>
    public sealed class SimOptions
    {
        /// <summary>
        /// The most delta cycles one time step may take before the run stops as a zero-delay loop.
        /// A loop that never settles is a design fault, and must never hang a browser tab.
        /// </summary>
        public int MaxDeltas { get; set; } = 10000;

        /// <summary>
        /// The most instructions a process may run without waiting before the run stops: an
        /// <c>always</c> or a loop with no delay or event control in it would otherwise never hand back.
        /// </summary>
        public long MaxProcessSteps { get; set; } = 1_000_000;

        /// <summary>
        /// The most a run may keep in its history -- value changes, transitions and lines printed
        /// together -- before it stops, counted and weighed: at most this many, and at most 80 bytes for
        /// each of them (<see cref="History.RecordedBytes"/>), since a wide value's change holds far more
        /// than a bit's. The default holds a history near 320 MB, well inside a browser tab's 2 GB: a
        /// testbench with no <c>$finish</c>, run to a far-off time, must stop with a message rather than
        /// take the page and the student's work down. It is asked after every delta. The corpus processor
        /// keeps about 230,000 in its 2,716 cycles.
        /// </summary>
        public long MaxRecorded { get; set; } = 4_000_000;

        /// <summary>Whether every value change is recorded. Off, only the starting values are.</summary>
        public bool RecordChanges { get; set; } = true;

        /// <summary>
        /// How time 0 begins (M5): ModelSim's way wherever BitSorter runs, Icarus's for the Icarus oracle. The standard leaves
        /// it open; see <see cref="Sim.StartOrder"/>.
        /// </summary>
        public StartOrder StartOrder { get; set; } = StartOrder.ModelSim;

        /// <summary>Whether transitions in flight are recorded, for the look to draw.</summary>
        public bool RecordTransitions { get; set; } = true;

        /// <summary>
        /// The files <c>$readmemh</c> reads and <c>$writememh</c> writes. Null, a design that asks for
        /// one is told there are none, in the transcript.
        /// </summary>
        public ISimFiles Files { get; set; }
    }

    /// <summary>
    /// The engine: runs a <see cref="Design"/> from time 0, event by event, recording what happens in
    /// its <see cref="History"/>.
    /// </summary>
    /// <remarks>
    /// **Time steps and deltas.** Time jumps from one event to the next. Within a time step, changes
    /// with no delay settle over delta cycles, each in three phases:
    /// - Phase 1 applies everything due: gate and assignment outputs whose delay is up, writes a
    ///   stimulus makes, nonblocking writes in their turn, processes whose delay is up. Every signal
    ///   touched is resolved and, if its value changed, recorded; then whatever reads it is woken.
    /// - Phase 2 evaluates every driver that reads a signal that changed, and each one schedules its
    ///   own next output: after its delay, or in the next delta if it has none.
    /// - Phase 3 runs every process that was woken, in a fixed order (<see cref="Design.Processes"/>),
    ///   each until it waits or ends.
    /// A driver only reads values and schedules its own output, and phase 2 starts only once phase 1
    /// has finished, so no driver sees another's half-done work: **the order drivers are visited in
    /// cannot change the result**, and a test builds the same circuits in shuffled orders and compares
    /// their histories. A process's blocking write is seen at once by the process itself and by the
    /// processes after it -- that is what blocking means -- and by drivers in the next delta.
    ///
    /// **Regions** (IEEE 1800, 4.4). Once a delta leaves nothing active, the processes waiting on
    /// <c>#0</c> run (the inactive region); once that is empty too, the nonblocking writes of the time
    /// step are applied (the NBA region), which may wake more. Only then does time move on. They land in
    /// turn (IEEE 1800, 10.4.2): one to bits an earlier one of the region wrote waits for a delta of its
    /// own, so the value between is a change, and a wait on a variable or a select of one hears it; a wait
    /// on any other expression, and everything else a change sets going, hears only what the last one left,
    /// as ModelSim runs it, and what they wake runs once all have landed (<see cref="TakeNba"/>,
    /// <see cref="ChangedBetween"/>).
    ///
    /// **Inertial delay** (IEEE 1800, 28.16, confirmed against Icarus in Docs/oracle-notes.md): a
    /// driver has at most one change on its way. A new evaluation that gives the same value leaves it
    /// alone; one that gives another value cancels it -- the history records it Swallowed -- and then
    /// schedules the new value, unless the output already has it. So a pulse shorter than the delay
    /// never reaches the output.
    ///
    /// **Finishing.** <c>$finish</c> ends the run at the end of the time step it runs in: the rest of
    /// that step -- other processes, nonblocking writes, <c>#0</c>, continuous assignments -- still
    /// happens, as Icarus does it, so the final values are consistent with each other.
    ///
    /// **Suspending.** <c>$stop</c> suspends the run (IEEE 1800, 20.2) where <c>$finish</c> ends it:
    /// the process that called it waits at the statement after it, the rest of the time step happens
    /// as it would for <c>$finish</c>, and <see cref="RunTo"/> returns <see cref="RunStatus.Suspended"/>.
    /// The next call carries on: that process runs on from where it waited, in the same time step --
    /// its deltas numbered on from the suspended step's, so the history's last change of the time is
    /// still the one it settled on -- and time moves on from there. Icarus, run as the oracle runs it
    /// (<c>vvp -n</c>), ends the run at a <c>$stop</c> instead, so the two agree up to it.
    ///
    /// **The transcript.** <c>$display</c> and its kind write lines into the history's messages, at the
    /// time they run; <c>$write</c> leaves its line open for the next, which is shown as it stands whenever the
    /// run hands back but paused by its budget (<see cref="RunTo"/>). <c>$monitor</c> and <c>$strobe</c>
    /// print once the time step has settled, the monitor first, as Icarus orders them; the monitor only
    /// when one of its values other than the time changed.
    ///
    /// **Time 0.** Every variable starts at x, or at the value it was declared with; every net with a
    /// driver at x, every net without one at z. In the first delta every driver evaluates once, as the
    /// standard has gates and continuous assignments do. Then it begins as <see cref="SimOptions.StartOrder"/>
    /// says (M5). ModelSim's way, the default: in that first delta every <c>always</c> that begins with an event
    /// control sets itself waiting, then the other processes run as written, <c>always_comb</c> and
    /// <c>always_latch</c> last -- so an <c>initial</c> that prints a wire at once sees x, and the drivers' first
    /// values arrive a delta later as changes the waiting processes see. Icarus's: once what has no delay has
    /// settled, every process starts in the design's order, so an <c>initial</c> sees the wire worked out.
    ///
    /// **Allocation.** Events live in a heap array and lists that grow and then stay; once they have
    /// grown, a run with recording off allocates nothing on values of 64 bits or fewer (a test holds
    /// it). Recording grows its buffers by doubling.
    /// </remarks>
    public sealed class Simulator
    {
        /// <summary>What an event is; a <see cref="EventKind.Resume"/> carries its process's generation in <see cref="Event.A"/>.</summary>
        private enum EventKind : byte { DriverUpdate, Write, Resume, Nba, ForceUpdate }

        /// <summary>
        /// Something to happen. A value of up to 64 bits is in <see cref="A"/> and <see cref="B"/>, and a wider one in
        /// <see cref="_wideKept"/> at <see cref="Wide"/>, so an event holds nothing for the garbage collector to follow. A
        /// driver's update carries no value: it is the driver's pending one.
        /// </summary>
        private struct Event
        {
            public EventKind Kind;
            public int Index;
            public int Lowest, Width, Wide;

            /// <summary>The value's a-plane; for a driver's update or a resumption, the token it is known by.</summary>
            public ulong A;
            public ulong B;
        }

        /// <summary>A list of events, read and written in place.</summary>
        private sealed class EventList
        {
            public Event[] Items = new Event[16];
            public int Count;

            public ref Event Add()
            {
                if (Count == Items.Length)
                    Array.Resize(ref Items, Items.Length * 2);
                return ref Items[Count++];
            }

            public void Add(in Event e) => Add() = e;
        }

        /// <summary>A signal as the run holds it: the value last written, and how it takes one.</summary>
        private struct SignalState
        {
            /// <summary>What was last written to it, a force left out; of a signal whose drivers each drive bits of their own, what they drive.</summary>
            public ulong WrittenA, WrittenB, OwnA, OwnB;
            public ulong Mask;
            public int Width;

            /// <summary>Whether its values are two words (<see cref="PackedDesign.Packed"/>).</summary>
            public bool Packed;
            public bool TwoState, Recorded, Apart;

            /// <summary>Whether <see cref="_values"/> is behind its value.</summary>
            public bool Stale;
        }

        /// <summary>A driver as the run holds it: what it drives, and the change on its way.</summary>
        private struct DriverState
        {
            public PackedExpr Code;
            public ulong OutA, OutB, PendingA, PendingB, Mask;
            public ulong Token;
            public int Transition, Target, Lowest, Width;

            /// <summary>Whether what it drives is two words: 64 bits or fewer.</summary>
            public bool Packed;
            public bool Immediate;
        }

        private readonly Design _design;
        private readonly SimOptions _options;
        private readonly History _history;

        /// <summary>What every run of the design shares.</summary>
        private readonly PackedDesign _shared;
        private readonly PackedCode _code;

        /// <summary>Every packed signal's value now, then what working out an expression needs (<see cref="PackedCode"/>).</summary>
        private readonly Planes[] _now0;

        private readonly SignalState[] _signals;

        /// <summary>
        /// Every signal's value as a <see cref="LogicVec"/>: a wide one's and a function's own always, a packed one's only once
        /// <see cref="Values"/> has brought it up to date, for what is not made of steps -- a print, a function's call.
        /// </summary>
        private readonly LogicVec[] _values;

        /// <summary>What was last written to each signal that is not packed.</summary>
        private readonly LogicVec[] _written;

        /// <summary>The packed signals <see cref="_values"/> is behind on.</summary>
        private readonly int[] _stale;
        private int _staleCount;

        /// <summary>The values over 64 bits that events carry, and the places free among them.</summary>
        private readonly List<LogicVec> _wideKept = new List<LogicVec>();
        private readonly List<int> _wideFree = new List<int>();
        private readonly int[][] _driversOf;

        /// <summary>Whether a signal has a driver that drives only some of its bits.</summary>
        private readonly bool[] _sliced;
        private readonly int[][] _fanout;

        private readonly DriverInfo[] _drivers;
        private readonly DriverState[] _states;

        /// <summary>What each driver of over 64 bits drives, and is about to.</summary>
        private readonly LogicVec[] _output;
        private readonly LogicVec[] _pendingValue;

        /// <summary>For a signal over 64 bits whose drivers each drive bits of their own, what they drive, put together as each changes; null for any other.</summary>
        private readonly LogicVec.Pieces[] _pieces;

        private readonly ProcessInfo[] _processes;
        private readonly int[] _pc;

        /// <summary>The wait a process is suspended on, by the counter of its instruction; -1 when it is not waiting on one.</summary>
        private readonly int[] _waitingAt;
        private readonly bool[] _done;

        /// <summary>Each process's event expressions' values when it began to wait, to tell an edge from them.</summary>
        private readonly LogicVec[][] _last;

        /// <summary>The same, for the expressions made of steps.</summary>
        private readonly Planes[][] _lastPacked;

        /// <summary>For a fork's branch, the process that forks it; -1 for every other (Part L5).</summary>
        private readonly int[] _parent;

        /// <summary>The branches of every fork in each process: what <c>wait fork</c> and <c>disable fork</c> reach.</summary>
        private readonly int[][] _children;

        /// <summary>The fork a process is joining, by its counter; <see cref="JoiningAll"/> for <c>wait fork</c>; -1 for none.</summary>
        private readonly int[] _joinPc;

        /// <summary>
        /// Moves on each time a process starts again or is ended from outside, so a resumption it had been
        /// given before -- a delay running out -- is known for stale and dropped.
        /// </summary>
        private readonly int[] _generation;

        /// <summary>The instruction each process is held at -- a wait, a delay, a join -- for <c>disable</c> to tell whether it is inside a block.</summary>
        private readonly int[] _blockedAt;

        /// <summary>
        /// Each process's calls under way of an automatic task that called itself (<see cref="OpCode.Call"/>), innermost
        /// last: the call, where it goes back to, and the task's own signals as the caller had them. Null until it has one.
        /// </summary>
        private readonly List<CallFrame>[] _calls;

        private struct CallFrame
        {
            public CallSpec Spec;
            public int ReturnPc;
            public LogicVec[] Saved;
        }

        /// <summary>How deep an automatic task may call itself, each call inside the last, before the run stops: far past any a course writes.</summary>
        public const int MaxCallDepth = 10_000;

        /// <summary>Where phase 3 has got to in <see cref="_running"/>: a fork's branches go in straight after it.</summary>
        private int _runningAt;

        private const int JoiningAll = -2;

        /// <summary>
        /// The values <c>force</c> and a procedural <c>assign</c> lay over each signal, and for each signal the ones that read
        /// it; null until there is one.
        /// </summary>
        private List<ForceRecord>[] _forces, _forceReaders;

        /// <summary>
        /// One <c>force</c>, or one procedural <c>assign</c> (<see cref="Assigned"/>, M4): its expression's bits from
        /// <see cref="Offset"/>, over the target's bits from <see cref="Lowest"/>.
        /// </summary>
        private sealed class ForceRecord
        {
            public int Signal, Lowest, Width, Offset, Total;
            public Expr Value;
            public int[] Reads;
            public LogicVec Current;

            /// <summary>
            /// A procedural continuous assignment's (IEEE 1800, 10.6.1): laid under every force -- a force wins until it is
            /// released, and then the assign shows again -- and taken away by <c>deassign</c>, never by <c>release</c>.
            /// </summary>
            public bool Assigned;

            /// <summary>A force's value worked out again, which <see cref="Current"/> takes as its update lands, in the next delta.</summary>
            public LogicVec Pending;

            /// <summary>An assign's being worked out again now: what it changes does not set it going again (M4's review).</summary>
            public bool Updating;
        }

        /// <summary>For each signal, the waits that read it.</summary>
        private readonly Waiter[][] _waitersOf;

        private readonly EventHeap _heap = new EventHeap();
        private EventList _current = new EventList();
        private EventList _next = new EventList();
        private readonly EventList _nba = new EventList();

        // The NBA region's updates land in turn (IEEE 1800, 10.4.2; Ahmad's decision, 2026-11-03): as many as land together
        // as touch bits apart, the rest in the deltas after, before anything they wake runs. Where the region has got to in
        // _nba, and for each signal the bits the delta landing now has written, by the chunk's number.
        private int _nbaAt;
        private bool _nbaLanding;
        private int _nbaChunk;
        private readonly int[] _nbaStamp, _nbaLow, _nbaHigh;

        // The signals the landing has changed while updates were still to come, each once, by the region it marked them in:
        // what else their change sets going waits for the last update (ChangedBetween).
        private readonly List<int> _landedChanged = new List<int>();
        private readonly long[] _landedRegion;
        private List<int> _runnable = new List<int>();
        private List<int> _running = new List<int>();
        private readonly List<int> _inactive = new List<int>();

        private readonly int[] _signalStamp;
        private readonly int[] _driverStamp;
        private int _stamp;

        // The race warning (Part 15i-3): within one region of one moment, each change of value carries the process it came
        // from, through drivers of no delay; a process an edge wakes is told of a change it reads, from a process neither it
        // nor the one that made the edge, by a blocking write. Never a nonblocking write: that lands in the NBA region,
        // after every process the edge woke has run.

        private const int NoOrigin = -1, SeveralOrigins = -2;

        /// <summary>The region under way: moved on at every moment, and before its inactive and its NBA regions.</summary>
        private long _region;

        /// <summary>Per signal: the process its change in <see cref="_region"/> came from, and the signal that process wrote.</summary>
        private readonly int[] _origin, _written0;
        private readonly long[] _originRegion;

        /// <summary>Per driver: where what it read this region came from.</summary>
        private readonly int[] _driverOrigin, _driverWritten;
        private readonly long[] _driverOriginRegion;

        /// <summary>Per signal: where a driver's update put on it this region came from, taken if its value changes.</summary>
        private readonly int[] _arriving, _arrivingWritten;
        private readonly long[] _arrivingRegion;

        /// <summary>Per process: whether a change woke it this region, by an edge or not, its signal and where it came from.</summary>
        private readonly long[] _wokenRegion;
        private readonly bool[] _wokenByEdge;
        private readonly int[] _wokenOrigin;
        private readonly int[] _wokenSignal;

        /// <summary>Where the running process's blocking writes come from: itself, or what woke it by a change of value.</summary>
        private int _writer = NoOrigin;

        /// <summary>
        /// The signal its origin wrote, for the warning to name: what the running process writes, or -- woken by a change, as
        /// an always_comb is -- what the process the change came from wrote.
        /// </summary>
        private int _writerWrote = -1;

        /// <summary>Per process woken by a change: the signal the change's origin wrote.</summary>
        private readonly int[] _wokenWrote;

        /// <summary>Each process an edge woke this region: where the edge came from, its signal, and where it took up.</summary>
        private readonly List<(int Process, int Origin, int Clock, int Pc)> _sampled = new List<(int, int, int, int)>();

        /// <summary>
        /// What a process reads from where it takes up to where it next waits -- by its process and that counter -- the
        /// reads one wake makes, a bit a signal, never its whole code's (the 15i-3 review: a check a moment after the edge was taken for one
        /// on it). Made when first needed.
        /// </summary>
        private readonly ulong[][][] _readsFrom;

        /// <summary>Per process: what woke it this region -- the change's origin -- kept for the race's chain of causes.</summary>
        private readonly int[] _wakerOf;
        private readonly long[] _wakerRegion;

        /// <summary>The signals given an origin this region, for the race check to walk rather than every read.</summary>
        private readonly List<int> _markedInRegion = new List<int>();

        /// <summary>Each race said, by its pair of processes: once a run.</summary>
        private readonly HashSet<long> _racesSaid = new HashSet<long>();
        private int _evalEpoch = 1;

        // Each holds a signal or a driver once at most, so none outgrows its array.
        private readonly int[] _dirty, _changed, _toEvaluate;
        private int _dirtyCount, _changedCount, _toEvaluateCount;

        private ulong _tokens;
        private bool _started;
        private bool _processesStarted;

        /// <summary>The processes in the order they start at time 0, under <see cref="StartOrder.ModelSim"/>; null under Icarus's.</summary>
        private readonly int[] _startOrder;
        private bool _finishing;
        private long _now;

        /// <summary>The instructions the run has taken: its processes', and its functions' as each call from an expression ends.</summary>
        private long _steps;
        private int _delta;

        /// <summary>The processes a <c>$stop</c> has suspended, which the next call to <see cref="RunTo"/> carries on.</summary>
        private readonly List<int> _suspended = new List<int>();

        /// <summary>Whether a <c>$stop</c> has run in the time step under way.</summary>
        private bool _suspending;

        /// <summary>Why a function was stopped short (<see cref="FunctionRunner.Stopped"/>), each reason said once a run.</summary>
        private readonly HashSet<string> _functionsStopped = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Whether the next time step carries on the one a <c>$stop</c> suspended, its deltas numbered on from it.</summary>
        private bool _carryingOn;

        /// <summary>The signal <c>$time</c> reads, or -1.</summary>
        private readonly int _time;

        /// <summary>A line <c>$write</c> has begun and nothing has ended yet.</summary>
        private readonly StringBuilder _line = new StringBuilder();
        private PrintSpec _monitor;
        private LogicVec[] _monitorLast;
        private bool _monitorOn = true;
        private readonly List<PrintSpec> _strobes = new List<PrintSpec>();

        public Simulator(Design design, Stimulus stimulus = null, SimOptions options = null)
        {
            _design = design ?? throw new ArgumentNullException(nameof(design));
            _options = options ?? new SimOptions();
            FunctionRunner.TakeStopped();   // a call another run stopped is that run's to say, never this one's

            int signals = design.Signals.Count;
            int drivers = design.Drivers.Count;
            int processes = design.Processes.Count;

            _shared = PackedDesign.Of(design);
            _code = _shared.Code;
            _now0 = _code.NewSlots();
            _signals = new SignalState[signals];
            _stale = new int[signals];
            _dirty = new int[signals];
            _changed = new int[signals];
            _toEvaluate = new int[drivers];
            _states = new DriverState[drivers];
            _driversOf = _shared.DriversOf;
            _fanout = _shared.Fanout;
            _waitersOf = _shared.WaitersOf;
            _sliced = _shared.Sliced;
            _readsFrom = new ulong[processes][][];
            _lastPacked = new Planes[processes][];

            _history = new History(design.Signals);
            _time = design.Time?.Index ?? -1;
            _values = new LogicVec[signals];
            _written = new LogicVec[signals];
            _signalStamp = new int[signals];
            _nbaStamp = new int[signals];
            _nbaLow = new int[signals];
            _nbaHigh = new int[signals];
            _landedRegion = new long[signals];
            _origin = new int[signals];
            _written0 = new int[signals];
            _originRegion = new long[signals];
            _arriving = new int[signals];
            _arrivingWritten = new int[signals];
            _arrivingRegion = new long[signals];
            _driverOrigin = new int[drivers];
            _driverWritten = new int[drivers];
            _driverOriginRegion = new long[drivers];
            _wokenRegion = new long[processes];
            _wokenByEdge = new bool[processes];
            _wokenOrigin = new int[processes];
            _wokenSignal = new int[processes];
            _wokenWrote = new int[processes];
            _wakerOf = new int[processes];
            _wakerRegion = new long[processes];
            _drivers = new DriverInfo[drivers];
            _output = new LogicVec[drivers];
            _pieces = new LogicVec.Pieces[signals];
            _pendingValue = new LogicVec[drivers];
            _driverStamp = new int[drivers];

            for (int d = 0; d < drivers; d++)
            {
                DriverInfo driver = design.Drivers[d];
                _drivers[d] = driver;
                bool packed = driver.TargetWidth <= 64;
                ulong mask = packed ? LogicVec.LowMask(driver.TargetWidth) : 0;
                if (!packed)
                    _output[d] = LogicVec.AllX(driver.TargetWidth);
                _states[d] = new DriverState
                {
                    Code = _shared.Drivers[d], OutA = mask, OutB = mask, Mask = mask, Transition = -1, Target = driver.Target.Index,
                    Lowest = driver.TargetLowest, Width = driver.TargetWidth, Packed = packed, Immediate = driver.Delay.IsZero,
                };
            }

            _startOrder = _options.StartOrder == StartOrder.ModelSim ? ModelSimStart.Of(design) : null;
            _processes = new ProcessInfo[processes];
            _pc = new int[processes];
            _waitingAt = new int[processes];
            _done = new bool[processes];
            _last = new LogicVec[processes][];
            _parent = new int[processes];
            _joinPc = new int[processes];
            _generation = new int[processes];
            _blockedAt = new int[processes];
            _calls = new List<CallFrame>[processes];
            var children = new List<int>[processes];
            var procedural = new bool[signals];

            for (int p = 0; p < processes; p++)
            {
                ProcessInfo process = design.Processes[p];
                _processes[p] = process;
                _waitingAt[p] = -1;
                _last[p] = new LogicVec[process.MaxItems];
                _lastPacked[p] = new Planes[process.MaxItems];
                _joinPc[p] = -1;
                _blockedAt[p] = -1;
                children[p] = new List<int>();

                // A branch waits for its fork, as though it had ended.
                _done[p] = process.Dormant;
                _parent[p] = process.Parent != null && process.Parent.Index >= 0 && process.Parent.Index < processes &&
                             design.Processes[process.Parent.Index] == process.Parent ? process.Parent.Index : -1;

                foreach (int s in process.Writes)
                    procedural[s] = true;
            }

            for (int p = 0; p < processes; p++)
                if (_parent[p] >= 0)
                    children[_parent[p]].Add(p);
            _children = Array.ConvertAll(children, l => l.ToArray());

            for (int s = 0; s < signals; s++)
            {
                SignalInfo info = design.Signals[s];

                // An input port is a net (IEEE 1800, 23.2.2.3), so one nothing drives reads z. The top's
                // inputs are declared as variables, for a stimulus to write, and read z until it does.
                bool topInput = info.Kind == SignalKind.Variable && info.Port == SystemVerilog.Syntax.PortDirection.Input && !procedural[s];
                bool undrivenNet = (info.Kind == SignalKind.Net || topInput) && _driversOf[s].Length == 0;

                // A signal driven in slices starts from its slices: x where a driver reaches, and on a
                // wire z where none does -- as Icarus shows a wire with assign y[0] = a alone, zzzx.
                LogicVec start = _sliced[s]
                    ? Shape(ResolveSlices(info, _driversOf[s]), info)
                    : info.Initial.HasValue && _driversOf[s].Length == 0
                        ? Shape(info.Initial.Value, info)
                        : Shape(LogicVec.Fill(undrivenNet ? Logic4.Z : Logic4.X, info.Width), info);

                _values[s] = start;
                _signals[s] = new SignalState
                {
                    Packed = _shared.Packed[s], Width = info.Width, TwoState = info.TwoState, Recorded = _options.RecordChanges && !info.Local,
                    Apart = _shared.Apart[s],
                };
                if (_shared.Packed[s])
                {
                    ref SignalState state = ref _signals[s];
                    state.Mask = LogicVec.LowMask(info.Width);
                    state.WrittenA = _now0[s].A = start.LowA;
                    state.WrittenB = _now0[s].B = start.LowB;
                    if (state.Apart)
                    {
                        LogicVec own = ResolveSlices(info, _driversOf[s]);
                        state.OwnA = own.LowA;
                        state.OwnB = own.LowB;
                    }
                }
                else
                {
                    _written[s] = start;
                    if (_shared.Apart[s])
                        _pieces[s] = PiecesOf(info, _driversOf[s]);
                }
                _history.RecordChange(s, 0, -1, start);
            }

            if (stimulus != null)
            {
                foreach ((long time, SignalId signal, LogicVec value) in stimulus.Writes)
                {
                    SignalInfo info = design[signal];
                    if (info.Kind != SignalKind.Variable || _driversOf[signal.Index].Length > 0)
                        throw new ArgumentException(
                            $"The stimulus writes {info.Name}, which is driven continuously; only an undriven variable can be written.");
                    if (procedural[signal.Index])
                        throw new ArgumentException(
                            $"The stimulus writes {info.Name}, which a process writes too; only a variable nothing else writes can be.");

                    _heap.Push(time, Carrying(EventKind.Write, signal.Index, 0, Shape(value, info)));
                }
            }
        }

        public Design Design => _design;

        public History History => _history;

        /// <summary>How far the run has got.</summary>
        public long Now => _now;

        /// <summary>Whether the run has stopped for good: finished, or unable to go on.</summary>
        public bool Stopped { get; private set; }

        /// <summary>Whether the design ended its own run, with <c>$finish</c> or <c>$fatal</c>.</summary>
        public bool Finished { get; private set; }

        /// <summary>Whether a <c>$stop</c> has suspended the run: the next call to <see cref="RunTo"/> carries on.</summary>
        public bool Suspended { get; private set; }

        /// <summary>
        /// When the next thing is due to happen, or null when nothing is: every process has ended or waits on something
        /// nothing will change, so running on changes nothing (Part 13b: a testbench with no <c>$stop</c> has ended there).
        /// 0 before the run has started.
        /// </summary>
        public long? NextEventTime => !_started ? 0 : _heap.Count > 0 ? _heap.NextTime : (long?)null;

        /// <summary>
        /// The round of time 0 the processes started in -- the first, as ModelSim begins time 0, or once what has no delay had
        /// settled from its starting values, as Icarus does (M5): the round a process's first assignments are made in, where a
        /// later one answered something (Part 13c). -1 before.
        /// </summary>
        public int ProcessesStartedIn { get; private set; } = -1;

        /// <summary>A signal's value now.</summary>
        public LogicVec Value(SignalId signal) => Shown(signal.Index);

        // -----------------------------------------------------------------
        // Values, packed and not
        // -----------------------------------------------------------------

        /// <summary>Every signal's value now as a <see cref="LogicVec"/>, for whatever is not made of steps.</summary>
        private LogicVec[] Values
        {
            get
            {
                if (_staleCount > 0)
                {
                    for (int i = 0; i < _staleCount; i++)
                    {
                        int s = _stale[i];
                        _signals[s].Stale = false;
                        _values[s] = Shown(s);
                    }

                    _staleCount = 0;
                }

                return _values;
            }
        }

        private LogicVec Shown(int s) =>
            _signals[s].Packed ? LogicVec.FromPlanes(_signals[s].Width, _design.Signals[s].Signed, _now0[s].A, _now0[s].B) : _values[s];

        private LogicVec Written(int s) => _signals[s].Packed
            ? LogicVec.FromPlanes(_signals[s].Width, _design.Signals[s].Signed, _signals[s].WrittenA, _signals[s].WrittenB)
            : _written[s];

        /// <summary>A value shaped for its signal, as what was last written to it.</summary>
        private void SetWritten(int s, LogicVec value)
        {
            if (_signals[s].Packed)
            {
                _signals[s].WrittenA = value.LowA;
                _signals[s].WrittenB = value.LowB;
            }
            else
            {
                _written[s] = value;
            }
        }

        /// <summary>A signal's new value, shown and recorded.</summary>
        private void Show(int s, LogicVec value)
        {
            if (_signals[s].Packed)
            {
                Show(s, value.LowA, value.LowB);
                return;
            }

            _values[s] = value;
            if (_signals[s].Recorded)
                _history.RecordChange(s, _now, _delta, value);
        }

        /// <summary>A packed signal's.</summary>
        private void Show(int s, ulong a, ulong b)
        {
            ref Planes shown = ref _now0[s];
            shown.A = a;
            shown.B = b;
            Behind(s);
            if (_signals[s].Recorded)
                _history.RecordChange(s, _now, _delta, a, b);
        }

        /// <summary>A packed signal's value has moved on from what <see cref="_values"/> has.</summary>
        private void Behind(int s)
        {
            ref SignalState state = ref _signals[s];
            if (state.Stale)
                return;

            state.Stale = true;
            _stale[_staleCount++] = s;
        }

        /// <summary>What a driver drives now.</summary>
        private LogicVec Output(int d) =>
            _states[d].Packed ? LogicVec.FromPlanes(_states[d].Width, false, _states[d].OutA, _states[d].OutB) : _output[d];

        /// <summary>An event that carries a value.</summary>
        private Event Carrying(EventKind kind, int signal, int lowest, LogicVec value)
        {
            var e = new Event { Kind = kind, Index = signal, Lowest = lowest, Width = value.Width };
            if (value.Width <= 64)
            {
                e.A = value.LowA;
                e.B = value.LowB;
            }
            else if (_wideFree.Count > 0)
            {
                e.Wide = _wideFree[_wideFree.Count - 1];
                _wideFree.RemoveAt(_wideFree.Count - 1);
                _wideKept[e.Wide] = value;
            }
            else
            {
                e.Wide = _wideKept.Count;
                _wideKept.Add(value);
            }

            return e;
        }

        /// <summary>The value an event carries, which it carries no more.</summary>
        private LogicVec Taken(ref Event e)
        {
            if (e.Width <= 64)
                return LogicVec.FromPlanes(e.Width, false, e.A, e.B);

            LogicVec value = _wideKept[e.Wide];
            _wideKept[e.Wide] = default;
            _wideFree.Add(e.Wide);
            return value;
        }

        /// <summary>
        /// The instructions the run has taken so far: its processes', and the functions' its processes and its logic call,
        /// each call's as it ends. What a run costs besides its events: a process may take up to
        /// <see cref="SimOptions.MaxProcessSteps"/> between two waits, and an event is one wait.
        /// </summary>
        public long Steps => _steps;

        /// <summary>
        /// Runs every event up to and including <paramref name="time"/>, unless
        /// <paramref name="maxEvents"/> or <paramref name="maxSteps"/> -- the instructions this call may take, processes'
        /// and functions' together (<see cref="Steps"/>) -- runs out first or a <c>$stop</c> suspends the run. A budget only
        /// pauses between time steps, so one time step always finishes; the next call carries on exactly
        /// where this one stopped, a suspended process included.
        /// </summary>
        public RunResult RunTo(long time, long maxEvents = long.MaxValue, long maxSteps = long.MaxValue)
        {
            RunResult result = Run(time, maxEvents, maxSteps);

            // A line $write began and nothing ended is shown whenever the run hands back but paused by its budget -- stopped, at
            // a $stop, or at the time it was run to, with more to come or not -- as a simulator shows what was written (the 16d
            // sweep, engine-11). A testbench whose clock runs for ever is run to its stop time, and showed nothing until the
            // review of the 16d engine batch. Paused, the next call goes on at once, and the line stays open for it: a run made
            // a slice at a time is one line, not one a slice. Run on past where it was shown, a line goes on as a new one.
            if (_line.Length > 0 && result.Status != RunStatus.Paused)
                EndLine(Severity.Info);

            // What the design has written into its files is written out whenever a run hands back -- but paused by its budget,
            // when the next call goes on at once: copied out at every slice, a long log cost the square of its length.
            if (result.Status != RunStatus.Paused)
                FlushFiles(-1);
            return result;
        }

        private RunResult Run(long time, long maxEvents, long maxSteps)
        {
            if (time < 0)
                throw new ArgumentOutOfRangeException(nameof(time), time, "Time starts at 0.");

            long processed = 0;
            long stepsBefore = _steps;
            long spent = FunctionRunner.Spent;

            if (Suspended && !Stopped)
                CarryOn();

            while (!Stopped)
            {
                long next = !_started ? 0 : _heap.Count > 0 ? _heap.NextTime : long.MaxValue;

                if (next > time)
                {
                    _now = Math.Max(_now, time);
                    return new RunResult(RunStatus.ReachedTime, _now, processed);
                }

                if (processed >= maxEvents || _steps - stepsBefore >= maxSteps)
                    return new RunResult(RunStatus.Paused, _now, processed);

                processed += RunTimeStep(next);

                // What the functions it called took: none of another run's, since one runs at a time.
                _steps += FunctionRunner.Spent - spent;
                spent = FunctionRunner.Spent;

                if (!Stopped && HistoryFull)
                    StopOnFullHistory();

                if (Suspended && !Stopped)
                    return new RunResult(RunStatus.Suspended, _now, processed);
            }

            return new RunResult(Finished ? RunStatus.Finished : RunStatus.Stopped, _now, processed);
        }

        /// <summary>
        /// Takes up a run a <c>$stop</c> suspended: each process it suspended runs again in the same time
        /// step, which the next step carries on rather than begins.
        /// </summary>
        private void CarryOn()
        {
            Suspended = false;
            foreach (int p in _suspended)
                _heap.Push(_now, new Event { Kind = EventKind.Resume, Index = p, A = (ulong)_generation[p] });
            _suspended.Clear();
            _carryingOn = true;
        }

        /// <summary>Runs one time step to the end of its last delta. Returns the events it processed.</summary>
        private long RunTimeStep(long time)
        {
            // A step a $stop suspended goes on where it left off, its deltas numbered after the ones it had.
            int firstDelta = _carryingOn && time == _now ? _delta + 1 : 0;
            _carryingOn = false;

            _now = time;
            long events = 0;
            _region++;
            if (_sampled.Count > 0)
                _sampled.Clear();
            if (_markedInRegion.Count > 0)
                _markedInRegion.Clear();

            if (_time >= 0)
            {
                // No change of its own, so nothing recorded: only what runs anyway sees it move on.
                _signals[_time].WrittenA = _now0[_time].A = (ulong)time;
                _signals[_time].WrittenB = _now0[_time].B = 0;
                Behind(_time);
            }

            while (_heap.Count > 0 && _heap.NextTime == time)
            {
                ref Event e = ref _heap.Pop();
                if (e.Kind == EventKind.Nba)
                    _nba.Add(e);
                else
                    _current.Add(e);
            }

            bool first = !_started;
            _started = true;

            // As ModelSim begins time 0 (M5), a stimulus's writes at time 0 are a testbench's, which an initial would make: they
            // arrive after the processes start, so an always waiting on one sees it -- as the exported testbench's would be.
            if (first && _startOrder != null)
            {
                EventList kept = new EventList();
                for (int i = 0; i < _current.Count; i++)
                    (_current.Items[i].Kind == EventKind.Write ? _next : kept).Add(_current.Items[i]);
                _current = kept;
            }

            // The deltas the NBA region's updates take to land in turn: as many as it has updates at most, never a loop.
            int landed = 0;

            for (int delta = firstDelta; ; delta++)
            {
                if (!first && _current.Count == 0 && _toEvaluateCount == 0 && _runnable.Count == 0)
                {
                    // Nothing active is left. At time 0, as Icarus begins it (StartOrder.Icarus), the
                    // processes start now, once the continuous logic has settled from its starting values;
                    // otherwise the inactive region (#0) runs next, then the NBA region.
                    if (!_processesStarted)
                    {
                        for (int p = 0; p < _processes.Length; p++)
                            if (!_processes[p].Dormant)
                                _runnable.Add(p);
                        _processesStarted = true;
                        ProcessesStartedIn = delta;
                    }
                    else if (_inactive.Count > 0)
                    {
                        CheckRaces();
                        _region++;
                        _runnable.AddRange(_inactive);
                        _inactive.Clear();
                    }
                    else if (_nba.Count > 0)
                    {
                        CheckRaces();
                        _region++;
                        _nbaLanding = true;
                        TakeNba(_current);
                    }
                    else
                    {
                        CheckRaces();
                        break;
                    }
                }

                if (delta - firstDelta - landed >= _options.MaxDeltas)
                {
                    StopOnLoop(time);
                    return events;
                }

                _delta = delta;
                _stamp++;
                events += _current.Count;

                // Phase 1: everything due arrives, and each signal it touches takes its value.
                if (_current.Count > 0)
                {
                    Arrive(time);
                    Settle();
                }

                // Only once every value is in: an edge on an expression of several signals must not be
                // seen half-made. While the NBA region is landing with updates still to come, only a wait on a variable or a
                // select of one hears a change; everything else hears what the last update left, as ModelSim runs it.
                if (_nbaLanding && _nbaAt < _nba.Count)
                {
                    for (int i = 0; i < _changedCount; i++)
                        ChangedBetween(_changed[i]);
                }
                else if (_landedChanged.Count > 0)
                {
                    for (int i = 0; i < _changedCount; i++)
                        Landed(_changed[i]);
                    for (int i = 0; i < _landedChanged.Count; i++)
                        Changed(_landedChanged[i]);
                    _landedChanged.Clear();
                }
                else
                {
                    for (int i = 0; i < _changedCount; i++)
                        Changed(_changed[i]);
                }

                _changedCount = 0;

                if (first)
                {
                    for (int d = 0; d < _drivers.Length; d++)
                        MarkToEvaluate(d);
                    first = false;
                }

                // The rest of the NBA region's updates land first, in the deltas after this one: what they wake -- drivers and
                // processes alike -- waits until every one has, and then reads the value the last one left, as Icarus and
                // ModelSim run it. A process waiting on the edge a value between makes on a variable has been woken by it all
                // the same (ChangedBetween).
                if (_nbaLanding && _nbaAt < _nba.Count)
                {
                    TakeNba(_next);
                    landed++;
                    SwapCurrent();
                    continue;
                }

                _nbaLanding = false;

                // Phase 2: every driver that reads a change decides its next output.
                for (int i = 0; i < _toEvaluateCount; i++)
                {
                    int d = _toEvaluate[i];
                    ref DriverState driver = ref _states[d];
                    if (driver.Code.Made && driver.Packed)
                    {
                        ref Planes output = ref _code.Evaluate(driver.Code, _now0, _values);
                        Schedule(d, output.A & driver.Mask, output.B & driver.Mask, time);
                    }
                    else
                    {
                        EvaluateTree(d, time);
                    }
                }

                _toEvaluateCount = 0;
                _evalEpoch++;

                // ModelSim's time 0 (M5): the processes start in the first delta, in its order, before the drivers' first values
                // arrive -- each always that begins with an event control waiting first, so it sees them and every other change.
                bool starting = false;
                if (_startOrder != null && !_processesStarted)
                {
                    _runnable.AddRange(_startOrder);
                    _processesStarted = true;
                    ProcessesStartedIn = delta;
                    starting = true;
                }

                // Phase 3: every process woken runs, in the design's order, until it waits.
                if (_runnable.Count > 0)
                {
                    List<int> run = _runnable;
                    _runnable = _running;
                    _running = run;
                    if (!starting && _running.Count > 1)
                        _running.Sort();

                    for (int i = 0; i < _running.Count && !Stopped; i++)
                    {
                        _runningAt = i;
                        RunProcess(_running[i]);
                    }

                    _running.Clear();
                }

                SayFunctionsStopped();
                SwapCurrent();

                // Asked after every delta: a zero-delay loop of a wide value kept a delta's worth for each of its deltas,
                // and its time step never settled for the bound to be asked (the 16d sweep, engine-7).
                if (!Stopped && HistoryFull)
                    StopOnFullHistory();

                if (Stopped)
                    return events;
            }

            Postponed();
            SayFunctionsStopped();   // a $strobe or $monitor calls functions too

            // $finish ends the run once its time step has settled -- every region, as Icarus finishes
            // it -- so the last values agree with each other: a port shows what it is connected to.
            if (_finishing)
            {
                Finished = true;
                Stopped = true;
                EndLine(Severity.Info);
            }
            else if (_suspending)
            {
                _suspending = false;
                Suspended = true;
                _history.Suspend(time);
            }

            return events;
        }

        // The three phases' work is in methods of its own, and what only a wide value or a tree takes in another again: the runtime
        // clears a method's room at every call, and a time step is taken a hundred thousand times.

        /// <summary>Everything due in this delta arrives: writes, resumptions, and the changes drivers sent.</summary>
        private void Arrive(long time)
        {
            Event[] arriving = _current.Items;
            for (int i = 0, count = _current.Count; i < count; i++)
            {
                ref Event e = ref arriving[i];

                switch (e.Kind)
                {
                    case EventKind.Write:
                        SetWritten(e.Index, Taken(ref e));
                        MarkDirty(e.Index);
                        continue;

                    case EventKind.Nba:
                    {
                        ref SignalState to = ref _signals[e.Index];
                        if (to.Packed)
                        {
                            ulong bits = LogicVec.LowMask(e.Width) << e.Lowest;
                            to.WrittenA = (to.WrittenA & ~bits) | (e.A << e.Lowest);
                            to.WrittenB = (to.WrittenB & ~bits) | (e.B << e.Lowest);
                            if (to.TwoState)
                            {
                                to.WrittenA &= ~to.WrittenB;
                                to.WrittenB = 0;
                            }
                        }
                        else
                        {
                            LandWide(ref e);
                        }

                        MarkDirty(e.Index);
                        continue;
                    }

                    case EventKind.Resume:
                        // Dropped if the process has since been ended, or disabled out of its delay.
                        if (e.A == (ulong)_generation[e.Index])
                            _runnable.Add(e.Index);
                        continue;

                    case EventKind.ForceUpdate:
                        foreach (ForceRecord force in _forces[e.Index])
                            if (!force.Assigned)
                                force.Current = force.Pending;
                        MarkDirty(e.Index);
                        continue;
                }

                int d = e.Index;
                ref DriverState driver = ref _states[d];
                if (driver.Token != e.A)
                    continue;   // swallowed after it was scheduled

                driver.Token = 0;
                if (driver.Transition >= 0)
                    _history.EndTransition(driver.Transition, TransitionOutcome.Applied, time);
                driver.Transition = -1;

                int driven = driver.Target;
                if (driver.Packed)
                {
                    driver.OutA = driver.PendingA;
                    driver.OutB = driver.PendingB;
                    ref SignalState target = ref _signals[driven];
                    if (target.Apart && !target.Packed)
                    {
                        PutPiece(driven, d);
                    }
                    else if (target.Apart)
                    {
                        ulong bits = driver.Mask << driver.Lowest;
                        target.OwnA = (target.OwnA & ~bits) | (driver.OutA << driver.Lowest);
                        target.OwnB = (target.OwnB & ~bits) | (driver.OutB << driver.Lowest);
                    }
                }
                else
                {
                    _output[d] = _pendingValue[d];
                    if (_pieces[driven] != null)
                        PutPiece(driven, d);
                }

                if (_driverOriginRegion[d] == _region)
                    Arrive(driven, _driverOrigin[d], _driverWritten[d]);
                MarkDirty(driven);
            }

            _current.Count = 0;
        }

        /// <summary>A nonblocking write to a signal over 64 bits.</summary>
        private void LandWide(ref Event e) =>
            _written[e.Index] = Shape(Splice(_written[e.Index], e.Lowest, Taken(ref e)), _design.Signals[e.Index]);

        /// <summary>Every signal touched is resolved, and recorded and noted if its value changed.</summary>
        private void Settle()
        {
            for (int i = 0; i < _dirtyCount; i++)
            {
                int s = _dirty[i];
                if (_signals[s].Packed && _forces == null)
                {
                    ResolvePacked(s, out ulong a, out ulong b);
                    if (a == _now0[s].A && b == _now0[s].B)
                        continue;
                    Show(s, a, b);
                }
                else
                {
                    if (!SettleWide(s))
                        continue;
                }

                if (_arrivingRegion[s] == _region)
                    MarkOrigin(s, _arriving[s], _arrivingWritten[s]);

                _changed[_changedCount++] = s;
            }

            _dirtyCount = 0;
        }

        /// <summary>The same for one that is wide, or while anything is forced; whether it changed.</summary>
        private bool SettleWide(int s)
        {
            LogicVec value = Resolve(s);
            if (value.Equals(Shown(s)))
                return false;
            Show(s, value);
            return true;
        }

        /// <summary>A driver that is not made of steps, or drives over 64 bits, decides its next output.</summary>
        private void EvaluateTree(int d, long time)
        {
            LogicVec value = Fit(_drivers[d].Evaluate(Values), _states[d].Width);
            if (_states[d].Packed)
                Schedule(d, value.LowA, value.LowB, time);
            else
                Schedule(d, value, time);
        }

        /// <summary>What the next delta takes up: what this one put off.</summary>
        private void SwapCurrent()
        {
            EventList swap = _current;
            _current = _next;
            _next = swap;
        }

        /// <summary>
        /// The NBA region's next updates, into <paramref name="into"/>: in order, as many as touch bits apart -- an update to
        /// a bit an earlier one of them wrote waits for a delta of its own, so the value between is a value of its own, and
        /// an edge it makes on a variable wakes what waits on it (IEEE 1800, 10.4.2; <see cref="ChangedBetween"/>). Bits
        /// apart land together, whatever order they were written in, as both oracles land them.
        /// </summary>
        private void TakeNba(EventList into)
        {
            _nbaChunk++;
            int from = _nbaAt, at = _nbaAt;
            for (; at < _nba.Count; at++)
            {
                ref Event e = ref _nba.Items[at];
                int s = e.Index, low = e.Lowest, high = e.Lowest + e.Width;
                if (_nbaStamp[s] == _nbaChunk)
                {
                    // Within the span this delta has written of the signal, and so perhaps on a bit it wrote: asked of
                    // the updates themselves, so v[0], v[7] and then v[3] land together.
                    if (low < _nbaHigh[s] && high > _nbaLow[s] && WritesAny(from, at, s, low, high))
                        break;
                    _nbaLow[s] = Math.Min(_nbaLow[s], low);
                    _nbaHigh[s] = Math.Max(_nbaHigh[s], high);
                }
                else
                {
                    _nbaStamp[s] = _nbaChunk;
                    _nbaLow[s] = low;
                    _nbaHigh[s] = high;
                }

                into.Add(e);
            }

            _nbaAt = at;
            if (_nbaAt == _nba.Count)
            {
                _nba.Count = 0;
                _nbaAt = 0;
            }
        }

        /// <summary>Whether an update of the NBA region from <paramref name="from"/> up to <paramref name="to"/> writes a bit of <paramref name="s"/> in [low, high).</summary>
        private bool WritesAny(int from, int to, int s, int low, int high)
        {
            for (int i = from; i < to; i++)
            {
                ref Event e = ref _nba.Items[i];
                if (e.Index == s && low < e.Lowest + e.Width && high > e.Lowest)
                    return true;
            }

            return false;
        }

        /// <summary>The postponed region: the monitor, then every strobe, with the values the step settled on.</summary>
        private void Postponed()
        {
            if (_monitor != null && _monitorOn)
            {
                PrintSegment[] segments = _monitor.Segments;
                bool changed = _monitorLast == null;
                if (_monitorLast == null)
                    _monitorLast = new LogicVec[segments.Length];

                for (int i = 0; i < segments.Length; i++)
                {
                    PrintSegment segment = segments[i];
                    if (segment.Argument == null || segment.Untracked)
                        continue;

                    LogicVec now = segment.Argument.Evaluate(Values);
                    if (!changed && !Matching.SameBits(now, _monitorLast[i]))
                        changed = true;
                    _monitorLast[i] = now;
                }

                if (changed)
                    Print(_monitor.Severity, _monitor.Render(Values), endLine: true);
            }

            if (_strobes.Count > 0)
            {
                foreach (PrintSpec strobe in _strobes)
                    Emit(strobe, strobe.Render(Values), endLine: true);
                _strobes.Clear();
            }
        }

        // -----------------------------------------------------------------
        // Files (Part L6)
        // -----------------------------------------------------------------

        /// <summary>
        /// A file a design writes: its name as the design gave it, and everything written to it so far. Kept by path once
        /// opened, closed or not, so an append goes on from it without reading the file back in, and written out to the run's
        /// files only as the run hands back, at a <c>$fflush</c>, or before the design reads it (the 16d sweep, engine-6:
        /// every <c>$fclose</c>, every slice of a run and every append copied the whole file, so a log cost the square of its
        /// length).
        /// </summary>
        private sealed class FileText
        {
            public string Name;

            /// <summary>Its path as the run keeps it, in the case the design gave it.</summary>
            public string Key;

            public readonly StringBuilder Text = new StringBuilder();
            public bool Dirty;

            /// <summary>Whether it has reached <see cref="MaxFileCharacters"/>, and been said to.</summary>
            public bool Full;

            /// <summary>How many descriptors are open on it.</summary>
            public int Opens;
        }

        /// <summary>
        /// The most characters a file a design writes may hold: sixteen million, 32 MB as the run keeps it, as large as a
        /// dump the workbench takes in. What is written past that is dropped, and the run says so once; the history's bound
        /// does not count a file.
        /// </summary>
        public const int MaxFileCharacters = 16 * 1024 * 1024;

        /// <summary>The files open, by descriptor: the top bit set over 3 and up for a mode, a single bit above bit 0 for a channel.</summary>
        private readonly Dictionary<int, FileText> _openFiles = new Dictionary<int, FileText>();

        /// <summary>
        /// Every file the run has opened, by its path whatever its case: what it last opened there, open or closed. One the
        /// design names again in another case may be the same file -- the workbench's run files match a name whatever its
        /// case -- or another, as the browser's and the tests' are, so the text kept goes out to the files before the new
        /// name is kept, and the files say which (the review of the 16d engine batch). One opened again while still open is
        /// written out as it closes, or as the run hands back.
        /// </summary>
        private readonly Dictionary<string, FileText> _fileTexts = new Dictionary<string, FileText>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// <c>$fopen(name, mode)</c> (IEEE 1800, 21.3.1): a descriptor with the top bit set, as Icarus numbers
        /// them; <c>$fopen(name)</c>: a multichannel one, a bit of its own above bit 0, which is the transcript.
        /// "w" starts the file empty and "a" goes on from what is in it. 0 when it cannot be opened: no files
        /// to write into, or a mode that reads, which BitSorter does not do yet.
        /// </summary>
        private long Open(LogicVec name, LogicVec? mode)
        {
            string path = Strings.Text(name);
            string how = mode.HasValue ? Strings.Text(mode.Value) : null;

            if (_options.Files == null || path.Length == 0)
            {
                _history.Message(_now, Severity.Error, $"$fopen(\"{path}\"): there is nowhere to write a file in this run, so it is not opened.");
                return 0;
            }

            bool append = how != null && how.StartsWith("a", StringComparison.Ordinal);
            if (how != null && !how.StartsWith("w", StringComparison.Ordinal) && !append)
            {
                _history.Message(_now, Severity.Error, $"$fopen(\"{path}\", \"{how}\"): BitSorter writes files with \"w\" or \"a\"; reading one is not supported yet.");
                return 0;
            }

            // The lowest one free, as Icarus gives them: a closed file's number is given again.
            int descriptor;
            if (how == null)
            {
                int channel = 1;
                while (channel <= 30 && _openFiles.ContainsKey(1 << channel))
                    channel++;

                if (channel > 30)
                {
                    _history.Message(_now, Severity.Error, $"$fopen(\"{path}\"): every channel of a multichannel descriptor is in use.");
                    return 0;
                }

                descriptor = 1 << channel;
            }
            else
            {
                int n = 3;
                while (_openFiles.ContainsKey(int.MinValue | n))
                    n++;
                descriptor = int.MinValue | n;
            }

            // An append goes on from what the run last wrote there, kept; only a file it has not opened is read in. Kept under
            // the name in another case, it goes out first, and the files say whether it is this one.
            string key = SystemVerilog.Syntax.SourcePaths.Normalise(path);
            if (_fileTexts.TryGetValue(key, out FileText kept) && !string.Equals(kept.Key, key, StringComparison.Ordinal))
            {
                WriteOut(kept);
                _fileTexts.Remove(key);
                kept = null;
            }

            FileText file = append ? kept : null;
            if (file == null)
            {
                file = new FileText { Name = path, Key = key, Dirty = true };
                if (append && _options.Files.TryRead(path, out string before))
                {
                    file.Text.Append(before, 0, Math.Min(before.Length, MaxFileCharacters));
                    file.Dirty = false;
                }
                _fileTexts[key] = file;
            }

            file.Opens++;
            _openFiles[descriptor] = file;
            return descriptor;
        }

        /// <summary>A descriptor's value as a number; 0, which names nothing, when it is unknown.</summary>
        private int Descriptor(Expr e)
        {
            LogicVec value = e.Evaluate(Values);
            return value.IsKnown && value.Slice(0, Math.Min(32, value.Width)).TryGetUInt64(out ulong d) ? unchecked((int)(uint)d) : 0;
        }

        /// <summary>Where a print goes: the transcript, or each file a descriptor names -- one file, or a channel's bits.</summary>
        private void Emit(PrintSpec spec, string text, bool endLine)
        {
            if (spec.Destination == null)
            {
                Print(spec.Severity, text, endLine);
                return;
            }

            int descriptor = Descriptor(spec.Destination);
            if (descriptor < 0)
            {
                // A file descriptor: 1 and 2 are standard output and standard error, the transcript here.
                int n = descriptor & 0x7FFFFFFF;
                if (n == 1 || n == 2)
                    Print(n == 2 ? Severity.Error : spec.Severity, text, endLine);
                else if (_openFiles.TryGetValue(descriptor, out FileText file))
                    Append(file, text, endLine);
                return;
            }

            if ((descriptor & 1) != 0)
                Print(spec.Severity, text, endLine);
            foreach (KeyValuePair<int, FileText> open in _openFiles)
                if (open.Key > 0 && (descriptor & open.Key) != 0)
                    Append(open.Value, text, endLine);
        }

        private void Append(FileText file, string text, bool endLine)
        {
            // Full, it stays as it was: a shorter write after one left out would end the file on what came after.
            if (file.Full)
                return;

            int room = MaxFileCharacters - file.Text.Length;
            int length = text.Length + (endLine ? 1 : 0);
            if (length > room)
            {
                _history.Message(_now, Severity.Error,
                    $"{file.Name} has reached {MaxFileCharacters.ToString("N0", CultureInfo.InvariantCulture)} characters, the most a file a run " +
                    "writes may hold, so what is written to it after is left out.");
                file.Full = true;
                return;
            }

            file.Text.Append(text);
            if (endLine)
                file.Text.Append('\n');
            file.Dirty = true;
        }

        /// <summary><c>$fclose</c>: the descriptor free. What was written is kept, and written out as the run hands back.</summary>
        private void Close(int descriptor)
        {
            if (descriptor == 0)
                return;

            var closing = new List<int>();
            foreach (int open in _openFiles.Keys)
                if (open == descriptor || descriptor > 0 && open > 0 && (descriptor & open) != 0)
                    closing.Add(open);

            foreach (int open in closing)
            {
                FileText file = _openFiles[open];
                _openFiles.Remove(open);
                file.Opens--;

                // One opened again since, or let go by a $writememh, is no longer kept: it goes out now or never.
                if (!Kept(file))
                    WriteOut(file);
            }
        }

        /// <summary>Whether <paramref name="file"/> is what the run keeps at its path.</summary>
        private bool Kept(FileText file) => _fileTexts.TryGetValue(file.Key, out FileText kept) && ReferenceEquals(kept, file);

        /// <summary>
        /// <c>$fflush</c>: writes out the file a descriptor names -- one file, or a channel's bits -- or, for -1, every file
        /// the run has written.
        /// </summary>
        private void FlushFiles(int descriptor)
        {
            if (_options.Files == null || (_fileTexts.Count == 0 && _openFiles.Count == 0))
                return;

            if (descriptor == -1)
            {
                // One opened again while still open first, so the file is what was opened there last.
                foreach (FileText file in _openFiles.Values)
                    if (!Kept(file))
                        WriteOut(file);
                foreach (FileText file in _fileTexts.Values)
                    WriteOut(file);
                return;
            }

            foreach (KeyValuePair<int, FileText> open in _openFiles)
                if (open.Key == descriptor || descriptor > 0 && open.Key > 0 && (descriptor & open.Key) != 0)
                    WriteOut(open.Value);
        }

        /// <summary>
        /// The file at <paramref name="path"/>, in whichever case the run keeps it, written out if the run holds more of it than
        /// it has written: before it is read.
        /// </summary>
        private void FlushPath(string path)
        {
            if (_fileTexts.Count > 0 && _fileTexts.TryGetValue(SystemVerilog.Syntax.SourcePaths.Normalise(path), out FileText file))
                WriteOut(file);
        }

        private void WriteOut(FileText file)
        {
            if (!file.Dirty)
                return;

            _options.Files.Write(file.Name, file.Text.ToString());
            file.Dirty = false;
        }

        /// <summary>Text for the transcript: each line it completes becomes a message.</summary>
        /// <remarks>
        /// Only the new text is read for a line's end, and the open line is copied out once, as it ends: a line built by
        /// many <c>$write</c>s costs as much as its characters. Each call scanned and copied the whole line (the 16d sweep,
        /// engine-12): twenty thousand stars made 400 MB of strings.
        /// </remarks>
        private void Print(Severity severity, string text, bool endLine)
        {
            int start = 0;
            for (int i = text.IndexOf('\n'); i >= 0; i = text.IndexOf('\n', start))
            {
                _line.Append(text, start, i - start);
                _history.Message(_now, severity, _line.ToString());
                _line.Clear();
                start = i + 1;
            }

            _line.Append(text, start, text.Length - start);

            if (endLine)
                EndLine(severity, always: true);
        }

        /// <summary>Ends the line being written, if there is one, or an empty one if <paramref name="always"/>.</summary>
        private void EndLine(Severity severity, bool always = false)
        {
            if (_line.Length == 0 && !always)
                return;

            _history.Message(_now, severity, _line.ToString());
            _line.Clear();
        }

        /// <summary>Inertial scheduling: see the remarks on <see cref="Simulator"/>.</summary>
        private void Schedule(int d, LogicVec value, long now)
        {
            ref DriverState driver = ref _states[d];
            if (driver.Token != 0)
            {
                if (value.Equals(_pendingValue[d]))
                    return;
                Swallow(ref driver, now);
            }

            if (value.Equals(_output[d]))
                return;

            long delay = _drivers[d].Delay.For(_output[d], value);
            _pendingValue[d] = value;
            if (Send(d, ref driver, delay, now) && _options.RecordTransitions)
                driver.Transition = _history.BeginTransition(d, driver.Target, now, now + delay, value);
        }

        /// <summary>The same, for a driver of 64 bits or fewer.</summary>
        private void Schedule(int d, ulong a, ulong b, long now)
        {
            ref DriverState driver = ref _states[d];
            if (driver.Token != 0)
            {
                if (a == driver.PendingA && b == driver.PendingB)
                    return;
                Swallow(ref driver, now);
            }

            if (a == driver.OutA && b == driver.OutB)
                return;

            long delay = driver.Immediate ? 0 : _drivers[d].Delay.For(driver.Width, driver.OutA, driver.OutB, a, b);
            driver.PendingA = a;
            driver.PendingB = b;
            if (Send(d, ref driver, delay, now) && _options.RecordTransitions)
                driver.Transition = _history.BeginTransition(d, driver.Target, now, now + delay, driver.Width, a, b);
        }

        /// <summary>The change on its way is taken back.</summary>
        private void Swallow(ref DriverState driver, long now)
        {
            if (driver.Transition >= 0)
                _history.EndTransition(driver.Transition, TransitionOutcome.Swallowed, now);

            driver.Token = 0;
            driver.Transition = -1;
        }

        /// <summary>A driver's pending value set on its way, <paramref name="delay"/> from now; false if it never comes due.</summary>
        private bool Send(int d, ref DriverState driver, long delay, long now)
        {
            driver.Token = ++_tokens;

            // A delay past what a run can count never comes due, as a process's does (DelayOf): the change is on its way,
            // so a later one still takes its place, but no event is made for it and no transition is drawn. Added to the
            // time unchecked it came due at once, at a negative time (the 16d sweep, engine-4).
            if (delay > long.MaxValue - now)
                return false;

            ref Event e = ref delay == 0 ? ref _next.Add() : ref _heap.Push(now + delay);
            e.Kind = EventKind.DriverUpdate;
            e.Index = d;
            e.A = driver.Token;
            return true;
        }

        /// <summary>A signal changed: its readers evaluate next, and any process waiting on it may wake.</summary>
        private void Changed(int s)
        {
            int origin = _originRegion[s] == _region ? _origin[s] : NoOrigin;
            foreach (int reader in _fanout[s])
            {
                MarkToEvaluate(reader);
                if (origin != NoOrigin)
                    DriverReads(reader, origin, _written0[s]);
            }

            // A force follows its expression, as a continuous assignment would, in the next delta: until its update lands it
            // shows what it was, whatever else is written meanwhile. A procedural assign follows at once, as ModelSim has it --
            // a read straight after what it reads changes sees the new value -- and is not set going again by what it changes
            // itself, so assign count = count + 1 adds one, and two that read each other settle (Docs/oracle-notes.md).
            if (_forceReaders != null && _forceReaders[s] != null)
            {
                foreach (ForceRecord force in _forceReaders[s])
                {
                    if (force.Assigned)
                    {
                        if (!force.Updating)
                            Apply(force);
                        continue;
                    }

                    force.Pending = Value(force);
                    _next.Add(new Event { Kind = EventKind.ForceUpdate, Index = force.Signal });
                }
            }

            foreach (Waiter w in _waitersOf[s])
                if (_waitingAt[w.Process] == w.Pc && Fired(w.Process, w.Pc, false, out bool edge, out int by))
                    Wake(w.Process, s, edge, by);
        }

        /// <summary>
        /// A signal changed while the NBA region is landing, with more of its updates still to come: a wait on a variable, a
        /// select of one or a concatenation of them hears it now, so the edge of a value between wakes it (IEEE 1800,
        /// 10.4.2). Everything else the change sets going -- its readers, a force following it, a wait on any other
        /// expression or a <c>wait</c> -- hears it once the last update has landed, and so judges what the region left
        /// against what was there before it, as ModelSim 2020.1 does (Docs/oracle-notes.md): a <= 0; a <= 1; wakes
        /// @(negedge a) and leaves @(a ^ b) asleep.
        /// </summary>
        private void ChangedBetween(int s)
        {
            Landed(s);
            foreach (Waiter w in _waitersOf[s])
                if (_waitingAt[w.Process] == w.Pc && Fired(w.Process, w.Pc, true, out bool edge, out int by))
                    Wake(w.Process, s, edge, by);
        }

        /// <summary>Notes a signal the landing changed, once, for <see cref="Changed"/> once the last update is in.</summary>
        private void Landed(int s)
        {
            if (_landedRegion[s] == _region)
                return;

            _landedRegion[s] = _region;
            _landedChanged.Add(s);
        }

        /// <summary>Wakes a process a change of <paramref name="s"/> fired the wait of.</summary>
        private void Wake(int p, int s, bool edge, int by)
        {
            _waitingAt[p] = -1;
            _runnable.Add(p);

            // Woken by what fired, which need not be the change under way: a clock falling as a reset rises, the
            // two in one delta, wakes @(posedge clk, posedge rst) by the reset (the 15i-3 review's exercise).
            int trigger = by >= 0 ? by : s;
            int from = _originRegion[trigger] == _region ? _origin[trigger] : NoOrigin;
            _wokenRegion[p] = _region;
            _wokenByEdge[p] = edge;
            _wokenOrigin[p] = from;
            _wokenSignal[p] = trigger;
            _wakerOf[p] = from;
            _wakerRegion[p] = _region;
            _wokenWrote[p] = from != NoOrigin ? _written0[trigger] : -1;
        }

        // -----------------------------------------------------------------
        // Processes
        // -----------------------------------------------------------------

        /// <summary>Runs a process from its counter until it waits, ends, or finishes the run.</summary>
        private void RunProcess(int p)
        {
            // Its blocking writes come from itself -- woken by time, or by an edge, alongside whatever else the edge woke --
            // or, woken by a change of value as logic is, from where that change came from.
            bool woken = _wokenRegion[p] == _region;
            _writer = !woken || _wokenByEdge[p] ? p : _wokenOrigin[p];
            _writerWrote = !woken || _wokenByEdge[p] ? -1 : _wokenWrote[p];
            if (woken && _wokenByEdge[p])
                _sampled.Add((p, _wokenOrigin[p], _wokenSignal[p], _pc[p]));
            _wokenRegion[p] = 0;
            try
            {
                _steps += RunSteps(p);
            }
            finally
            {
                _writer = NoOrigin;
                _writerWrote = -1;
            }
        }

        /// <summary>Runs a process until it waits, ends or stops; the instructions it took.</summary>
        private long RunSteps(int p)
        {
            Instruction[] code = _processes[p].Code;
            PackedInstruction[] packed = _shared.Processes[p];
            Planes[] now = _now0;
            long most = _options.MaxProcessSteps;
            int pc = _pc[p];
            long steps = 0;

            while (true)
            {
                if (++steps > most)
                {
                    _pc[p] = pc;
                    StopOnRunaway(p);
                    return steps;
                }

                ref Instruction ins = ref code[pc];
                ref PackedInstruction fast = ref packed[pc];

                switch (ins.Op)
                {
                    case OpCode.Assign:
                        if (fast.Fast)
                        {
                            ref Planes value = ref _code.Evaluate(fast.Value, now, _values);
                            Store(fast.Target, ins.TargetWidth, value.A, value.B);
                            pc++;
                            break;
                        }

                        Store(ins.Target, ins.TargetWidth, ins.Value.Evaluate(Values));
                        pc++;
                        break;

                    case OpCode.AssignLater:
                        if (fast.Fast)
                            ScheduleLater(ref fast, ins.TargetWidth, ins.Other != null);
                        else
                            ScheduleLater(ref ins);
                        pc++;
                        break;

                    case OpCode.Jump:
                        pc = ins.Jump;
                        break;

                    case OpCode.JumpUnless:
                        pc = IsTrue(ins.Value, fast) ? pc + 1 : ins.Jump;
                        break;

                    case OpCode.JumpIf:
                        pc = IsTrue(ins.Value, fast) ? ins.Jump : pc + 1;
                        break;

                    case OpCode.JumpIfMatch:
                        if (fast.Fast)
                        {
                            Planes subject = _code.Evaluate(fast.Value, now, _values);
                            ref Planes label = ref _code.Evaluate(fast.Other, now, _values);
                            pc = Matches(subject, label, Math.Min(fast.Value.Width, fast.Other.Width), ins.Case) ? ins.Jump : pc + 1;
                            break;
                        }

                        pc = Matching.CaseMatches(ins.Value.Evaluate(Values), ins.Other.Evaluate(Values), ins.Case) ? ins.Jump : pc + 1;
                        break;

                    case OpCode.Delay:
                    {
                        long delay = fast.Fast ? DelayOf(fast.Value) : DelayOf(ins.Value.Evaluate(Values));
                        _pc[p] = pc + 1;
                        _blockedAt[p] = pc;
                        if (delay == 0)
                            _inactive.Add(p);
                        else
                        {
                            ref Event e = ref _heap.Push(_now + delay);
                            e.Kind = EventKind.Resume;
                            e.Index = p;
                            e.A = (ulong)_generation[p];
                        }
                        return steps;
                    }

                    case OpCode.WaitEvent:
                        _pc[p] = pc + 1;
                        _blockedAt[p] = pc;
                        StartWaiting(p, pc);
                        return steps;

                    case OpCode.WaitUntil:
                        if (IsTrue(ins.Value, fast))
                        {
                            pc++;
                            break;
                        }

                        _pc[p] = pc;
                        _blockedAt[p] = pc;
                        StartWaiting(p, pc);
                        return steps;

                    case OpCode.Fork:
                    {
                        ProcessInfo[] branches = ins.Fork.Branches;
                        foreach (ProcessInfo branch in branches)
                        {
                            if (!_done[branch.Index])
                            {
                                _pc[p] = pc;
                                StopOnForkAgain(p, branch.Index);
                                return steps;
                            }
                        }

                        // The branches run once this process waits, in the order they are written (IEEE 1800, 9.3.2).
                        int at = _runningAt + 1;
                        foreach (ProcessInfo branch in branches)
                        {
                            int b = branch.Index;
                            _calls[b]?.Clear();
                            _pc[b] = 0;
                            _done[b] = false;
                            _waitingAt[b] = -1;
                            _joinPc[b] = -1;
                            _blockedAt[b] = -1;
                            _generation[b]++;
                            _running.Insert(at++, b);
                        }

                        if (ins.Fork.Join == JoinKind.None || branches.Length == 0)
                        {
                            pc++;
                            break;
                        }

                        _pc[p] = pc + 1;
                        _blockedAt[p] = pc;
                        _joinPc[p] = pc;
                        return steps;
                    }

                    case OpCode.WaitFork:
                        if (AllDone(_children[p]))
                        {
                            pc++;
                            break;
                        }

                        _pc[p] = pc + 1;
                        _blockedAt[p] = pc;
                        _joinPc[p] = JoiningAll;
                        return steps;

                    case OpCode.DisableFork:
                        foreach (int child in _children[p])
                            Kill(child);
                        pc++;
                        break;

                    case OpCode.Disable:
                        pc = RunDisable(p, pc, ins.Disable);
                        if (_done[p])
                            return steps;   // it was inside what it disabled: a branch of a fork in the block
                        break;

                    case OpCode.Call:
                    {
                        CallSpec call = ins.Call;
                        List<CallFrame> calls = _calls[p] ?? (_calls[p] = new List<CallFrame>());
                        if (calls.Count >= MaxCallDepth)
                        {
                            _pc[p] = pc;
                            StopOnDeepCall(p, call);
                            return steps;
                        }

                        // The arguments in the caller's values, then its signals aside, the task's started afresh, and the inputs in.
                        var given = new LogicVec[call.Inputs.Length];
                        for (int i = 0; i < given.Length; i++)
                            given[i] = call.Inputs[i].Evaluate(Values);
                        var saved = new LogicVec[call.Saved.Length];
                        for (int i = 0; i < saved.Length; i++)
                            saved[i] = Written(call.Saved[i]);
                        calls.Add(new CallFrame { Spec = call, ReturnPc = pc + 1, Saved = saved });

                        for (int i = 0; i < call.Saved.Length; i++)
                            Write(call.Saved[i], 0, call.Starts[i]);
                        for (int i = 0; i < given.Length; i++)
                            Write(call.Formals[i], 0, given[i]);
                        pc = call.Body;
                        break;
                    }

                    case OpCode.Return:
                    {
                        List<CallFrame> calls = _calls[p];
                        if (calls == null || calls.Count == 0 || calls[calls.Count - 1].Spec.Body != ins.Jump)
                        {
                            pc++;   // the call written in place: on to its outputs
                            break;
                        }

                        // The outputs as the call left them, then the caller's signals back, then the outputs given to it.
                        CallFrame frame = calls[calls.Count - 1];
                        calls.RemoveAt(calls.Count - 1);
                        CallSpec call = frame.Spec;
                        var outputs = new LogicVec[call.OutValues.Length];
                        for (int i = 0; i < outputs.Length; i++)
                            outputs[i] = call.OutValues[i].Evaluate(Values);
                        for (int i = 0; i < call.Saved.Length; i++)
                            Write(call.Saved[i], 0, frame.Saved[i]);
                        for (int i = 0; i < outputs.Length; i++)
                            Store(call.OutTargets[i], call.OutWidths[i], outputs[i]);
                        pc = frame.ReturnPc;
                        break;
                    }

                    case OpCode.Force:
                        Force(ref ins, assigned: false);
                        pc++;
                        break;

                    case OpCode.ProceduralAssign:
                        Force(ref ins, assigned: true);
                        pc++;
                        break;

                    case OpCode.Deassign:
                        Deassign(ins.Target);
                        pc++;
                        break;

                    case OpCode.FileOpen:
                        Store(ins.Target, ins.TargetWidth, LogicVec.FromInt64(Open(ins.Value.Evaluate(Values), ins.Other?.Evaluate(Values)), 32));
                        pc++;
                        break;

                    case OpCode.FileClose:
                        Close(Descriptor(ins.Value));
                        pc++;
                        break;

                    case OpCode.FileFlush:
                        FlushFiles(ins.Value == null ? -1 : Descriptor(ins.Value));
                        pc++;
                        break;

                    case OpCode.Release:
                        Release(ins.Target);
                        pc++;
                        break;

                    case OpCode.Print:
                        RunPrint(ins.Print);
                        pc++;
                        break;

                    case OpCode.ReadMemory:
                        ReadMemory(ins.Memory);
                        pc++;
                        break;

                    case OpCode.WriteMemory:
                        WriteMemory(ins.Memory);
                        pc++;
                        break;

                    case OpCode.Finish:
                        _pc[p] = pc;
                        _done[p] = true;
                        _finishing = true;
                        _history.Message(_now, Severity.Info, $"{ins.Text} at t = {_now}: the run ends here.");
                        return steps;

                    case OpCode.Stop:
                        // Suspended, not ended: it waits at the next statement for the run to carry on.
                        _pc[p] = pc + 1;
                        _blockedAt[p] = pc;
                        _suspended.Add(p);
                        _suspending = true;
                        _history.Message(_now, Severity.Info, $"{ins.Text} at t = {_now}: the run is suspended here, and carries on when run again.");
                        return steps;

                    default:
                        _pc[p] = pc;
                        _done[p] = true;
                        _blockedAt[p] = -1;
                        Ended(p);
                        return steps;
                }
            }
        }

        // -----------------------------------------------------------------
        // fork, disable and force (Part L5)
        // -----------------------------------------------------------------

        private bool AllDone(int[] processes)
        {
            foreach (int p in processes)
                if (!_done[p])
                    return false;
            return true;
        }

        /// <summary>A branch has ended: the process that forked it goes on if its join was waiting for that.</summary>
        private void Ended(int child)
        {
            int parent = _parent[child];
            if (parent < 0 || _done[parent])
                return;

            int at = _joinPc[parent];
            if (at == -1)
                return;

            bool goesOn;
            if (at == JoiningAll)
            {
                goesOn = AllDone(_children[parent]);
            }
            else
            {
                ForkSpec fork = _processes[parent].Code[at].Fork;
                if (Array.IndexOf(fork.Branches, _processes[child]) < 0)
                    return;

                goesOn = fork.Join == JoinKind.Any;
                if (!goesOn)
                {
                    goesOn = true;
                    foreach (ProcessInfo branch in fork.Branches)
                        goesOn &= _done[branch.Index];
                }
            }

            if (!goesOn)
                return;

            _joinPc[parent] = -1;
            _blockedAt[parent] = -1;
            _runnable.Add(parent);
        }

        /// <summary>Takes a process out of whatever it was waiting for, and out of the lists that would run it.</summary>
        private void Cancel(int p)
        {
            _wokenRegion[p] = 0;   // a wake it never ran on is no wake (the 15i-3 review)
            _waitingAt[p] = -1;
            _joinPc[p] = -1;
            _generation[p]++;
            Remove(_runnable, p, 0);
            Remove(_inactive, p, 0);
            Remove(_running, p, _runningAt + 1);
            _suspended.Remove(p);
        }

        private static void Remove(List<int> list, int p, int from)
        {
            for (int i = list.Count - 1; i >= from; i--)
                if (list[i] == p)
                    list.RemoveAt(i);
        }

        /// <summary>
        /// Ends a process from outside -- <c>disable fork</c>, or the block that forked it disabled -- and every one it forked.
        /// Ended, it has ended for whatever waits on it: a parent at <c>wait fork</c> goes on once its last child has (IEEE
        /// 1800, 9.6.1), as it does when one runs out (the review of 16c: it waited for good).
        /// </summary>
        private void Kill(int p)
        {
            _calls[p]?.Clear();
            if (!_done[p])
            {
                Cancel(p);
                _done[p] = true;
                _blockedAt[p] = -1;
                Ended(p);
            }

            foreach (int child in _children[p])
                Kill(child);
        }

        /// <summary>Ends the branches of every fork from <paramref name="range"/> in process <paramref name="p"/>.</summary>
        private void KillForksIn(int p, BlockRange range)
        {
            Instruction[] code = _processes[p].Code;
            for (int i = Math.Max(0, range.Start); i < Math.Min(code.Length, range.End); i++)
                if (code[i].Op == OpCode.Fork)
                    foreach (ProcessInfo branch in code[i].Fork.Branches)
                        Kill(branch.Index);
        }

        /// <summary>
        /// <c>disable</c> a named block or a task (IEEE 1800, 9.6.2): every process inside one of its places
        /// goes on after it -- this one at once, any other in the next delta -- and the processes a fork in it
        /// started end. Returns the counter this process goes on from.
        /// </summary>
        /// <remarks>
        /// In an automatic task that has called itself, the block may be under way in several calls at once, and a call made
        /// from inside it runs within it: so the outermost call inside it goes on after it, and every call made since ends
        /// with it, each giving back the signals it put aside (<see cref="LeaveCalls"/>). Only the innermost call left it,
        /// and the calls above went on inside theirs (the review of the 16d engine batch). Disabling the task itself is
        /// the same with the task's own place: every call of it ends.
        /// </remarks>
        private int RunDisable(int p, int pc, DisableSpec spec)
        {
            // Where each place's process is inside it, before anything here ends: a branch ended may wake it at the join it
            // ends, and a process inside goes on past the block, never from there. -1 where it is not inside.
            List<BlockRange> ranges = spec.Ranges;
            if (_kept.Length < ranges.Count)
                _kept = new int[ranges.Count];
            int[] kept = _kept;
            for (int i = 0; i < ranges.Count; i++)
            {
                int q = Owner(ranges[i]);
                kept[i] = q < 0 || _done[q] ? -1 : OutermostInside(q, q == p ? pc : _blockedAt[q], ranges[i]);
            }

            int next = pc + 1;
            for (int i = 0; i < ranges.Count; i++)
            {
                BlockRange range = ranges[i];
                int q = Owner(range);
                if (q < 0)
                    continue;

                if (range.Fork)
                    KillForksIn(q, range);

                // A process inside two of its places -- a task's block, the task called from two places -- leaves the outer.
                if (kept[i] < 0 || !Outermost(ranges, kept, i))
                    continue;

                KillForksIn(q, range);
                LeaveCalls(q, kept[i]);
                if (q == p)
                {
                    next = range.End;
                    continue;
                }

                Cancel(q);
                _pc[q] = range.End;
                _blockedAt[q] = -1;
                _runnable.Add(q);
            }

            return next;
        }

        /// <summary>What <see cref="RunDisable"/> keeps of each place's process, reused: a disable used as a loop's break runs often.</summary>
        private int[] _kept = new int[1];

        /// <summary>The process a place of a block is in, or -1 if it is not this run's.</summary>
        private int Owner(BlockRange range)
        {
            ProcessInfo owner = range.Process;
            int q = owner?.Index ?? -1;
            return q < 0 || q >= _processes.Length || _processes[q] != owner ? -1 : q;
        }

        /// <summary>Whether place <paramref name="i"/> holds its process's outermost call inside any of them, the first if two do.</summary>
        private static bool Outermost(List<BlockRange> ranges, int[] kept, int i)
        {
            for (int j = 0; j < ranges.Count; j++)
                if (j != i && kept[j] >= 0 && ranges[j].Process == ranges[i].Process && (kept[j] < kept[i] || (kept[j] == kept[i] && j < i)))
                    return false;
            return true;
        }

        /// <summary>
        /// How many of process <paramref name="q"/>'s calls of automatic tasks are kept when <paramref name="range"/> is left:
        /// the calls made before the outermost one inside it, which goes on after it -- the process itself, 0, when that is
        /// where it is -- or -1 when no call is inside it. Each call under way is where it called the next, and the last
        /// where the process is, <paramref name="at"/>.
        /// </summary>
        private int OutermostInside(int q, int at, BlockRange range)
        {
            List<CallFrame> calls = _calls[q];
            int depth = calls?.Count ?? 0;
            for (int k = 0; k < depth; k++)
            {
                int called = calls[k].ReturnPc - 1;
                if (called >= range.Start && called < range.End)
                    return k;
            }

            return at >= range.Start && at < range.End ? depth : -1;
        }

        /// <summary>
        /// Ends every call of an automatic task under way in process <paramref name="q"/> past the first <paramref name="keep"/>,
        /// the last first, each giving back the signals it put aside -- so the call it goes on in reads its own -- and nothing
        /// given back to its caller, whose call has ended too.
        /// </summary>
        private void LeaveCalls(int q, int keep)
        {
            List<CallFrame> calls = _calls[q];
            while (calls != null && calls.Count > keep)
            {
                CallFrame frame = calls[calls.Count - 1];
                calls.RemoveAt(calls.Count - 1);
                for (int i = 0; i < frame.Spec.Saved.Length; i++)
                    Write(frame.Spec.Saved[i], 0, frame.Saved[i]);
            }
        }

        private void StopOnDeepCall(int p, CallSpec call)
        {
            Stopped = true;
            _history.Message(_now, Severity.Error,
                $"At t = {_now} {_processes[p].Name} had called {call.Name} {MaxCallDepth:N0} deep, each call inside the last, " +
                "and the run stops there. Does each call come nearer to one that does not call again?");
        }

        private void StopOnForkAgain(int p, int branch)
        {
            Stopped = true;
            _history.Message(_now, Severity.Error,
                $"At t = {_now} {_processes[p].Name} forked {_processes[branch].Name} again while it was still running from the fork " +
                "before, and BitSorter runs one of each branch at a time. Wait for it first (join, wait fork), or end it (disable fork).");
        }

        /// <summary>
        /// <c>force</c> (IEEE 1800, 10.6.2), or with <paramref name="assigned"/> a procedural <c>assign</c> (10.6.1): each piece
        /// of the target takes its bits of the value, and keeps following it. Either replaces one of its own kind on those bits.
        /// </summary>
        private void Force(ref Instruction ins, bool assigned)
        {
            int signals = _signals.Length;
            if (_forces == null)
            {
                _forces = new List<ForceRecord>[signals];
                _forceReaders = new List<ForceRecord>[signals];
            }

            var reads = new HashSet<int>();
            ins.Value.CollectReads(reads);
            var readList = new int[reads.Count];
            reads.CopyTo(readList);

            int offset = ins.TargetWidth;
            foreach (LPiece piece in ins.Target)
            {
                offset -= piece.Width;
                Unforce(piece.Signal, piece.Lowest, piece.Width, assigned);

                var force = new ForceRecord
                {
                    Signal = piece.Signal,
                    Lowest = piece.Lowest,
                    Width = piece.Width,
                    Offset = offset,
                    Total = ins.TargetWidth,
                    Value = ins.Value,
                    Reads = readList,
                    Assigned = assigned,
                };

                (_forces[piece.Signal] ?? (_forces[piece.Signal] = new List<ForceRecord>())).Add(force);
                foreach (int s in readList)
                    (_forceReaders[s] ?? (_forceReaders[s] = new List<ForceRecord>())).Add(force);

                Apply(force);
            }
        }

        /// <summary>A force or an assign takes its value now, and its signal shows it -- not set going again meanwhile.</summary>
        private void Apply(ForceRecord force)
        {
            force.Updating = true;
            force.Current = force.Pending = Value(force);
            Refresh(force.Signal);
            force.Updating = false;
        }

        /// <summary>
        /// <c>release</c>: a wire goes back to what drives it -- z, with nothing driving it; a variable nothing drives keeps
        /// the value it was forced to until it is next written (IEEE 1800, 10.6.2).
        /// </summary>
        private void Release(LPiece[] target)
        {
            foreach (LPiece piece in target)
            {
                if (!Unforce(piece.Signal, piece.Lowest, piece.Width, assigned: false))
                    continue;

                int s = piece.Signal;
                SignalInfo info = _design.Signals[s];
                if (info.Kind == SignalKind.Variable && _driversOf[s].Length == 0)
                    SetWritten(s, Shape(Splice(Written(s), piece.Lowest, Shown(s).Slice(piece.Lowest, piece.Width)), info));

                Refresh(s);
            }
        }

        /// <summary>
        /// <c>deassign</c> (IEEE 1800, 10.6.1): each variable keeps the value it was assigned until it is next written, and takes
        /// writes again. A force over it stays until it is released.
        /// </summary>
        private void Deassign(LPiece[] target)
        {
            foreach (LPiece piece in target)
            {
                int s = piece.Signal;
                List<ForceRecord> forces = _forces?[s];
                if (forces == null)
                    continue;

                LogicVec kept = Written(s);
                foreach (ForceRecord force in forces)
                    if (force.Assigned && force.Lowest < piece.Lowest + piece.Width && force.Lowest + force.Width > piece.Lowest)
                        kept = Splice(kept, force.Lowest, force.Current);
                if (!Unforce(s, piece.Lowest, piece.Width, assigned: true))
                    continue;

                SetWritten(s, Shape(kept, _design.Signals[s]));
                Refresh(s);
            }
        }

        /// <summary>
        /// Takes away every force -- or, <paramref name="assigned"/>, every procedural assign -- from the bits given, and from
        /// those alone: one wider than them keeps its bits below and above, as forces of their own (the 16d sweep, engine-10:
        /// it was taken away whole, so release w[1] released four bits). Whether there was one.
        /// </summary>
        private bool Unforce(int s, int lowest, int width, bool assigned)
        {
            List<ForceRecord> forces = _forces?[s];
            if (forces == null)
                return false;

            bool any = false;
            int top = lowest + width;
            for (int i = forces.Count - 1; i >= 0; i--)
            {
                ForceRecord force = forces[i];
                int end = force.Lowest + force.Width;
                if (force.Assigned != assigned || force.Lowest >= top || end <= lowest)
                    continue;

                forces.RemoveAt(i);
                foreach (int read in force.Reads)
                    _forceReaders[read]?.Remove(force);
                any = true;

                if (force.Lowest < lowest)
                    KeepPart(forces, force, force.Lowest, lowest - force.Lowest);
                if (end > top)
                    KeepPart(forces, force, top, end - top);
            }

            return any;
        }

        /// <summary>The bits of <paramref name="force"/> from <paramref name="lowest"/>, <paramref name="width"/> of them, kept as a force of their own.</summary>
        private void KeepPart(List<ForceRecord> forces, ForceRecord force, int lowest, int width)
        {
            int from = lowest - force.Lowest;
            var part = new ForceRecord
            {
                Signal = force.Signal,
                Lowest = lowest,
                Width = width,
                Offset = force.Offset + from,
                Total = force.Total,
                Value = force.Value,
                Reads = force.Reads,
                Assigned = force.Assigned,
                Current = force.Current.Slice(from, width),
                Pending = force.Pending.IsEmpty ? force.Pending : force.Pending.Slice(from, width),
            };

            forces.Add(part);
            foreach (int read in part.Reads)
                (_forceReaders[read] ?? (_forceReaders[read] = new List<ForceRecord>())).Add(part);
        }

        private LogicVec Value(ForceRecord force) => Fit(force.Value.Evaluate(Values), force.Total).Slice(force.Offset, force.Width);

        /// <summary>A signal's procedural assigns laid over its own value, and its forces over those.</summary>
        private LogicVec Overlay(int s, LogicVec value)
        {
            List<ForceRecord> forces = _forces?[s];
            if (forces == null || forces.Count == 0)
                return value;

            foreach (ForceRecord force in forces)
                if (force.Assigned)
                    value = Splice(value, force.Lowest, force.Current);
            foreach (ForceRecord force in forces)
                if (!force.Assigned)
                    value = Splice(value, force.Lowest, force.Current);
            return Shape(value, _design.Signals[s]);
        }

        /// <summary>A signal's value worked out again now, as a blocking write's is: what a force or a release changes.</summary>
        private void Refresh(int s)
        {
            LogicVec value = Resolve(s);
            if (value.Equals(Shown(s)))
                return;

            Show(s, value);
            Changed(s);
        }

        private void RunPrint(PrintSpec spec)
        {
            switch (spec.Kind)
            {
                case PrintKind.Display:
                    Emit(spec, spec.Render(Values), endLine: true);
                    return;
                case PrintKind.Write:
                    Emit(spec, spec.Render(Values), endLine: false);
                    return;
                case PrintKind.Strobe:
                    _strobes.Add(spec);
                    return;
                case PrintKind.Monitor:
                    // A new $monitor replaces the one before, and prints at the end of this step.
                    _monitor = spec;
                    _monitorLast = null;
                    return;
                case PrintKind.MonitorOn:
                    _monitorOn = true;
                    _monitorLast = null;
                    return;
                case PrintKind.MonitorOff:
                    _monitorOn = false;
                    return;
            }
        }

        /// <summary>
        /// A memory task's address: signed only if the value is -- 8'd128 is 128, never -128 (the 16d sweep, engine-8) -- and
        /// one past what a long holds as the largest, which is outside any memory. <paramref name="fallback"/> when it is
        /// absent or unknown.
        /// </summary>
        private long Number(Expr e, long fallback)
        {
            if (e == null)
                return fallback;

            LogicVec value = e.Evaluate(Values);
            if (!value.IsKnown)
                return fallback;
            if (value.IsSigned)
                return value.TryGetInt64(out long n) ? n : fallback;
            return value.TryGetUInt64(out ulong u) ? (long)Math.Min(u, long.MaxValue) : long.MaxValue;
        }

        private void ReadMemory(MemoryTask task)
        {
            MemoryInfo memory = task.Memory;
            string text = null;

            // A file the run has written and not yet written out is written out first, so it reads what was written.
            if (_options.Files != null)
                FlushPath(task.File);

            if (_options.Files == null || !_options.Files.TryRead(task.File, out text))
            {
                _history.Message(_now, Severity.Error,
                    $"{task.Task} ({task.Where}): there is no file called {task.File}, so {memory.Name} is left as it was.");
                return;
            }

            if (!MemoryImage.TryCheck(text, task.Hex, out string error))
            {
                _history.Message(_now, Severity.Error, $"{task.Task}({task.File}) {error}; {memory.Name} is left as it was.");
                return;
            }

            long start = Number(task.Start, memory.Lowest);
            long end = Number(task.End, memory.Highest);
            long low = Math.Min(start, end), high = Math.Max(start, end);

            if (low < memory.Lowest || high > memory.Highest)
            {
                _history.Message(_now, Severity.Error,
                    $"{task.Task}({task.File}): words {start} to {end} are outside {memory.Name}, which has {memory.Lowest} to {memory.Highest}.");
                return;
            }

            // Where each word of the range is loaded from -- the last of the image's words to land on it, as an @ may go back
            // -- and only those are made, at the memory's width, once the image is stepped through: a load makes no more than
            // the memory holds, however long its file (the review of 16c).
            int words = (int)(high - low + 1);
            var from = new int[words];
            var length = new int[words];
            for (int i = 0; i < words; i++)
                from[i] = -1;

            void Load()
            {
                for (int i = 0; i < words; i++)
                    if (from[i] >= 0)
                        Write(memory.First.Index + (int)(low + i - memory.Lowest), 0, MemoryImage.Word(text, from[i], length[i], task.Hex, memory.Width));
            }

            long step = start <= end ? 1 : -1;
            long at = start;
            int loaded = 0;
            bool addressed = false;
            var reader = new MemoryImage.Reader(text);

            while (reader.Next(out int token, out int size, out int line, out _))
            {
                if (text[token] == '@')
                {
                    addressed = true;
                    MemoryImage.TryAddress(text, token, size, out at);
                    if (at < low || at > high)
                    {
                        Load();
                        _history.Message(_now, Severity.Error,
                            $"{task.Task}({task.File}) line {line}: @{at:x} is outside the words being loaded, {low} to {high}.");
                        return;
                    }

                    continue;
                }

                if (at < low || at > high)
                {
                    Load();
                    _history.Message(_now, Severity.Warning,
                        $"{task.Task}({task.File}) line {line}: more words than {memory.Name} has room for from {start}; the rest are not loaded.");
                    return;
                }

                from[at - low] = token;
                length[at - low] = size;
                loaded++;
                at += step;
            }

            Load();
            if (!addressed && loaded < words)
                _history.Message(_now, Severity.Warning,
                    $"{task.Task}({task.File}): the file has {loaded} words for the {words} of {memory.Name}; the rest are left as they were.");
        }

        private void WriteMemory(MemoryTask task)
        {
            MemoryInfo memory = task.Memory;
            long start = Number(task.Start, memory.Lowest);
            long end = Number(task.End, memory.Highest);

            if (Math.Min(start, end) < memory.Lowest || Math.Max(start, end) > memory.Highest)
            {
                _history.Message(_now, Severity.Error,
                    $"{task.Task}({task.File}): words {start} to {end} are outside {memory.Name}, which has {memory.Lowest} to {memory.Highest}.");
                return;
            }

            if (_options.Files == null)
            {
                _history.Message(_now, Severity.Error, $"{task.Task} ({task.Where}): there is nowhere to write {task.File}.");
                return;
            }

            var words = new List<LogicVec>();
            long step = start <= end ? 1 : -1;
            for (long at = start; ; at += step)
            {
                words.Add(Shown(memory.First.Index + (int)(at - memory.Lowest)));
                if (at == end)
                    break;
            }

            // The image is the file now: what the run kept of it from a $fopen is not written over it later. Kept under the name
            // in another case, it goes out first -- another file, where the files tell the cases apart -- and is let go too.
            string key = SystemVerilog.Syntax.SourcePaths.Normalise(task.File);
            if (_fileTexts.Count > 0 && _fileTexts.TryGetValue(key, out FileText kept))
            {
                if (string.Equals(kept.Key, key, StringComparison.Ordinal))
                    kept.Dirty = false;
                else
                    WriteOut(kept);
                _fileTexts.Remove(key);
            }

            _options.Files.Write(task.File, MemoryImage.Write(words, task.Hex));
        }

        private void StartWaiting(int p, int pc)
        {
            _waitingAt[p] = pc;

            ref Instruction ins = ref _processes[p].Code[pc];
            if (ins.Op != OpCode.WaitEvent)
            {
                // A wait (c) is asked whether it holds, not what changed. One that calls a function or draws a random number is
                // still worked out here once more, as it always was: it leaves something behind.
                if (!_shared.Processes[p][pc].Fast)
                    ins.Value.Evaluate(Values);
                return;
            }

            WaitSpec wait = ins.Wait;
            PackedItem[] items = _shared.Processes[p][pc].Items;
            LogicVec[] last = _last[p];
            Planes[] lastPacked = _lastPacked[p];
            for (int i = 0; i < items.Length; i++)
                if (items[i].Value.Made)
                    lastPacked[i] = _code.Evaluate(items[i].Value, _now0, _values);
                else
                    last[i] = wait.Items[i].Value.Evaluate(Values);
        }

        /// <summary>Whether a change wakes a process waiting at <paramref name="pc"/>; it notes the new values either way.</summary>
        /// <param name="edge">
        /// Whether what woke it is an edge from a known value to a known one -- a clock's, as a flip-flop waits on -- for the
        /// race warning. An edge out of x, as a clock's first at time 0, is no clock's edge yet.
        /// </param>
        /// <param name="between">
        /// Whether the NBA region is landing with updates still to come: only the items that hear each update are asked, and
        /// the rest keep what they were before it, to be asked once it has landed (<see cref="ChangedBetween"/>).
        /// </param>
        /// <param name="by">The signal of the item that fired, for the race warning; -1 when it is no one signal.</param>
        private bool Fired(int p, int pc, bool between, out bool edge, out int by)
        {
            ref Instruction ins = ref _processes[p].Code[pc];
            ref PackedInstruction packed = ref _shared.Processes[p][pc];
            edge = false;
            by = -1;

            if (ins.Op == OpCode.WaitUntil)
                return !between && IsTrue(ins.Value, packed);

            PackedItem[] items = packed.Items;
            LogicVec[] last = _last[p];
            Planes[] lastPacked = _lastPacked[p];
            bool fired = false;

            for (int i = 0; i < items.Length; i++)
            {
                ref PackedItem item = ref items[i];
                if (between && !item.HearsEachUpdate)
                    continue;

                if (item.Value.Made)
                {
                    ref Planes value = ref _code.Evaluate(item.Value, _now0, _values);
                    ref Planes before = ref lastPacked[i];
                    if (!fired && Fires(item.Edge, before, value))
                    {
                        fired = true;
                        edge = item.Edge != EdgeKind.Any && (before.B | value.B) == 0;
                        by = item.Signal;
                        if (packed.Fast)
                            return true;   // the wait begins afresh next time, so what the rest read now is asked of none
                    }

                    before = value;
                    continue;
                }

                LogicVec now = ins.Wait.Items[i].Value.Evaluate(Values);
                if (!fired && Matching.Fires(item.Edge, last[i], now))
                {
                    fired = true;
                    edge = item.Edge != EdgeKind.Any && !last[i].IsEmpty && last[i].IsKnown && now.IsKnown;
                    by = item.Signal;
                }
                last[i] = now;
            }

            return fired;
        }

        /// <summary><see cref="Matching.Fires"/>, of two values of one expression as planes.</summary>
        private static bool Fires(EdgeKind edge, in Planes before, in Planes after)
        {
            ulong differ = (before.A ^ after.A) | (before.B ^ after.B);
            if (edge == EdgeKind.Any)
                return differ != 0;
            if ((differ & 1) == 0 || (before.B & after.B & 1) != 0)
                return false;

            // One of the two is known, so a rise is from 0 or to 1, and a fall from 1 or to 0.
            bool rises = ((before.A | before.B) & 1) == 0 || (after.A & ~after.B & 1) != 0;
            return edge == EdgeKind.Edge || (edge == EdgeKind.Posedge ? rises : !rises);
        }

        /// <summary><see cref="Matching.CaseMatches"/>, as planes.</summary>
        private static bool Matches(in Planes subject, in Planes label, int width, CaseKind kind)
        {
            ulong differ = ((subject.A ^ label.A) | (subject.B ^ label.B)) & LogicVec.LowMask(width);
            if (kind == CaseKind.Z)
                differ &= ~((~subject.A & subject.B) | (~label.A & label.B));
            else if (kind == CaseKind.X)
                differ &= ~(subject.B | label.B);
            return differ == 0;
        }

        /// <summary>Whether an instruction's value is true: x, z and 0 are not.</summary>
        private bool IsTrue(Expr value, in PackedInstruction fast)
        {
            if (!fast.Fast)
                return LogicVec.Truth(value.Evaluate(Values)) == Logic4.One;

            ref Planes now = ref _code.Evaluate(fast.Value, _now0, _values);
            return (now.A & ~now.B) != 0;
        }

        /// <summary>
        /// A delay's value in time units, as the standard reads one (IEEE 1800, 9.4.1): x or z is 0; and a negative one is a
        /// two's-complement unsigned number as wide as a time, 2^64 less its size -- like any delay past what a run can count,
        /// one that never comes due (the review of 16c: it was 0).
        /// </summary>
        private long DelayOf(LogicVec value)
        {
            if (!value.IsKnown)
                return 0;

            long never = long.MaxValue - _now;
            if (value.IsSigned)
                return value.TryGetInt64(out long signed) && signed >= 0 ? Math.Min(signed, never) : never;

            return value.TryGetUInt64(out ulong unsigned) ? (long)Math.Min(unsigned, (ulong)never) : never;
        }

        private long DelayOf(in PackedExpr e)
        {
            ref Planes value = ref _code.Evaluate(e, _now0, _values);
            if (value.B != 0)
                return 0;

            ulong never = (ulong)(long.MaxValue - _now);
            if (e.Signed && (value.A >> (e.Width - 1) & 1) != 0)
                return (long)never;
            return (long)Math.Min(value.A, never);
        }

        /// <summary>A blocking write of up to 64 bits to packed signals: <see cref="Store(LPiece[], int, LogicVec)"/>.</summary>
        private void Store(PackedPiece[] target, int total, ulong a, ulong b)
        {
            int offset = total;
            for (int i = 0; i < target.Length; i++)
            {
                ref PackedPiece piece = ref target[i];
                offset -= piece.Width;
                if (!TryPlace(ref piece, out int signal, out int lowest))
                    continue;

                ulong mask = LogicVec.LowMask(piece.Width);
                Write(signal, lowest, piece.Width, a >> offset & mask, b >> offset & mask);
            }
        }

        /// <summary>Which signal a piece writes and from which bit; false when either is unknown, or a word is outside its memory.</summary>
        private bool TryPlace(ref PackedPiece piece, out int signal, out int lowest)
        {
            signal = piece.Signal;
            lowest = piece.Lowest;
            if (piece.HasOffset && !TryOffset(piece.Offset, out lowest))
                return false;

            if (piece.HasWord)
            {
                if (!TryOffset(piece.Word, out int word) || word < 0 || word >= piece.Depth)
                    return false;
                signal += word;
            }

            return true;
        }

        private bool TryOffset(in PackedExpr offset, out int lowest)
        {
            lowest = 0;
            ref Planes value = ref _code.Evaluate(offset, _now0, _values);
            if (value.B != 0)
                return false;

            if (offset.Signed)
            {
                long signed = PackedCode.Signed(value.A, offset.Width);
                lowest = unchecked((int)signed);
                return lowest == signed;
            }

            lowest = unchecked((int)value.A);
            return value.A <= int.MaxValue;
        }

        /// <summary>A blocking write of up to 64 bits, from <paramref name="lowest"/>, to a packed signal.</summary>
        private void Write(int s, int lowest, int width, ulong a, ulong b)
        {
            ref SignalState state = ref _signals[s];
            if (!Clip(state.Width, ref lowest, ref width, ref a, ref b))
                return;

            ulong bits = LogicVec.LowMask(width) << lowest;
            a = (state.WrittenA & ~bits) | (a << lowest);
            b = (state.WrittenB & ~bits) | (b << lowest);
            if (state.TwoState)
            {
                a &= ~b;
                b = 0;
            }

            state.WrittenA = a;
            state.WrittenB = b;

            // A forced variable takes the write underneath, and shows the force until it is released.
            if (_forces != null)
            {
                LogicVec forced = Overlay(s, Written(s));
                a = forced.LowA;
                b = forced.LowB;
            }

            if (a == _now0[s].A && b == _now0[s].B)
                return;

            Show(s, a, b);
            if (_writer != NoOrigin)
                MarkOrigin(s, _writer, _writerWrote >= 0 ? _writerWrote : s);

            Changed(s);
        }

        /// <summary><see cref="Clip(int, ref int, ref LogicVec)"/>, of a piece's planes.</summary>
        private static bool Clip(int size, ref int lowest, ref int width, ref ulong a, ref ulong b)
        {
            long top = (long)lowest + width;
            if (lowest >= size || top <= 0)
                return false;

            if (lowest >= 0 && top <= size)
                return true;

            if (lowest < 0)
            {
                a >>= -lowest;   // by less than the piece's width, since some of it is inside
                b >>= -lowest;
                width = (int)top;
                lowest = 0;
            }

            width = Math.Min(width, size - lowest);
            a &= LogicVec.LowMask(width);
            b &= LogicVec.LowMask(width);
            return true;
        }

        /// <summary>A blocking write: each piece of the target takes its bits of the value, now.</summary>
        private void Store(LPiece[] target, int total, LogicVec value)
        {
            if (value.Width != total)
                value = value.Extend(total, false);

            int offset = total;
            foreach (LPiece piece in target)
            {
                offset -= piece.Width;
                LogicVec part = target.Length == 1 ? value : value.Slice(offset, piece.Width);

                int lowest = piece.Lowest;
                if (piece.Offset != null && !TryOffset(piece.Offset, out lowest))
                    continue;

                if (!TryWord(piece, out int signal))
                    continue;

                Write(signal, lowest, part);
            }
        }

        /// <summary>The signal a piece writes: its own, or the word of a memory its index picks; false if that is unknown or outside.</summary>
        private bool TryWord(in LPiece piece, out int signal)
        {
            signal = piece.Signal;
            if (piece.Word == null)
                return true;

            if (!TryOffset(piece.Word, out int word) || word < 0 || word >= piece.Depth)
                return false;

            signal += word;
            return true;
        }

        private void Write(int s, int lowest, LogicVec part)
        {
            SignalInfo info = _design.Signals[s];
            if (!Clip(info.Width, ref lowest, ref part))
                return;

            if (_signals[s].Packed)
            {
                Write(s, lowest, part.Width, part.LowA, part.LowB);
                return;
            }

            LogicVec next = Shape(Splice(_written[s], lowest, part), info);
            _written[s] = next;

            // A forced variable takes the write underneath, and shows the force until it is released.
            if (_forces != null)
                next = Overlay(s, next);

            if (next.Equals(_values[s]))
                return;

            Show(s, next);
            if (_writer != NoOrigin)
                MarkOrigin(s, _writer, _writerWrote >= 0 ? _writerWrote : s);

            Changed(s);
        }

        // -----------------------------------------------------------------
        // The race warning (Part 15i-3)
        // -----------------------------------------------------------------

        private void MarkOrigin(int s, int origin, int written)
        {
            if (_originRegion[s] != _region)
            {
                _markedInRegion.Add(s);
                _originRegion[s] = _region;
                _origin[s] = origin;
                _written0[s] = written;
            }
            else if (_origin[s] != origin)
            {
                _origin[s] = SeveralOrigins;
            }
        }

        private void Arrive(int s, int origin, int written)
        {
            if (_arrivingRegion[s] != _region)
            {
                _arrivingRegion[s] = _region;
                _arriving[s] = origin;
                _arrivingWritten[s] = written;
            }
            else if (_arriving[s] != origin)
            {
                _arriving[s] = SeveralOrigins;
            }
        }

        private void DriverReads(int d, int origin, int written)
        {
            if (_driverOriginRegion[d] != _region)
            {
                _driverOriginRegion[d] = _region;
                _driverOrigin[d] = origin;
                _driverWritten[d] = written;
            }
            else if (_driverOrigin[d] != origin)
            {
                _driverOrigin[d] = SeveralOrigins;
            }
        }

        /// <summary>
        /// The region ends: each process an edge woke in it is told of a signal it reads that changed in it by a blocking
        /// write, from one process that is neither it nor the one the edge came from. The two ran in no set order -- this
        /// engine runs a design's processes in a fixed one, and another simulator may run them in another -- so what it read
        /// is a race. An edge or a change from several processes, or from none, is left alone: it cannot be told which came first.
        /// </summary>
        private void CheckRaces()
        {
            if (_markedInRegion.Count > 0)
            {
                for (int i = 0; i < _sampled.Count; i++)
                {
                    (int p, int trigger, int clock, int pc) = _sampled[i];
                    if (trigger < 0)
                        continue;
                    ulong[] reads = null;
                    foreach (int r in _markedInRegion)
                    {
                        // The writer that made the edge itself -- a testbench's clock -- is the commonest, and asked first.
                        int q = _origin[r];
                        if (q < 0 || q == p || q == trigger)
                            continue;
                        reads ??= ReadsFrom(p, pc);
                        if ((reads[r >> 6] >> (r & 63) & 1) == 0)
                            continue;
                        // Ordered after all, by a chain of causes (the 15i-3 review): the writer made the edge, however far
                        // back; the reader, or what woke it, set the writer going; or one forked the other.
                        if (Caused(q, trigger) || Caused(p, q) || Caused(q, p))
                            continue;
                        if (_racesSaid.Add(((long)q << 32) | (uint)p))
                            SayRace(p, q, r, clock);
                    }
                }
            }
            _sampled.Clear();
            _markedInRegion.Clear();
        }

        /// <summary>
        /// Whether <paramref name="cause"/> set <paramref name="effect"/> going this region: is it, or what woke it, or the
        /// process that forked it, and so on back.
        /// </summary>
        private bool Caused(int cause, int effect)
        {
            int at = effect;
            for (int steps = 0; at >= 0 && steps < 64; steps++)
            {
                if (at == cause)
                    return true;
                if (_wakerRegion[at] == _region && _wakerOf[at] >= 0 && _wakerOf[at] != at)
                    at = _wakerOf[at];
                else
                    at = _parent[at];
            }
            return false;
        }

        private void SayRace(int p, int q, int r, int clock)
        {
            // What the writer wrote, and what the reader reads of it where that is another name -- a port, a wire after it.
            int w = _written0[r];
            string wrote = w >= 0 && w < _design.Signals.Count ? _design.Signals[w].Name : _design.Signals[r].Name;
            string read = _design.Signals[r].Name, edge = _design.Signals[clock].Name;
            string reader = _processes[p].Name, writer = _processes[q].Name;
            string reaching = read == wrote ? "" : $" (which {read} follows)";
            _history.Message(_now, Severity.Warning,
                $"At t = {_now} {writer} changes {wrote}{reaching} with a blocking assignment at the edge of {edge} that runs " +
                $"{reader}, which reads it. The two may run in either order, so {reader} may see the value from before the " +
                $"change or after it, and another simulator may not agree with this one. Change {wrote} away from the edge -- " +
                "on the other edge, or a moment after it -- or with <=. (Said once for these two.)");
        }

        /// <summary>
        /// What <paramref name="p"/> reads from <paramref name="pc"/> on, every way its jumps may take, up to where it next
        /// waits -- a delay, an event, a wait, a fork, a stop or its end -- as the wake that took up there runs. An asynchronous
        /// reset its body tests is read like any value.
        /// </summary>
        private ulong[] ReadsFrom(int p, int pc)
        {
            Instruction[] code = _processes[p].Code;
            ulong[][] known = _readsFrom[p] ?? (_readsFrom[p] = new ulong[code.Length][]);
            if (known[pc] != null)
                return known[pc];

            var reads = new HashSet<int>();
            var seen = new HashSet<int>();
            var todo = new Stack<int>();
            todo.Push(pc);
            while (todo.Count > 0)
            {
                int at = todo.Pop();
                if (at < 0 || at >= code.Length || !seen.Add(at))
                    continue;
                ref Instruction ins = ref code[at];
                switch (ins.Op)
                {
                    case OpCode.Delay:
                    case OpCode.WaitEvent:
                    case OpCode.WaitUntil:
                    case OpCode.Stop:
                    case OpCode.Finish:
                        continue;

                    // A fork waits for its branches, but join_none, which goes on at once: what is read after it is read on
                    // this wake too (the 16d sweep, engine-18's test found the reads stopping there).
                    case OpCode.Fork:
                        if (ins.Fork.Join == JoinKind.None)
                            todo.Push(at + 1);
                        continue;
                }
                ins.Value?.CollectReads(reads);
                ins.Other?.CollectReads(reads);
                foreach (LPiece piece in ins.Target ?? Array.Empty<LPiece>())
                {
                    piece.Offset?.CollectReads(reads);
                    piece.Word?.CollectReads(reads);
                }
                switch (ins.Op)
                {
                    case OpCode.Jump:
                        todo.Push(ins.Jump);
                        break;
                    case OpCode.Call:
                        foreach (Expr input in ins.Call.Inputs)
                            input.CollectReads(reads);
                        todo.Push(ins.Call.Body);
                        todo.Push(at + 1);
                        break;
                    case OpCode.JumpIf:
                    case OpCode.JumpUnless:
                    case OpCode.JumpIfMatch:
                        todo.Push(ins.Jump);
                        todo.Push(at + 1);
                        break;
                    default:
                        todo.Push(at + 1);
                        break;
                }
            }

            var bits = new ulong[(_signals.Length + 63) >> 6];
            foreach (int s in reads)
                bits[s >> 6] |= 1UL << (s & 63);
            return known[pc] = bits;
        }

        /// <summary>A nonblocking write of up to 64 bits to packed signals.</summary>
        private void ScheduleLater(ref PackedInstruction ins, int total, bool delayed)
        {
            ref Planes worked = ref _code.Evaluate(ins.Value, _now0, _values);
            ulong valueA = worked.A, valueB = worked.B;   // its slot may be used again below
            long delay = delayed ? DelayOf(ins.Other) : 0;

            int offset = total;
            for (int i = 0; i < ins.Target.Length; i++)
            {
                ref PackedPiece piece = ref ins.Target[i];
                offset -= piece.Width;
                if (!TryPlace(ref piece, out int signal, out int lowest))
                    continue;

                int width = piece.Width;
                ulong mask = LogicVec.LowMask(width), a = valueA >> offset & mask, b = valueB >> offset & mask;
                if (!Clip(_signals[signal].Width, ref lowest, ref width, ref a, ref b))
                    continue;

                ref Event e = ref delay == 0 ? ref _nba.Add() : ref _heap.Push(_now + delay);
                e.Kind = EventKind.Nba;
                e.Index = signal;
                e.Lowest = lowest;
                e.Width = width;
                e.A = a;
                e.B = b;
            }
        }

        /// <summary>A nonblocking write: the value and where it goes are worked out now; it lands in an NBA region.</summary>
        private void ScheduleLater(ref Instruction ins)
        {
            LogicVec value = ins.Value.Evaluate(Values);
            if (value.Width != ins.TargetWidth)
                value = value.Extend(ins.TargetWidth, false);

            long delay = ins.Other == null ? 0 : DelayOf(ins.Other.Evaluate(Values));

            int offset = ins.TargetWidth;
            foreach (LPiece piece in ins.Target)
            {
                offset -= piece.Width;
                LogicVec part = ins.Target.Length == 1 ? value : value.Slice(offset, piece.Width);

                int lowest = piece.Lowest;
                if (piece.Offset != null && !TryOffset(piece.Offset, out lowest))
                    continue;

                if (!TryWord(piece, out int signal))
                    continue;

                if (!Clip(_design.Signals[signal].Width, ref lowest, ref part))
                    continue;

                Event e = Carrying(EventKind.Nba, signal, lowest, part);
                if (delay == 0)
                    _nba.Add(e);
                else
                    _heap.Push(_now + delay, e);
            }
        }

        /// <summary>Where a select worked out at run time puts its piece; false if that is unknown.</summary>
        private bool TryOffset(Expr offset, out int lowest) => TryOffset(offset, Values, out lowest);

        /// <summary>A select's place, worked out from <paramref name="values"/>: false when it is unknown or too large.</summary>
        internal static bool TryOffset(Expr offset, LogicVec[] values, out int lowest)
        {
            lowest = 0;
            LogicVec value = offset.Evaluate(values);
            if (!value.IsKnown)
                return false;

            if (value.IsSigned)
            {
                if (!value.TryGetInt64(out long signed) || signed < int.MinValue || signed > int.MaxValue)
                    return false;
                lowest = (int)signed;
                return true;
            }

            if (!value.TryGetUInt64(out ulong unsigned) || unsigned > int.MaxValue)
                return false;

            lowest = (int)unsigned;
            return true;
        }

        /// <summary>The part of a piece that lands inside a signal of <paramref name="width"/> bits; false if none does.</summary>
        internal static bool Clip(int width, ref int lowest, ref LogicVec part)
        {
            long top = (long)lowest + part.Width;
            if (lowest >= width || top <= 0)
                return false;

            if (lowest < 0)
            {
                part = part.Slice(-lowest, (int)top);
                lowest = 0;
            }

            if (lowest + part.Width > width)
                part = part.Slice(0, width - lowest);

            return true;
        }

        // -----------------------------------------------------------------
        // Values
        // -----------------------------------------------------------------

        /// <summary>A signal's value from its drivers or from what was last written, with any force laid over it.</summary>
        private LogicVec Resolve(int s) => _forces == null ? ResolveOwn(s) : Overlay(s, ResolveOwn(s));

        /// <summary>
        /// A signal's value from its drivers -- resolved as a wire if it has several -- or from what was last written: for a net
        /// nothing drives, the value it started with, z, which nothing writes (the review of 16c: it was the value shown, so a
        /// force on one was kept once released).
        /// </summary>
        private LogicVec ResolveOwn(int s)
        {
            SignalInfo info = _design.Signals[s];
            int[] drivers = _driversOf[s];

            if (drivers.Length == 0)
                return Written(s);

            if (_pieces[s] != null)
                return Shape(_pieces[s].Copy(), info);
            if (_sliced[s])
                return Shape(ResolveSlices(info, drivers), info);

            LogicVec value = Output(drivers[0]);
            for (int i = 1; i < drivers.Length; i++)
                value = LogicVec.ResolveWire(value, Output(drivers[i]));

            return Shape(value, info);
        }

        /// <summary>A packed signal's own value, with no force anywhere: <see cref="ResolveOwn"/>, as planes.</summary>
        private void ResolvePacked(int s, out ulong a, out ulong b)
        {
            ref SignalState state = ref _signals[s];
            int[] drivers = _driversOf[s];
            if (drivers.Length == 0)
            {
                a = state.WrittenA;
                b = state.WrittenB;
                return;
            }

            if (state.Apart)
            {
                a = state.OwnA;
                b = state.OwnB;
            }
            else if (!_sliced[s])
            {
                a = _states[drivers[0]].OutA;
                b = _states[drivers[0]].OutB;
                for (int i = 1; i < drivers.Length; i++)
                    LogicVec.ResolvePlanes(a, b, _states[drivers[i]].OutA, _states[drivers[i]].OutB, out a, out b);
            }
            else
            {
                LogicVec value = ResolveOwn(s);
                a = value.LowA;
                b = value.LowB;
            }

            if (state.TwoState)
            {
                a &= ~b;
                b = 0;
            }
        }

        /// <summary>
        /// A signal some of whose drivers drive only some of its bits. On a wire every driver
        /// contributes z outside its slice and the contributions resolve as drivers do; a variable's
        /// slices never overlap (the builder refuses that), so each is put in place, and a bit no
        /// driver reaches is x.
        /// </summary>
        private LogicVec ResolveSlices(SignalInfo info, int[] drivers)
        {
            bool net = info.Kind != SignalKind.Variable;
            if (info.Width > 64)
                return PiecesOf(info, drivers).ToValue();

            // One word: made afresh for each piece, which allocates nothing.
            LogicVec undriven = LogicVec.Fill(net ? Logic4.Z : Logic4.X, info.Width), value = undriven;
            foreach (int d in drivers)
                value = net ? LogicVec.ResolveWire(value, Splice(undriven, _drivers[d].TargetLowest, Output(d)))
                    : Splice(value, _drivers[d].TargetLowest, Output(d));
            return value;
        }

        private LogicVec.Pieces PiecesOf(SignalInfo info, int[] drivers)
        {
            bool net = info.Kind != SignalKind.Variable;
            var pieces = new LogicVec.Pieces(net ? Logic4.Z : Logic4.X, info.Width);
            foreach (int d in drivers)
                if (net)
                    pieces.Resolve(_drivers[d].TargetLowest, Output(d));
                else
                    pieces.Put(_drivers[d].TargetLowest, Output(d));
            return pieces;
        }

        private void PutPiece(int s, int d) => _pieces[s].Put(_states[d].Lowest, Output(d));

        /// <summary><paramref name="into"/> with <paramref name="part"/> in place of its bits from <paramref name="lowest"/>.</summary>
        internal static LogicVec Splice(LogicVec into, int lowest, LogicVec part)
        {
            int width = into.Width;
            int top = lowest + part.Width;
            LogicVec result = part;

            if (top < width)
                result = LogicVec.Concat(into.Slice(top, width - top), result);
            if (lowest > 0)
                result = LogicVec.Concat(result, into.Slice(0, lowest));

            return result;
        }

        // -----------------------------------------------------------------
        // Stopping
        // -----------------------------------------------------------------

        private void StopOnLoop(long time)
        {
            var names = new StringBuilder();
            int shown = 0;

            bool forced = false;
            for (int i = 0; i < _current.Count; i++)
            {
                Event e = _current.Items[i];
                if (e.Kind != EventKind.DriverUpdate && e.Kind != EventKind.ForceUpdate || shown == 8)
                    continue;

                if (names.Length > 0) names.Append(", ");
                names.Append(e.Kind == EventKind.ForceUpdate ? _design.Signals[e.Index].Name : _design[_drivers[e.Index].Target].Name);
                forced |= e.Kind == EventKind.ForceUpdate;
                shown++;
            }

            // And what is to be worked out again, a driver a process's write set going (the 16d sweep, engine-17: a loop through
            // a process and an assign was named by nothing), and the processes woken.
            for (int i = 0; i < _toEvaluateCount; i++)
            {
                int d = _toEvaluate[i];
                if (shown == 8)
                    break;

                string name = _design[_drivers[d].Target].Name;
                if (names.ToString().Contains(name))
                    continue;
                if (names.Length > 0) names.Append(", ");
                names.Append(name);
                shown++;
            }

            foreach (int p in _runnable)
            {
                if (shown == 8)
                    break;

                if (names.Length > 0) names.Append(", ");
                names.Append(_processes[p].Name);
                shown++;
            }

            Stopped = true;
            _history.Message(time, Severity.Error,
                $"At t = {time} the circuit was still changing after {_options.MaxDeltas} delta cycles: " +
                $"a loop with no delay never settles. Still changing: {names}. " +
                (forced ? "A force follows what it reads, its own signal included: force it to a value that does not read it, or "
                        : "Give a gate in the loop a delay, or ") +
                "break the loop.");
        }

        /// <summary>
        /// A function stopped short since the last time this asked -- a loop that never ends, or calls with no way out
        /// (<see cref="FunctionRunner"/>) -- said at the time it happened, each reason once a run. One that never ends stops
        /// the run, as a process that never waits does (the 16d sweep, engine-3): the run went on, and every later call of
        /// it spent the steps again.
        /// </summary>
        private void SayFunctionsStopped()
        {
            if (FunctionRunner.Stopped == null)
                return;
            bool runaway = FunctionRunner.Runaway;
            string stopped = FunctionRunner.TakeStopped();
            if (_functionsStopped.Add(stopped))
                _history.Message(_now, Severity.Error, $"At t = {_now} {stopped}");
            if (runaway)
                Stopped = true;
        }

        private void StopOnRunaway(int p)
        {
            Stopped = true;
            _history.Message(_now, Severity.Error,
                $"At t = {_now} {_processes[p].Name} ran {_options.MaxProcessSteps:N0} steps without waiting: a loop with no " +
                "delay or event control never hands back. Give it a #delay or an @(...).");
        }

        /// <summary>The bytes the history may hold: 80 for each thing <see cref="SimOptions.MaxRecorded"/> lets it keep.</summary>
        private long MaxRecordedBytes => _options.MaxRecorded > long.MaxValue / 80 ? long.MaxValue : _options.MaxRecorded * 80;

        /// <summary>Whether the history holds more things, or more bytes, than a run may keep.</summary>
        private bool HistoryFull => _history.Recorded > _options.MaxRecorded || _history.RecordedBytes > MaxRecordedBytes;

        private void StopOnFullHistory()
        {
            Stopped = true;
            string kept = _history.Recorded > _options.MaxRecorded
                ? $"{_history.Recorded.ToString("N0", CultureInfo.InvariantCulture)} changes, transitions and lines printed, more than the " +
                  $"{_options.MaxRecorded.ToString("N0", CultureInfo.InvariantCulture)}"
                : $"about {Megabytes(_history.RecordedBytes)} MB of changes, transitions and lines printed, more than the " +
                  $"{Megabytes(MaxRecordedBytes)} MB";
            _history.Message(_now, Severity.Error,
                $"At t = {_now} the run had kept {kept} a run may keep. Run to an earlier time, or end the testbench with $finish.");
        }

        private static string Megabytes(long bytes) => (bytes / (1024.0 * 1024.0)).ToString("N1", CultureInfo.InvariantCulture);

        private void MarkDirty(int s)
        {
            if (_signalStamp[s] == _stamp)
                return;

            _signalStamp[s] = _stamp;
            _dirty[_dirtyCount++] = s;
        }

        private void MarkToEvaluate(int d)
        {
            if (_driverStamp[d] == _evalEpoch)
                return;

            _driverStamp[d] = _evalEpoch;
            _toEvaluate[_toEvaluateCount++] = d;
        }

        /// <summary>A value at a signal's width and signedness: how it is held.</summary>
        /// <summary>
        /// A value as <paramref name="info"/> holds it: at its width and signedness, and -- for a 2-state
        /// signal -- with every x and z as 0. Every value a signal takes comes through here: its start,
        /// what a stimulus, a process, a nonblocking write or its drivers give it.
        /// </summary>
        internal static LogicVec Shape(LogicVec value, SignalInfo info)
        {
            LogicVec sized = value.Width == info.Width ? value : value.Extend(info.Width, false);
            LogicVec typed = info.Signed ? sized.AsSigned() : sized.AsUnsigned();
            return info.TwoState ? typed.ToTwoState() : typed;
        }

        /// <summary>A driver's output at its target's width, as plain bits: signedness belongs to the signal.</summary>
        private static LogicVec Fit(LogicVec value, int width) =>
            (value.Width == width ? value : value.Extend(width, false)).AsUnsigned();

        /// <summary>
        /// A binary min-heap of events by time, then by when they were scheduled. Grows, never shrinks, allocates nothing once
        /// grown. The heap moves only times and places: the events stay where they were put.
        /// </summary>
        private sealed class EventHeap
        {
            private struct Item
            {
                public long Time, Seq;
                public int At;
            }

            private Item[] _items = new Item[64];
            private Event[] _events = new Event[64];
            private long _seq;

            public int Count { get; private set; }

            public long NextTime => _items[0].Time;

            public void Push(long time, in Event e) => Push(time) = e;

            /// <summary>Room for an event at <paramref name="time"/>, to be filled in at once.</summary>
            public ref Event Push(long time)
            {
                if (Count == _items.Length)
                {
                    int was = _items.Length;
                    Array.Resize(ref _items, was * 2);
                    Array.Resize(ref _events, was * 2);
                    for (int k = was; k < _items.Length; k++)
                        _items[k].At = k;
                }
                else if (_seq == 0)
                {
                    for (int k = 0; k < _items.Length; k++)
                        _items[k].At = k;
                }

                // Past the heap each item keeps a place that is free.
                int i = Count++;
                var item = new Item { Time = time, Seq = ++_seq, At = _items[i].At };
                while (i > 0)
                {
                    int parent = (i - 1) >> 1;
                    if (!Before(item, _items[parent]))
                        break;
                    _items[i] = _items[parent];
                    i = parent;
                }

                _items[i] = item;
                return ref _events[item.At];
            }

            /// <summary>The next event, good until another is pushed.</summary>
            public ref Event Pop()
            {
                int at = _items[0].At;
                Item last = _items[--Count];

                if (Count > 0)
                {
                    int i = 0;
                    while (true)
                    {
                        int child = 2 * i + 1;
                        if (child >= Count)
                            break;
                        if (child + 1 < Count && Before(_items[child + 1], _items[child]))
                            child++;
                        if (!Before(_items[child], last))
                            break;
                        _items[i] = _items[child];
                        i = child;
                    }

                    _items[i] = last;
                }

                _items[Count].At = at;
                return ref _events[at];
            }

            private static bool Before(in Item a, in Item b) => a.Time < b.Time || (a.Time == b.Time && a.Seq < b.Seq);
        }
    }
}
