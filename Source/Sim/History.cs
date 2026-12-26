using System;
using System.Collections.Generic;
using BitSorter.SystemVerilog;

namespace BitSorter.Sim
{
    /// <summary>A signal taking a new value: when, in which delta of that time step, and what.</summary>
    public readonly struct ValueChange
    {
        public readonly long Time;

        /// <summary>
        /// Which round of the time step it happened in: 0 for the first. Zero-delay logic settles over
        /// several rounds at one time, and a signal can change more than once in them.
        /// </summary>
        public readonly int Delta;

        public readonly LogicVec Value;

        internal ValueChange(long time, int delta, LogicVec value)
        {
            Time = time;
            Delta = delta;
            Value = value;
        }

        public override string ToString() => $"{Time}.{Delta} {Value.Format(Radix.Binary)}";
    }

    /// <summary>What happened to a transition in flight.</summary>
    public enum TransitionOutcome
    {
        /// <summary>Still on its way.</summary>
        Pending,

        /// <summary>Arrived: the driver's output took the value.</summary>
        Applied,

        /// <summary>
        /// Cancelled before it arrived, because the driver's inputs changed again: a pulse shorter
        /// than the delay, swallowed (inertial delay). This is the glitch the look draws dying on its wire.
        /// </summary>
        Swallowed,
    }

    /// <summary>
    /// A change a driver scheduled: its output heading for <see cref="Value"/>, decided at
    /// <see cref="ScheduledAt"/> and due at <see cref="DueAt"/>, and how that ended.
    /// </summary>
    /// <remarks>
    /// The engine records scheduling as well as results because the look draws the change travelling
    /// out of the gate that caused it for the gate's delay -- and a value-change log cannot say a
    /// change was ever on its way, least of all one that was swallowed (Docs/architecture-5.md, ADR-6).
    /// </remarks>
    public struct Transition
    {
        public int Driver;
        public SignalId Target;
        public long ScheduledAt;
        public long DueAt;
        public LogicVec Value;
        public TransitionOutcome Outcome;

        /// <summary>When it arrived or was swallowed; meaningless while pending.</summary>
        public long EndedAt;

        public override string ToString() =>
            $"driver {Driver} -> {Value.Format(Radix.Binary)} scheduled {ScheduledAt} due {DueAt}: {Outcome}" +
            (Outcome == TransitionOutcome.Pending ? "" : $" at {EndedAt}");
    }

    public enum Severity { Info, Warning, Error }

    /// <summary>Something the run has to say: a diagnostic now, <c>$info</c> and <c>$error</c> from Part 5.</summary>
    public readonly struct SimMessage
    {
        public readonly long Time;
        public readonly Severity Severity;
        public readonly string Text;

        internal SimMessage(long time, Severity severity, string text)
        {
            Time = time;
            Severity = severity;
            Text = text;
        }

        public override string ToString() => $"{Time}: {Severity}: {Text}";
    }

    /// <summary>
    /// Everything a run did, as the view reads it: every signal's value changes, every transition in
    /// flight, and every message. Rewinding, scrubbing and stepping back are lookups here; nothing
    /// re-runs (ADR-6).
    /// </summary>
    public sealed class History
    {
        // Kept as plain words, nothing in them for the garbage collector to follow: a run of 100,000 cycles keeps over a
        // million records, and each held a LogicVec's array reference to be walked, though only a value over 64 bits has one.
        // Those are kept in a list of their own, and a record holds the place there in its A.

        private struct PackedChange
        {
            public long Time;
            public ulong A, B;
            public int Delta;
        }

        private struct PackedTransition
        {
            public long ScheduledAt, DueAt, EndedAt;
            public ulong A, B;
            public int Driver, Target, Width;
            public TransitionOutcome Outcome;
        }

        private readonly Buffer<PackedChange>[] _changes;
        private readonly int[] _widths;
        private readonly bool[] _signed;
        private readonly Buffer<PackedTransition> _transitions = new Buffer<PackedTransition>(64);
        private readonly List<LogicVec> _wide = new List<LogicVec>();
        private readonly List<SimMessage> _messages = new List<SimMessage>();
        private readonly List<long> _suspensions = new List<long>();

        internal History(IReadOnlyList<SignalInfo> signals)
        {
            _changes = new Buffer<PackedChange>[signals.Count];
            _widths = new int[signals.Count];
            _signed = new bool[signals.Count];
            for (int i = 0; i < signals.Count; i++)
            {
                _changes[i] = new Buffer<PackedChange>(4);
                _widths[i] = signals[i].Width;
                _signed[i] = signals[i].Signed;
            }
        }

        /// <summary>A change's value, made from its words.</summary>
        private LogicVec ValueOf(int signal, in PackedChange change) =>
            _widths[signal] > 64 ? _wide[(int)change.A] : LogicVec.FromPlanes(_widths[signal], _signed[signal], change.A, change.B);

        /// <summary>Whether two of one signal's changes hold the same value.</summary>
        private bool Same(int signal, in PackedChange a, in PackedChange b) =>
            _widths[signal] > 64 ? _wide[(int)a.A].Equals(_wide[(int)b.A]) : a.A == b.A && a.B == b.B;

        /// <summary>How many changes a signal has had, its starting value included.</summary>
        public int ChangeCount(SignalId signal) => _changes[signal.Index].Count;

        /// <summary>One of a signal's changes, in order: the first is its value at time 0, before anything ran.</summary>
        public ValueChange Change(SignalId signal, int index)
        {
            ref PackedChange change = ref _changes[signal.Index].Ref(index);
            return new ValueChange(change.Time, change.Delta, ValueOf(signal.Index, change));
        }

        /// <summary>When one of a signal's changes was, for a reader that wants no more of it.</summary>
        public long ChangeTime(SignalId signal, int index) => _changes[signal.Index].Ref(index).Time;

        /// <summary>Whether two of a signal's changes are to the same value.</summary>
        public bool SameValue(SignalId signal, int first, int second) =>
            Same(signal.Index, _changes[signal.Index].Ref(first), _changes[signal.Index].Ref(second));

        /// <summary>A signal's changes, each the last of its time step: what a waveform and a VCD show.</summary>
        public List<ValueChange> SettledChanges(SignalId signal)
        {
            Buffer<PackedChange> all = _changes[signal.Index];
            var settled = new List<ValueChange>(all.Count);
            int last = -1;

            for (int i = 0; i < all.Count; i++)
            {
                bool lastOfItsTime = i == all.Count - 1 || all.Ref(i + 1).Time != all.Ref(i).Time;
                if (!lastOfItsTime)
                    continue;

                if (last >= 0 && Same(signal.Index, all.Ref(last), all.Ref(i)))
                    continue;

                last = i;
                settled.Add(Change(signal, i));
            }

            return settled;
        }

        /// <summary>A signal's value once time step <paramref name="time"/> has settled.</summary>
        public LogicVec ValueAt(SignalId signal, long time)
        {
            Buffer<PackedChange> changes = _changes[signal.Index];

            int low = 0, high = changes.Count - 1, found = 0;
            while (low <= high)
            {
                int mid = (low + high) >> 1;
                if (changes.Ref(mid).Time <= time)
                {
                    found = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return ValueOf(signal.Index, changes.Ref(found));
        }

        /// <summary>
        /// The value <paramref name="signal"/> held before it last took the value it has once <paramref name="time"/> has
        /// settled -- the state a machine came from (Part 15h-6e) -- or that value itself where it never held another.
        /// </summary>
        public LogicVec ValueBefore(SignalId signal, long time)
        {
            Buffer<PackedChange> changes = _changes[signal.Index];

            int low = 0, high = changes.Count - 1, found = 0;
            while (low <= high)
            {
                int mid = (low + high) >> 1;
                if (changes.Ref(mid).Time <= time)
                {
                    found = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            for (int i = found - 1; i >= 0; i--)
                if (!Same(signal.Index, changes.Ref(i), changes.Ref(found)))
                    return ValueOf(signal.Index, changes.Ref(i));
            return ValueOf(signal.Index, changes.Ref(found));
        }

        /// <summary>The first time after <paramref name="time"/> at which any signal changed, if one did.</summary>
        public long? NextChangeAfter(long time)
        {
            long? next = null;
            foreach (Buffer<PackedChange> changes in _changes)
            {
                for (int i = 0; i < changes.Count; i++)
                {
                    if (changes.Ref(i).Time > time)
                    {
                        if (next == null || changes.Ref(i).Time < next) next = changes.Ref(i).Time;
                        break;
                    }
                }
            }

            return next;
        }

        /// <summary>The last time before <paramref name="time"/> at which any signal changed, if one did.</summary>
        public long? LastChangeBefore(long time)
        {
            long? last = null;
            foreach (Buffer<PackedChange> changes in _changes)
            {
                for (int i = changes.Count - 1; i >= 0; i--)
                {
                    if (changes.Ref(i).Time < time)
                    {
                        if (last == null || changes.Ref(i).Time > last) last = changes.Ref(i).Time;
                        break;
                    }
                }
            }

            return last;
        }

        /// <summary>How many transitions were recorded.</summary>
        public int TransitionCount => _transitions.Count;

        public Transition TransitionAt(int index)
        {
            ref PackedTransition t = ref _transitions.Ref(index);
            return new Transition
            {
                Driver = t.Driver,
                Target = new SignalId(t.Target),
                ScheduledAt = t.ScheduledAt,
                DueAt = t.DueAt,
                Value = t.Width > 64 ? _wide[(int)t.A] : LogicVec.FromPlanes(t.Width, false, t.A, t.B),
                Outcome = t.Outcome,
                EndedAt = t.EndedAt,
            };
        }

        /// <summary>When the last of a signal's settled changes was (<see cref="SettledChanges"/>), found from the end without making the list; -1 for none.</summary>
        public long LastSettledChange(SignalId signal)
        {
            Buffer<PackedChange> all = _changes[signal.Index];
            int found = all.Count - 1;
            for (int i = found - 1; i >= 0; i--)
            {
                if (all.Ref(i).Time == all.Ref(i + 1).Time)
                    continue;   // not the last of its time
                if (!Same(signal.Index, all.Ref(i), all.Ref(found)))
                    break;
                found = i;   // the same value again: it had settled there already
            }

            return found < 0 ? -1 : all.Ref(found).Time;
        }

        /// <summary>When the last transition to arrive or be swallowed did; 0 for none.</summary>
        public long LastTransitionEnd()
        {
            long last = 0;
            for (int i = 0; i < _transitions.Count; i++)
            {
                ref PackedTransition t = ref _transitions.Ref(i);
                if (t.Outcome != TransitionOutcome.Pending)
                    last = Math.Max(last, t.EndedAt);
            }

            return last;
        }

        /// <summary>A transition's times and what became of it, without its value: what reading a run takes of each.</summary>
        public TransitionOutcome OutcomeOf(int index, out long scheduledAt, out long dueAt)
        {
            ref PackedTransition t = ref _transitions.Ref(index);
            scheduledAt = t.ScheduledAt;
            dueAt = t.DueAt;
            return t.Outcome;
        }

        /// <summary>When a transition was scheduled, for a search through them.</summary>
        public long ScheduledAt(int index) => _transitions.Ref(index).ScheduledAt;

        public IReadOnlyList<SimMessage> Messages => _messages;

        /// <summary>
        /// Everything kept so far -- value changes, transitions and messages together -- which
        /// <see cref="SimOptions.MaxRecorded"/> bounds.
        /// </summary>
        public long Recorded { get; private set; }

        /// <summary>
        /// About how many bytes <see cref="Recorded"/> holds: each record's own, and a value wider than 64 bits its words
        /// besides -- what <see cref="SimOptions.MaxRecorded"/> bounds too, at 80 bytes a record (the 16d sweep, engine-7: a
        /// change of a 65,536-bit vector holds some 16 KB, and counting it as one let wide values fill a tab).
        /// </summary>
        public long RecordedBytes { get; private set; }

        /// <summary>What a value holds beyond the record it is in: a wide one's words, both planes, in an array of its own.</summary>
        private static long WordsOf(LogicVec value) => value.Width > 64 ? 24 + 16L * ((value.Width + 63) / 64) : 0;

        // -----------------------------------------------------------------
        // Recording, for the simulator
        // -----------------------------------------------------------------

        internal void RecordChange(int signal, long time, int delta, LogicVec value)
        {
            if (value.Width <= 64)
            {
                RecordChange(signal, time, delta, value.LowA, value.LowB);
                return;
            }

            ref PackedChange change = ref _changes[signal].Next();
            change.Time = time;
            change.Delta = delta;
            change.A = (ulong)_wide.Count;
            change.B = 0;
            _wide.Add(value);
            Recorded++;
            RecordedBytes += 48 + WordsOf(value);
        }

        /// <summary>A change to a value of 64 bits or fewer, as its planes.</summary>
        internal void RecordChange(int signal, long time, int delta, ulong a, ulong b)
        {
            ref PackedChange change = ref _changes[signal].Next();
            change.Time = time;
            change.Delta = delta;
            change.A = a;
            change.B = b;
            Recorded++;
            RecordedBytes += 48;
        }

        internal int BeginTransition(int driver, int target, long scheduledAt, long dueAt, LogicVec value)
        {
            if (value.Width <= 64)
                return BeginTransition(driver, target, scheduledAt, dueAt, value.Width, value.LowA, value.LowB);

            _wide.Add(value);
            RecordedBytes += WordsOf(value);
            return BeginTransition(driver, target, scheduledAt, dueAt, value.Width, (ulong)(_wide.Count - 1), 0);
        }

        /// <summary>A transition to a value of 64 bits or fewer, as its planes.</summary>
        internal int BeginTransition(int driver, int target, long scheduledAt, long dueAt, int width, ulong a, ulong b)
        {
            Recorded++;
            RecordedBytes += 72;
            ref PackedTransition t = ref _transitions.Next();
            t.Driver = driver;
            t.Target = target;
            t.ScheduledAt = scheduledAt;
            t.DueAt = dueAt;
            t.EndedAt = 0;
            t.Width = width;
            t.A = a;
            t.B = b;
            t.Outcome = TransitionOutcome.Pending;
            return _transitions.Count - 1;
        }

        internal void EndTransition(int index, TransitionOutcome outcome, long at)
        {
            ref PackedTransition t = ref _transitions.Ref(index);
            t.Outcome = outcome;
            t.EndedAt = at;
        }

        internal void Message(long time, Severity severity, string text)
        {
            _messages.Add(new SimMessage(time, severity, text));
            Recorded++;
            RecordedBytes += 64 + 2L * (text?.Length ?? 0);
        }

        /// <summary>
        /// Every time the run was suspended by <c>$stop</c>, in order: where a waveform played through
        /// the run pauses again, as the run did.
        /// </summary>
        public IReadOnlyList<long> Suspensions => _suspensions;

        internal void Suspend(long time) => _suspensions.Add(time);
    }

    /// <summary>
    /// A list of structs that grows by doubling and hands out references, so a record is written, read and
    /// updated in place. List&lt;T&gt; cannot: its indexer returns a copy.
    /// </summary>
    internal sealed class Buffer<T>
    {
        private T[] _items;

        public Buffer(int capacity) => _items = new T[Math.Max(1, capacity)];

        public int Count { get; private set; }

        public ref T Ref(int index) => ref _items[index];

        /// <summary>One more, at the end, to be filled in where it is: what it held before is not cleared.</summary>
        public ref T Next()
        {
            if (Count == _items.Length)
                Array.Resize(ref _items, _items.Length * 2);

            return ref _items[Count++];
        }
    }
}
