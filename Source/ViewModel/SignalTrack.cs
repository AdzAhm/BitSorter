using System;
using System.Collections.Generic;
using BitSorter.Sim;
using BitSorter.SystemVerilog;

namespace BitSorter.ViewModel
{
    /// <summary>
    /// One signal's settled changes -- the last of each time step, repeats dropped, what a waveform
    /// shows -- grown as the run grows, each with its text once that is asked for.
    /// </summary>
    /// <remarks>
    /// <see cref="History.SettledChanges"/> answers the same question for a finished run, but builds a
    /// new list every call. A run made in slices is read again after every slice, so this keeps what it
    /// has worked out and reads only what the history recorded since.
    ///
    /// **Growing is exact, not approximate**, because of where a run can pause: a budget only stops
    /// <see cref="Simulator.RunTo"/> between time steps, so whenever <see cref="Grow"/> runs, the step
    /// of the last change recorded is finished, and that change is the last of its time. The rule is
    /// <see cref="History.SettledChanges"/>' own, applied a piece at a time; a test grows a track after
    /// every slice, at slices of one event and up, and holds it to the one-shot list.
    ///
    /// **The one step that can go on is the one a <c>$stop</c> suspended** (Part 9b-3): running on carries
    /// it on at the same time, so a change can come at the time of the last one read. It then replaces
    /// what the step had settled on, as the one-shot list would have it.
    ///
    /// **It keeps where each settled change is in the history, not a copy**, and writes a value out only when something
    /// shows it: a run of 100,000 cycles has over a million, and a screen shows a few hundred.
    /// </remarks>
    public sealed class SignalTrack
    {
        private readonly History _history;
        private readonly SignalId _signal;
        private readonly Func<LogicVec, string> _text;

        /// <summary>The settled changes, each by its place among the signal's changes.</summary>
        private int[] _settled = new int[4];
        private int _count;

        /// <summary>Their texts, null where none has been asked for.</summary>
        private string[] _texts = Array.Empty<string>();

        /// <summary>How many raw changes have been read.</summary>
        private int _read;

        public SignalTrack(History history, SignalId signal, Func<LogicVec, string> text)
        {
            _history = history ?? throw new ArgumentNullException(nameof(history));
            _signal = signal;
            _text = text ?? throw new ArgumentNullException(nameof(text));
        }

        /// <summary>How many settled changes it has, its starting value included.</summary>
        public int Count => _count;

        public ValueChange this[int index] => _history.Change(_signal, At(index));

        /// <summary>When a settled change was.</summary>
        public long TimeOf(int index) => _history.ChangeTime(_signal, At(index));

        private int At(int index) => index < _count ? _settled[index] : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>A settled change's value as the workbench writes it.</summary>
        public string Text(int index)
        {
            int at = At(index);
            if (index >= _texts.Length)
                Array.Resize(ref _texts, _settled.Length);
            return _texts[index] ?? (_texts[index] = _text(_history.Change(_signal, at).Value));
        }

        /// <summary>
        /// The first place the last <see cref="Grow"/> gave another change than it had -- a step a <c>$stop</c> suspended,
        /// carried on -- or -1 when it only added: what a text kept by a change's place (<see cref="TextCache"/>) has to be
        /// made again from (the 16d sweep).
        /// </summary>
        public int RewroteFrom { get; private set; } = -1;

        /// <summary>
        /// Takes in whatever the history recorded since the last call. Only between slices of a run:
        /// see the remarks. Nothing after <paramref name="upTo"/> is taken in: a run made already is read a stretch at a time.
        /// True when the settled changes are different.
        /// </summary>
        public bool Grow(long upTo = long.MaxValue)
        {
            RewroteFrom = -1;
            int count = _history.ChangeCount(_signal);
            if (count == _read)
                return false;

            bool changed = false;

            int i = _read;
            for (; i < count; i++)
            {
                long time = _history.ChangeTime(_signal, i);
                if (time > upTo)
                    break;

                // The last of its time: the next change is at a later time, or there is none yet --
                // and none can come at this time any more, since its step is finished.
                bool lastOfItsTime = i == count - 1 || _history.ChangeTime(_signal, i + 1) != time;
                if (!lastOfItsTime)
                    continue;

                // A step a $stop suspended, carried on: what it settles on now replaces what it had.
                int last = _count - 1;
                if (last >= 0 && TimeOf(last) == time)
                {
                    _count = last;
                    if (last < _texts.Length)
                        _texts[last] = null;
                    changed = true;
                    if (RewroteFrom < 0 || last < RewroteFrom)
                        RewroteFrom = last;
                }

                if (_count > 0 && _history.SameValue(_signal, _settled[_count - 1], i))
                    continue;

                if (_count == _settled.Length)
                    Array.Resize(ref _settled, _count * 2);
                _settled[_count++] = i;
                changed = true;
            }

            _read = i;
            return changed;
        }

        /// <summary>
        /// The settled change in force at <paramref name="time"/>: the last at or before its whole time
        /// step, so a moment part-way through a step reads the value the step settled on.
        /// </summary>
        public int IndexAt(double time)
        {
            long step = (long)Math.Floor(time + 1e-9);
            int low = 0, high = _count - 1, found = 0;

            while (low <= high)
            {
                int mid = (low + high) >> 1;
                if (TimeOf(mid) <= step) { found = mid; low = mid + 1; }
                else high = mid - 1;
            }

            return found;
        }

        /// <summary>The last settled change at or before <paramref name="time"/> exactly, or -1: where a gate's flash starts from.</summary>
        public int LastAtOrBefore(double time)
        {
            int low = 0, high = _count - 1, found = -1;

            while (low <= high)
            {
                int mid = (low + high) >> 1;
                if (TimeOf(mid) <= time) { found = mid; low = mid + 1; }
                else high = mid - 1;
            }

            return found;
        }

        /// <summary>The first settled change after <paramref name="time"/>, if there is one yet: the next edge.</summary>
        public long? NextEdgeAfter(long time)
        {
            int i = LastAtOrBefore(time) + 1;
            return i < _count ? TimeOf(i) : (long?)null;
        }

        /// <summary>The last settled change before <paramref name="time"/>, at a time after 0: the previous edge.</summary>
        public long? LastEdgeBefore(long time)
        {
            int i = LastAtOrBefore(time - 1);
            return i >= 1 ? TimeOf(i) : (long?)null;
        }
    }
}
