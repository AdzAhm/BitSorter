using System;
using System.Collections.Generic;
using System.Globalization;
using BitSorter.Sim;
using BitSorter.SystemVerilog;

namespace BitSorter.ViewModel
{
    /// <summary>One instruction a pipelined processor fetched, and where it was in each cycle from then on.</summary>
    public sealed class PipelineInstruction
    {
        internal PipelineInstruction(uint address, uint? word, int first)
        {
            Address = address;
            Loaded = word.HasValue;
            Word = word ?? 0;
            First = first;
            Text = Loaded ? RiscVText.Of(Word, address) : "nothing loaded here";
        }

        /// <summary>The address it was fetched from, its word, and the instruction that is.</summary>
        public uint Address { get; }
        public uint Word { get; }
        public string Text { get; }

        /// <summary>
        /// Whether its address holds a word at all. A pipeline fetches on past a program's last jump before it knows better, where the
        /// memory was never written; those are dropped, and nothing is wrong.
        /// </summary>
        public bool Loaded { get; }

        /// <summary>The cycle it was fetched in.</summary>
        public int First { get; }

        /// <summary>Its stage in each cycle from <see cref="First"/>, 0 fetch to 4 write-back.</summary>
        public IReadOnlyList<int> Stages => StageList;
        internal readonly List<int> StageList = new List<int>(5);

        /// <summary>Whether it was thrown away in the last of those cycles, by a branch or a jump ahead of it.</summary>
        public bool Dropped { get; internal set; }

        /// <summary>The last cycle it was in a stage.</summary>
        public int Last => First + StageList.Count - 1;

        /// <summary>Its stage in <paramref name="cycle"/>, or -1.</summary>
        public int StageIn(int cycle) => cycle >= First && cycle <= Last ? StageList[cycle - First] : -1;

        /// <summary>The instruction and where it is, as a sentence names it: <c>blt at 014</c>.</summary>
        public string Name
        {
            get
            {
                if (!Loaded)
                    return "what was fetched at " + RiscVText.Address(Address);
                int space = Text.IndexOf(' ');
                return (space < 0 ? Text : Text.Substring(0, space)) + " at " + RiscVText.Address(Address);
            }
        }
    }

    /// <summary>One clock cycle of a pipelined processor: from a rising edge to the next.</summary>
    public sealed class PipelineCycle
    {
        internal PipelineCycle(long from, long to) { From = from; To = to; }

        /// <summary>When it began and when the next did, in the run's time.</summary>
        public long From { get; }
        public long To { get; }

        /// <summary>The instruction in each stage, by its place in <see cref="PipelineTrace.Instructions"/>; -1 for a bubble.</summary>
        public IReadOnlyList<int> Slots => SlotList;
        internal readonly int[] SlotList = { -1, -1, -1, -1, -1 };

        /// <summary>Decode waits this cycle, and fetch behind it.</summary>
        public bool Waits { get; internal set; }

        /// <summary>What was fetched behind the instruction in execute is dropped at the end of this cycle.</summary>
        public bool Drops { get; internal set; }

        /// <summary>The stage each of execute's two operands is forwarded from, 3 memory or 4 write-back; 0 for the register file.</summary>
        public int ForwardFirst { get; internal set; }
        public int ForwardSecond { get; internal set; }
    }

    /// <summary>
    /// Which instruction is in each stage of a five-stage RISC-V processor, cycle by cycle, read off a run: the diagram a textbook
    /// draws of a pipeline, for the student's own.
    /// </summary>
    /// <remarks>
    /// **Found by its signals' names** in one module: the clock, the PC, the word fetched, the word in decode, and what makes decode
    /// wait and drops what was fetched. Each may be named as the pipelined sample names it or with a stage's letter after it (<c>PCF</c>,
    /// <c>InstrD</c>, <c>StallD</c>, <c>FlushE</c>), whatever its capitals and underscores (<see cref="Names"/>).
    ///
    /// **Nothing is taken on trust.** An instruction is moved on by the wait and drop signals alone, and each cycle the word in decode,
    /// and the register that execute, memory and write-back are to write where those are found, must be that instruction's. The first
    /// that is not ends the trace, saying so (<see cref="Problem"/>), since a diagram of what the circuit does not do is worse than none.
    /// </remarks>
    public sealed class PipelineTrace
    {
        /// <summary>A stage's letter, in order, and its name.</summary>
        public static readonly IReadOnlyList<string> Letters = Array.AsReadOnly(new[] { "F", "D", "E", "M", "W" });
        public static readonly IReadOnlyList<string> Stages = Array.AsReadOnly(new[] { "fetch", "decode", "execute", "memory", "write-back" });

        // In small letters without underscores. The first of a list that the module has is the one.
        private static readonly string[] ClockNames = { "clk", "clock" }, ResetNames = { "rst", "reset" }, ResetLowNames = { "rstn", "resetn", "nrst", "nreset" },
            PcNames = { "pc", "pcf", "ifpc", "pcif" }, FetchedNames = { "instr", "instrf", "ifinstr", "instrif", "instruction", "instructionf" },
            DecodingNames = { "idinstr", "instrd", "instrid", "ifidinstr", "instructiond" }, WaitNames = { "stall", "stalld", "stallid", "idstall" },
            DropDecodeNames = { "redirect", "flushd", "flushid", "ifidflush", "flush" }, DropExecuteNames = { "flushe", "flushex", "idexflush" },
            ForwardFirstNames = { "forwarda", "forwardae" }, ForwardSecondNames = { "forwardb", "forwardbe" };

        private static readonly string[][] WrittenNames =
            { null, null, new[] { "exrd", "rde" }, new[] { "memrd", "rdm" }, new[] { "wbrd", "rdw" } };

        private readonly WorkbenchModel _model;
        private readonly Design _design;
        private readonly History _history;
        private readonly SignalId _clock, _pc, _fetched, _decoding, _wait, _dropDecode;
        private readonly SignalId? _reset, _dropExecute, _forwardFirst, _forwardSecond;
        private readonly bool _resetLow;
        private readonly SignalId?[] _written = new SignalId?[5];
        private readonly List<PipelineInstruction> _instructions = new List<PipelineInstruction>();
        private readonly List<PipelineCycle> _cycles = new List<PipelineCycle>();

        private int _change;             // the clock's next change to read
        private long _began = -1;        // the cycle under way's rising edge
        private bool _reading;           // whether a cycle past reset has been read
        private bool _last;              // whether the run's last, unfinished cycle has been

        /// <summary>The instructions in the order they were fetched.</summary>
        public IReadOnlyList<PipelineInstruction> Instructions => _instructions;

        /// <summary>The cycles from the first out of reset.</summary>
        public IReadOnlyList<PipelineCycle> Cycles => _cycles;

        /// <summary>Why the trace stops where it does, when the run stopped doing what it says; null while it follows.</summary>
        public string Problem { get; private set; }

        /// <summary>Whether every cycle of the run as far as it goes has been read.</summary>
        public bool Done => Problem != null || _last;

        /// <summary>How many instructions have left write-back or are in it, how many cycles decode waited, and how many instructions were dropped.</summary>
        public int Finished { get; private set; }
        public int Waited { get; private set; }
        public int Dropped { get; private set; }

        private PipelineTrace(WorkbenchModel model, Dictionary<string, int> signals, Dictionary<string, int> below)
        {
            _model = model;
            _design = model.Session.Design;
            _history = model.Session.History;
            SignalId Need(string[] names) => Find(signals, names).Value;
            _clock = Need(ClockNames);
            _pc = Need(PcNames);
            _fetched = Need(FetchedNames);
            _decoding = Need(DecodingNames);
            _wait = Need(WaitNames);
            _dropDecode = Need(DropDecodeNames);
            _dropExecute = Find(signals, DropExecuteNames);
            _reset = Find(signals, ResetNames);
            if (_reset == null)
            {
                _reset = Find(signals, ResetLowNames);
                _resetLow = _reset != null;
            }
            for (int stage = 2; stage < 5; stage++)
                _written[stage] = Find(signals, WrittenNames[stage], 5);
            _forwardFirst = Find(below, ForwardFirstNames, 2);
            _forwardSecond = Find(below, ForwardSecondNames, 2);
        }

        /// <summary>
        /// The pipeline in <paramref name="model"/>'s design, nothing read yet; null when no module of it has the signals one is
        /// told by, which is most circuits.
        /// </summary>
        public static PipelineTrace Find(WorkbenchModel model) => model?.Signals.Root == null ? null : Find(model, model.Signals.Root);

        private static PipelineTrace Find(WorkbenchModel model, ScopeNode scope)
        {
            if (scope.InCell)
                return null;
            var signals = new Dictionary<string, int>();
            foreach (int signal in scope.Signals)
                Name(model, signal, signals);
            bool Has(string[] names, int width) =>
                Array.Exists(names, n => signals.TryGetValue(n, out int s) && model.Session.Design.Signals[s].Width == width);
            if (Has(ClockNames, 1) && Has(PcNames, 32) && Has(FetchedNames, 32) && Has(DecodingNames, 32) && Has(WaitNames, 1) && Has(DropDecodeNames, 1))
            {
                // What execute forwards is worked out in a block of its own, a level or two down.
                var below = new Dictionary<string, int>();
                Below(model, scope, below, 3);
                return new PipelineTrace(model, signals, below);
            }
            foreach (ScopeNode child in scope.Children)
                if (Find(model, child) is PipelineTrace found)
                    return found;
            return null;
        }

        private static void Below(WorkbenchModel model, ScopeNode scope, Dictionary<string, int> into, int levels)
        {
            foreach (int signal in scope.Signals)
                Name(model, signal, into);
            if (levels == 0)
                return;
            foreach (ScopeNode child in scope.Children)
                if (!child.InCell)
                    Below(model, child, into, levels - 1);
        }

        private static void Name(WorkbenchModel model, int signal, Dictionary<string, int> into)
        {
            string key = model.Session.Design.Signals[signal].Name;
            string name = key.Substring(key.LastIndexOf('.') + 1).Replace("_", "").ToLowerInvariant();
            if (!into.ContainsKey(name))
                into[name] = signal;
        }

        private SignalId? Find(Dictionary<string, int> signals, string[] names, int width = 0)
        {
            foreach (string name in names)
                if (signals.TryGetValue(name, out int signal) && (width == 0 || _design.Signals[signal].Width == width))
                    return _design.SignalAt(signal);
            return null;
        }

        /// <summary>Reads on, at most <paramref name="most"/> cycles, as far as the run has got; whether any was read.</summary>
        public bool Read(int most)
        {
            int had = _cycles.Count;
            bool any = false;
            while (most > 0 && !Done)
            {
                int changes = _history.ChangeCount(_clock);
                if (_change < changes)
                {
                    ValueChange change = _history.Change(_clock, _change++);
                    if (change.Time == 0 || !IsOne(change.Value) || change.Time > _model.End)
                        continue;
                    if (_began >= 0)
                        Cycle(_began, change.Time);
                    _began = change.Time;
                    any = true;
                    most--;
                    continue;
                }
                if (!_model.Complete)
                    break;
                // The run ends inside a cycle, usually: what that one shows is as real as any.
                if (_began >= 0 && _model.End > _began)
                    Cycle(_began, _model.End + 1);
                _last = true;
                any = true;
            }
            return any || _cycles.Count != had;
        }

        private static bool IsOne(LogicVec value) => value.TryGetUInt64(out ulong bits) && bits == 1;

        private bool On(SignalId? signal, long at) => signal is SignalId s && IsOne(_history.ValueAt(s, at));

        private void Cycle(long from, long to)
        {
            // What the registers take at the edge that ends a cycle is what stood just before it.
            long at = to - 1;
            bool reset = _reset is SignalId r && (!_history.ValueAt(r, at).TryGetUInt64(out ulong held) || held == (_resetLow ? 0UL : 1UL));
            if (reset || !_history.ValueAt(_pc, at).TryGetUInt64(out ulong pc))
            {
                if (_reading && !reset)
                    Problem = $"In cycle {Number(_cycles.Count + 1)} the PC is not known, so the diagram stops there.";
                _reading &= !reset;
                return;
            }

            uint? word = _history.ValueAt(_fetched, at).TryGetUInt64(out ulong bits) ? (uint)bits : (uint?)null;
            PipelineCycle last = _reading ? _cycles[_cycles.Count - 1] : null;
            var cycle = new PipelineCycle(from, to);
            int number = _cycles.Count;
            if (last != null)
            {
                cycle.SlotList[4] = last.SlotList[3];
                cycle.SlotList[3] = last.SlotList[2];
                cycle.SlotList[2] = last.Waits || _loseDecode ? -1 : last.SlotList[1];
                cycle.SlotList[1] = last.Drops ? -1 : last.Waits ? last.SlotList[1] : last.SlotList[0];
                cycle.SlotList[0] = last.Waits && !last.Drops ? last.SlotList[0] : -1;
            }
            if (cycle.SlotList[0] < 0)
            {
                cycle.SlotList[0] = _instructions.Count;
                _instructions.Add(new PipelineInstruction((uint)pc, word, number));
            }

            if (Contradicted(cycle, (uint)pc, word, at) is int stage)
            {
                if (_instructions[_instructions.Count - 1].StageList.Count == 0)
                    _instructions.RemoveAt(_instructions.Count - 1);
                Problem = $"In cycle {Number(number + 1)} the circuit's {Stages[stage]} stage does not hold what its wait and drop signals say it should, so the diagram stops there.";
                return;
            }

            _reading = true;
            for (int s = 0; s < 5; s++)
                if (cycle.SlotList[s] >= 0)
                    _instructions[cycle.SlotList[s]].StageList.Add(s);
            if (cycle.SlotList[4] >= 0)
                Finished++;

            cycle.Drops = On(_dropDecode, at);
            cycle.Waits = On(_wait, at) && !cycle.Drops;
            _loseDecode = _dropExecute == null ? cycle.Drops : On(_dropExecute, at) && !cycle.Waits;
            if (cycle.Waits)
                Waited++;
            if (cycle.Drops)
                Drop(cycle.SlotList[0]);
            if (_loseDecode)
                Drop(cycle.SlotList[1]);
            cycle.ForwardFirst = Forwarded(cycle, _forwardFirst, at, RiscVText.First);
            cycle.ForwardSecond = Forwarded(cycle, _forwardSecond, at, RiscVText.Second);
            _cycles.Add(cycle);
        }

        private bool _loseDecode;   // whether the cycle read last drops what is in decode as well as what is in fetch

        private void Drop(int instruction)
        {
            if (instruction < 0)
                return;
            _instructions[instruction].Dropped = true;
            Dropped++;
        }

        /// <summary>The first stage whose signals are not its instruction's, or null when all are.</summary>
        private int? Contradicted(PipelineCycle cycle, uint pc, uint? word, long at)
        {
            PipelineInstruction fetched = _instructions[cycle.SlotList[0]];
            if (fetched.Address != pc || fetched.Loaded != word.HasValue || fetched.Word != (word ?? 0))
                return 0;
            bool known = _history.ValueAt(_decoding, at).TryGetUInt64(out ulong decoding);
            int inDecode = cycle.SlotList[1];
            if (inDecode >= 0 ? _instructions[inDecode].Loaded != known || known && _instructions[inDecode].Word != decoding
                    : !known || decoding != 0 && decoding != 0x13)
                return 1;
            for (int stage = 2; stage < 5; stage++)
            {
                int slot = cycle.SlotList[stage];
                if (slot < 0 || !(_written[stage] is SignalId written))
                    continue;
                int rd = RiscVText.Written(_instructions[slot].Word);
                if (rd != 0 && (!_history.ValueAt(written, at).TryGetUInt64(out ulong has) || (int)has != rd))
                    return stage;
            }
            return null;
        }

        /// <summary>
        /// The stage an operand comes from: 2 on the choice is memory's result and 1 write-back's, the textbook's coding, and only
        /// where that instruction does write the register this one reads.
        /// </summary>
        private int Forwarded(PipelineCycle cycle, SignalId? choice, long at, Func<uint, int> reads)
        {
            if (cycle.SlotList[2] < 0 || !(choice is SignalId c) || !_history.ValueAt(c, at).TryGetUInt64(out ulong from) || from < 1 || from > 2)
                return 0;
            int stage = from == 2 ? 3 : 4, source = cycle.SlotList[stage], register = reads(_instructions[cycle.SlotList[2]].Word);
            return source >= 0 && register != 0 && RiscVText.Written(_instructions[source].Word) == register ? stage : 0;
        }

        /// <summary>The cycle the moment <paramref name="time"/> is in, or the nearest there is; -1 with none read.</summary>
        public int CycleAt(double time)
        {
            int low = 0, high = _cycles.Count - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (_cycles[mid].From <= time)
                    low = mid;
                else
                    high = mid - 1;
            }
            return high < 0 ? -1 : low;
        }

        /// <summary>The oldest instruction in a stage in <paramref name="cycle"/>.</summary>
        public int OldestIn(int cycle)
        {
            IReadOnlyList<int> slots = _cycles[cycle].Slots;
            for (int stage = 4; stage > 0; stage--)
                if (slots[stage] >= 0)
                    return slots[stage];
            return slots[0];
        }

        /// <summary>What is worth saying of a cycle: what waits and for what, what is dropped and by what, and what execute is handed early.</summary>
        public string Say(int cycle)
        {
            if (cycle < 0 || cycle >= _cycles.Count)
                return "";
            PipelineCycle c = _cycles[cycle];
            PipelineInstruction In(int stage) => c.Slots[stage] < 0 ? null : _instructions[c.Slots[stage]];
            string says = "Cycle " + Number(cycle + 1) + ": ";
            PipelineInstruction decoding = In(1), executing = In(2);
            var parts = new List<string>();
            if (c.Waits && decoding != null)
            {
                int loaded = executing == null ? 0 : RiscVText.Written(executing.Word);
                bool load = loaded != 0 && (executing.Word & 127) == 0x03
                    && (RiscVText.First(decoding.Word) == loaded || RiscVText.Second(decoding.Word) == loaded);
                parts.Add(load ? $"{decoding.Name} waits in decode for {RiscVText.Register(loaded)}, which {executing.Name} has not read from memory yet"
                    : $"{decoding.Name} waits in decode");
            }
            if (c.Drops)
                parts.Add(executing == null ? "what was just fetched is dropped" : $"{executing.Name} goes to {(cycle + 1 < _cycles.Count ? RiscVText.Address(_instructions[_cycles[cycle + 1].Slots[0]].Address) : "another address")}, so what was fetched behind it is dropped");
            if (executing != null)
                foreach ((int from, int register) in new[] { (c.ForwardFirst, RiscVText.First(executing.Word)), (c.ForwardSecond, RiscVText.Second(executing.Word)) })
                {
                    string handed = from == 0 ? null : $"{executing.Name} is handed {RiscVText.Register(register)} early, from {In(from).Name} in {Stages[from]}";
                    if (handed != null && !parts.Contains(handed))
                        parts.Add(handed);
                }
            return says + (parts.Count == 0 ? "nothing waits, and nothing is dropped." : string.Join("; ", parts) + ".");
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
