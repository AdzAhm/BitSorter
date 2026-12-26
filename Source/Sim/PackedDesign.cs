using System;
using System.Collections.Generic;
using BitSorter.SystemVerilog;

namespace BitSorter.Sim
{
    /// <summary>A piece of what an assignment writes (<see cref="LPiece"/>), its place worked out by steps.</summary>
    internal struct PackedPiece
    {
        public int Signal, Lowest, Width, Depth;
        public bool HasOffset, HasWord;
        public PackedExpr Offset, Word;
    }

    /// <summary>One expression of an event control (<see cref="EventItem"/>).</summary>
    internal struct PackedItem
    {
        public PackedExpr Value;
        public EdgeKind Edge;
        public bool HearsEachUpdate;
        public int Signal;
    }

    /// <summary>What an <see cref="Instruction"/> works out, as steps.</summary>
    internal struct PackedInstruction
    {
        /// <summary>
        /// Whether all it works out is steps and all it writes is packed. One that is not runs as it always did, on
        /// <see cref="LogicVec"/>s: a function's call, a value over 64 bits, a string's tasks.
        /// </summary>
        public bool Fast;

        public PackedExpr Value, Other;
        public PackedPiece[] Target;
        public PackedItem[] Items;
    }

    /// <summary>A place in a process that waits on a signal.</summary>
    internal readonly struct Waiter
    {
        public Waiter(int process, int pc)
        {
            Process = process;
            Pc = pc;
        }

        public readonly int Process;
        public readonly int Pc;
    }

    /// <summary>
    /// What every run of a design needs and none changes: who drives, reads and waits on each signal, and its expressions as
    /// steps (<see cref="PackedCode"/>). Worked out for the first run and kept with the design, since a truth table, a state
    /// diagram and a measured delay each run one design many times.
    /// </summary>
    internal sealed class PackedDesign
    {
        /// <summary>
        /// Per signal: whether a run keeps its value as two words. Up to 64 bits, and not a function's own signal, which its
        /// statements write straight into the array of <see cref="LogicVec"/>s they are given.
        /// </summary>
        public readonly bool[] Packed;

        public readonly PackedCode Code;
        public readonly PackedExpr[] Drivers;
        public readonly PackedInstruction[][] Processes;

        public readonly int[][] DriversOf;
        public readonly int[][] Fanout;
        public readonly Waiter[][] WaitersOf;

        /// <summary>Per signal: whether a driver drives only some of its bits.</summary>
        public readonly bool[] Sliced;

        /// <summary>
        /// Per signal: sliced, no two of its drivers on one bit -- so each driver's change is put in its own place,
        /// and the others are not asked again. A 64-bit sum a gate a bit asked all 64 at each bit's change.
        /// </summary>
        public readonly bool[] Apart;

        public static PackedDesign Of(Design design) => design.Packed ?? (design.Packed = new PackedDesign(design));

        private PackedDesign(Design design)
        {
            int signals = design.Signals.Count;
            Packed = new bool[signals];
            for (int s = 0; s < signals; s++)
                Packed[s] = design.Signals[s].Width <= 64;
            foreach (FunctionInfo function in FunctionsOf(design))
                foreach (int s in function.Locals)
                    Packed[s] = false;

            var driversOf = new List<int>[signals];
            var fanout = new List<int>[signals];
            var waiters = new List<Waiter>[signals];
            for (int s = 0; s < signals; s++)
            {
                driversOf[s] = new List<int>();
                fanout[s] = new List<int>();
                waiters[s] = new List<Waiter>();
            }

            Code = new PackedCode(design, Packed);
            Drivers = new PackedExpr[design.Drivers.Count];
            var reads = new HashSet<int>();
            for (int d = 0; d < Drivers.Length; d++)
            {
                DriverInfo driver = design.Drivers[d];
                driversOf[driver.Target.Index].Add(d);
                reads.Clear();
                driver.CollectReads(reads);
                foreach (int s in reads)
                    fanout[s].Add(d);
                Drivers[d] = Code.Make(driver);
            }

            Processes = new PackedInstruction[design.Processes.Count][];
            for (int p = 0; p < Processes.Length; p++)
            {
                ProcessInfo process = design.Processes[p];
                Processes[p] = new PackedInstruction[process.Code.Length];
                for (int pc = 0; pc < process.Code.Length; pc++)
                {
                    reads.Clear();
                    process.CollectWaitReads(pc, reads);
                    foreach (int s in reads)
                        waiters[s].Add(new Waiter(p, pc));
                    Processes[p][pc] = Make(design, process.Code[pc]);
                }
            }

            Code.Seal();
            for (int d = 0; d < Drivers.Length; d++)
                Code.Place(ref Drivers[d]);
            foreach (PackedInstruction[] code in Processes)
                for (int pc = 0; pc < code.Length; pc++)
                    Place(ref code[pc]);

            DriversOf = Array.ConvertAll(driversOf, l => l.ToArray());
            Fanout = Array.ConvertAll(fanout, l => l.ToArray());
            WaitersOf = Array.ConvertAll(waiters, l => l.ToArray());

            Sliced = new bool[signals];
            Apart = new bool[signals];
            for (int s = 0; s < signals; s++)
            {
                foreach (int d in DriversOf[s])
                    Sliced[s] |= design.Drivers[d].TargetLowest != 0 || design.Drivers[d].TargetWidth != design.Signals[s].Width;

                bool apart = true;
                ulong[] driven = null;
                foreach (int d in DriversOf[s])
                {
                    if (!Sliced[s])
                        break;
                    DriverInfo driver = design.Drivers[d];
                    driven ??= new ulong[(design.Signals[s].Width + 63) >> 6];
                    for (int bit = driver.TargetLowest; bit < driver.TargetLowest + driver.TargetWidth; bit++)
                    {
                        apart &= (driven[bit >> 6] >> (bit & 63) & 1) == 0;
                        driven[bit >> 6] |= 1UL << (bit & 63);
                    }
                }
                Apart[s] = Sliced[s] && apart;
            }
        }

        private PackedInstruction Make(Design design, in Instruction ins)
        {
            var made = new PackedInstruction();
            switch (ins.Op)
            {
                case OpCode.Assign:
                case OpCode.AssignLater:
                    made.Value = Code.Make(ins.Value);
                    made.Other = Code.Make(ins.Other);
                    made.Fast = made.Value.Made && (ins.Other == null || made.Other.Made) && MakeTarget(ins, out made.Target);
                    break;

                case OpCode.JumpUnless:
                case OpCode.JumpIf:
                case OpCode.Delay:
                case OpCode.WaitUntil:
                    made.Value = Code.Make(ins.Value);
                    made.Fast = made.Value.Made;
                    break;

                case OpCode.JumpIfMatch:
                    made.Value = Code.Make(ins.Value);
                    made.Other = Code.Make(ins.Other);
                    made.Fast = made.Value.Made && made.Other.Made;
                    break;

                case OpCode.WaitEvent:
                    made.Fast = true;
                    made.Items = new PackedItem[ins.Wait.Items.Length];
                    for (int i = 0; i < made.Items.Length; i++)
                    {
                        EventItem item = ins.Wait.Items[i];
                        made.Items[i] = new PackedItem
                        {
                            Value = Code.Make(item.Value), Edge = item.Edge, Signal = item.Signal, HearsEachUpdate = item.HearsEachUpdate(design.Signals),
                        };
                        made.Fast &= made.Items[i].Value.Made;
                    }
                    break;
            }

            return made;
        }

        private bool MakeTarget(in Instruction ins, out PackedPiece[] target)
        {
            target = null;
            if (ins.TargetWidth > 64)
                return false;

            var made = new PackedPiece[ins.Target.Length];
            for (int i = 0; i < made.Length; i++)
            {
                LPiece piece = ins.Target[i];
                made[i] = new PackedPiece
                {
                    Signal = piece.Signal, Lowest = piece.Lowest, Width = piece.Width, Depth = piece.Depth,
                    HasOffset = piece.Offset != null, HasWord = piece.Word != null, Offset = Code.Make(piece.Offset), Word = Code.Make(piece.Word),
                };
                if (piece.Offset != null && !made[i].Offset.Made || piece.Word != null && !made[i].Word.Made)
                    return false;
                for (int word = 0; word < (piece.Word == null ? 1 : piece.Depth); word++)
                    if (!Packed[piece.Signal + word])
                        return false;
            }

            target = made;
            return true;
        }

        private void Place(ref PackedInstruction ins)
        {
            Code.Place(ref ins.Value);
            Code.Place(ref ins.Other);
            for (int i = 0; ins.Target != null && i < ins.Target.Length; i++)
            {
                Code.Place(ref ins.Target[i].Offset);
                Code.Place(ref ins.Target[i].Word);
            }
            for (int i = 0; ins.Items != null && i < ins.Items.Length; i++)
                Code.Place(ref ins.Items[i].Value);
        }

        /// <summary>Every function the design calls anywhere, and those they call in turn.</summary>
        private static HashSet<FunctionInfo> FunctionsOf(Design design)
        {
            var calls = new List<FunctionInfo>();
            void Of(Expr e) => e?.CollectCalls(calls);

            void OfCode(Instruction[] code)
            {
                foreach (Instruction ins in code)
                {
                    Of(ins.Value);
                    Of(ins.Other);
                    foreach (LPiece piece in ins.Target ?? Array.Empty<LPiece>())
                    {
                        Of(piece.Offset);
                        Of(piece.Word);
                    }
                    if (ins.Wait != null)
                        foreach (EventItem item in ins.Wait.Items)
                            Of(item.Value);
                    if (ins.Print != null)
                    {
                        Of(ins.Print.Destination);
                        foreach (PrintSegment segment in ins.Print.Segments ?? Array.Empty<PrintSegment>())
                            Of(segment.Argument);
                    }
                    if (ins.Memory != null)
                    {
                        Of(ins.Memory.Start);
                        Of(ins.Memory.End);
                    }
                    if (ins.Call != null)
                    {
                        foreach (Expr e in ins.Call.Inputs)
                            Of(e);
                        foreach (Expr e in ins.Call.OutValues)
                            Of(e);
                        foreach (LPiece[] target in ins.Call.OutTargets)
                            foreach (LPiece piece in target)
                            {
                                Of(piece.Offset);
                                Of(piece.Word);
                            }
                    }
                }
            }

            foreach (DriverInfo driver in design.Drivers)
            {
                if (driver is AssignDriver assign)
                    Of(assign.Value);
                else if (driver is GateDriver gate)
                    for (int i = 0; i < gate.InputCount; i++)
                        Of(gate.Input(i));
            }
            foreach (ProcessInfo process in design.Processes)
                OfCode(process.Code);

            var functions = new HashSet<FunctionInfo>();
            for (int i = 0; i < calls.Count; i++)   // it grows as each one's own calls are added
                if (functions.Add(calls[i]))
                    OfCode(calls[i].Code);
            return functions;
        }
    }
}
