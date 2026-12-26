using System;
using System.Collections.Generic;
using BitSorter.SystemVerilog;

namespace BitSorter.Sim
{
    /// <summary>A value of up to 64 bits as two words, <see cref="LogicVec"/>'s planes: 0 is (0, 0), 1 is (1, 0), z is (0, 1), x is (1, 1).</summary>
    internal struct Planes
    {
        public ulong A, B;
    }

    /// <summary>What one step of a <see cref="PackedCode"/> does.</summary>
    internal enum PackedOp : byte
    {
        And, Or, Xor, Xnor, Not, Buffer,
        Add, Subtract, Multiply, Divide, DivideSigned, Modulo, ModuloSigned, Negate,
        Less, LessSigned, LessOrEqual, LessOrEqualSigned,
        Equal, NotEqual, CaseEqual, CaseNotEqual, WildcardEqual, WildcardNotEqual,
        LogicalAnd, LogicalOr, LogicalNot,
        ReduceAnd, ReduceOr, ReduceXor, ReduceNand, ReduceNor, ReduceXnor,
        CountOnes, OneHot, OneHot0, IsUnknown,
        ShiftLeft, ShiftRight, ShiftRightSigned,
        Concat, Replicate, Slice, SliceWide, SignExtend, TwoState,
        Bit, Part, Word, Select, TriState,
    }

    internal struct PackedStep
    {
        public PackedOp Op;

        /// <summary>Whether an index is read as signed, for a bit, a part or a word; what a tri-state gate inverts.</summary>
        public bool Signed, Invert;

        /// <summary>The slots of the result and its operands.</summary>
        public int To, X, Y, Z;

        /// <summary>A width, a shift or a count, as the step takes one.</summary>
        public int N, M;

        /// <summary>The result's bits.</summary>
        public ulong Mask;
    }

    /// <summary>An expression made into steps: which of them, and the slot its value is in once they have run.</summary>
    internal struct PackedExpr
    {
        public int From, To, Slot, Width;
        public bool Signed;

        /// <summary>Whether the expression could be made into steps; one that could not is evaluated as a tree.</summary>
        public bool Made;
    }

    /// <summary>
    /// Expressions over values of up to 64 bits as one flat list of steps over one array of slots -- the signals' values, then
    /// the constants, then room for what is worked out on the way -- in place of a walk over a tree of nodes that hands a
    /// <see cref="LogicVec"/> up from each. A read of a signal takes no step at all, and nor does widening with 0s or
    /// a change of signedness, since a value's bits above its width are 0.
    /// </summary>
    /// <remarks>
    /// **The tree says what an expression means; this only runs it.** Each node of <see cref="Expr"/> that can lowers itself
    /// (<see cref="Expr.Lower"/>), step for step the <see cref="LogicVec"/> operator it applies, and an expression with
    /// a node that cannot -- a function's call, a real, a string, a value over 64 bits -- stays a tree, whole, evaluated
    /// as it always was. `Tools/ci/Sim.Tests` holds the two to one answer.
    /// </remarks>
    internal sealed class PackedCode
    {
        private readonly Design _design;
        private readonly bool[] _packed;
        private readonly List<PackedStep> _made = new List<PackedStep>();
        private readonly List<Planes> _constants = new List<Planes>();
        private readonly Dictionary<(ulong, ulong), int> _constantAt = new Dictionary<(ulong, ulong), int>();
        private int _temporaries, _most;

        private PackedStep[] _steps;

        private Planes[] _slots;

        public PackedCode(Design design, bool[] packed)
        {
            _design = design;
            _packed = packed;
        }

        /// <summary>A run's own slots, the constants in place: a signal's value is at its index.</summary>
        public Planes[] NewSlots() => (Planes[])_slots.Clone();

        /// <summary>An operand while an expression is being lowered: a temporary's slot is below 0 until <see cref="Seal"/> knows where they go.</summary>
        internal readonly struct Operand
        {
            public readonly int Slot, Width;
            public readonly bool Signed;

            public Operand(int slot, int width, bool signed)
            {
                Slot = slot;
                Width = width;
                Signed = signed;
            }
        }

        // -----------------------------------------------------------------
        // Making
        // -----------------------------------------------------------------

        private const int DeepestTree = 400;

        public PackedExpr Make(Expr e)
        {
            var made = new PackedExpr { From = _made.Count };
            _temporaries = 0;
            if (e == null || e.Width > 64 || e.Height > DeepestTree || !e.Lower(this, out Operand value))
            {
                _made.RemoveRange(made.From, _made.Count - made.From);
                made.To = made.From;
                return made;
            }

            return Made(made, value);
        }

        public PackedExpr Make(DriverInfo driver)
        {
            if (driver is AssignDriver assign)
                return Make(assign.Value);

            var made = new PackedExpr { From = _made.Count, To = _made.Count };
            _temporaries = 0;
            if (!(driver is GateDriver gate) || !Lower(gate, out Operand value))
            {
                _made.RemoveRange(made.From, _made.Count - made.From);
                return made;
            }

            return Made(made, value);
        }

        private PackedExpr Made(PackedExpr made, Operand value)
        {
            made.To = _made.Count;
            made.Slot = value.Slot;
            made.Width = value.Width;
            made.Signed = value.Signed;
            made.Made = true;
            return made;
        }

        private bool Lower(GateDriver gate, out Operand value)
        {
            value = default;
            var inputs = new Operand[gate.InputCount];
            for (int i = 0; i < inputs.Length; i++)
                if (!gate.Input(i).Lower(this, out inputs[i]))
                    return false;

            switch (gate.Kind)
            {
                case GateKind.Buf: value = Step(PackedOp.Buffer, 1, false, inputs[0]); return true;
                case GateKind.Not: value = Step(PackedOp.Not, 1, false, inputs[0]); return true;
                case GateKind.Bufif1: case GateKind.Bufif0: case GateKind.Notif1: case GateKind.Notif0:
                    value = Step(PackedOp.TriState, 1, false, inputs[0], inputs[1],
                        n: gate.Kind == GateKind.Bufif1 || gate.Kind == GateKind.Notif1 ? 1 : 0,
                        invert: gate.Kind == GateKind.Notif1 || gate.Kind == GateKind.Notif0);
                    return true;
            }

            PackedOp op = gate.Kind == GateKind.And || gate.Kind == GateKind.Nand ? PackedOp.And
                : gate.Kind == GateKind.Or || gate.Kind == GateKind.Nor ? PackedOp.Or : PackedOp.Xor;
            value = inputs[0];
            for (int i = 1; i < inputs.Length; i++)
                value = Step(op, 1, false, value, inputs[i]);
            if (gate.Kind == GateKind.Nand || gate.Kind == GateKind.Nor || gate.Kind == GateKind.Xnor)
                value = Step(PackedOp.Not, 1, false, value);
            else if (inputs.Length == 1)
                value = Step(PackedOp.Buffer, 1, false, value);   // a z through a gate is an x; from And, Or and Xor none comes
            return true;
        }

        internal bool Read(int signal, out Operand value)
        {
            SignalInfo info = _design.Signals[signal];
            value = new Operand(signal, info.Width, info.Signed);
            return _packed[signal];
        }

        internal Operand Constant(LogicVec value) => new Operand(ConstantSlot(value.LowA, value.LowB), value.Width, value.IsSigned);

        private int ConstantSlot(ulong a, ulong b)
        {
            if (!_constantAt.TryGetValue((a, b), out int at))
            {
                _constantAt[(a, b)] = at = _design.Signals.Count + _constants.Count;
                _constants.Add(new Planes { A = a, B = b });
            }

            return at;
        }

        internal Operand Step(PackedOp op, int width, bool signed, Operand x, Operand y = default, Operand z = default,
            int n = 0, int m = 0, bool indexSigned = false, bool invert = false)
        {
            int slot = ~_temporaries++;
            _most = Math.Max(_most, _temporaries);
            _made.Add(new PackedStep
            {
                Op = op, To = slot, X = x.Slot, Y = y.Slot, Z = z.Slot, N = n, M = m, Mask = LogicVec.LowMask(width), Signed = indexSigned, Invert = invert,
            });
            return new Operand(slot, width, signed);
        }

        /// <summary>At another width, as <see cref="LogicVec.Extend"/> gives it.</summary>
        internal Operand Extend(Operand value, int width, bool signExtend)
        {
            if (width == value.Width || (width > value.Width && !signExtend))
                return new Operand(value.Slot, width, value.Signed);
            return width < value.Width
                ? Step(PackedOp.Slice, width, value.Signed, value)
                : Step(PackedOp.SignExtend, width, value.Signed, value, n: value.Width - 1);
        }

        /// <summary>Both at the wider's width, extended by their sign only when both are signed; whether they are.</summary>
        internal bool Align(ref Operand x, ref Operand y)
        {
            bool signed = x.Signed && y.Signed;
            int width = Math.Max(x.Width, y.Width);
            x = Extend(x, width, signed);
            y = Extend(y, width, signed);
            return signed;
        }

        /// <summary>A slice of a signal over 64 bits wide, inside it.</summary>
        internal bool SliceOfWide(int signal, int lowest, int width, out Operand value)
        {
            value = default;
            if (_design.Signals[signal].Width <= 64 || lowest < 0 || width > 64 || (long)lowest + width > _design.Signals[signal].Width)
                return false;
            value = Step(PackedOp.SliceWide, width, false, default, n: lowest, m: signal);
            return true;
        }

        /// <summary>Whether every word of a memory is packed, and unsigned, as an unknown index's x is.</summary>
        internal bool CanWord(int first, int depth)
        {
            for (int i = 0; i < depth; i++)
                if (!_packed[first + i] || _design.Signals[first + i].Signed)
                    return false;
            return true;
        }

        /// <summary>Lays the slots out once every expression is made: the signals, the constants, the temporaries.</summary>
        public void Seal()
        {
            int signals = _design.Signals.Count, room = signals + _constants.Count;
            _slots = new Planes[room + _most];
            for (int i = 0; i < _constants.Count; i++)
                _slots[signals + i] = _constants[i];

            _steps = _made.ToArray();
            for (int i = 0; i < _steps.Length; i++)
            {
                ref PackedStep s = ref _steps[i];
                s.To = At(s.To);
                s.X = At(s.X);
                s.Y = At(s.Y);
                s.Z = At(s.Z);
            }

            int At(int slot) => slot < 0 ? room + ~slot : slot;
        }

        /// <summary>An expression's slot, once <see cref="Seal"/> has laid them out.</summary>
        public void Place(ref PackedExpr e)
        {
            if (e.Slot < 0)
                e.Slot = _design.Signals.Count + _constants.Count + ~e.Slot;
        }

        // -----------------------------------------------------------------
        // Running
        // -----------------------------------------------------------------

        /// <summary>
        /// Works out an expression in a run's slots <paramref name="v"/>, and hands back the slot its value is in: read before
        /// the next is worked out, which may use the same one. <paramref name="wide"/> holds the values over 64 bits, for a slice of one.
        /// </summary>
        public ref Planes Evaluate(in PackedExpr e, Planes[] v, LogicVec[] wide)
        {
            if (e.From != e.To)
                Run(e.From, e.To, v, wide);
            return ref v[e.Slot];
        }

        private void Run(int from, int to, Planes[] v, LogicVec[] wide)
        {
            PackedStep[] steps = _steps;

            for (int i = from; i < to; i++)
            {
                ref PackedStep s = ref steps[i];
                ulong xa = v[s.X].A, xb = v[s.X].B, ya = v[s.Y].A, yb = v[s.Y].B, a, b = 0;

                switch (s.Op)
                {
                    case PackedOp.And:
                        a = xa & ya;
                        if ((xb | yb) != 0)
                        {
                            // 0 wins over x: x where neither a known 0 nor two known 1s decide.
                            ulong zero = (~xa & ~xb) | (~ya & ~yb), one = xa & ~xb & ya & ~yb;
                            b = ~(zero | one) & s.Mask;
                            a = one | b;
                        }
                        break;

                    case PackedOp.Or:
                        a = xa | ya;
                        if ((xb | yb) != 0)
                        {
                            ulong one = (xa & ~xb) | (ya & ~yb), zero = ~xa & ~xb & ~ya & ~yb;
                            b = ~(zero | one) & s.Mask;
                            a = one | b;
                        }
                        break;

                    case PackedOp.Xor:
                        b = xb | yb;
                        a = (xa ^ ya) | b;
                        break;

                    case PackedOp.Xnor:
                        b = xb | yb;
                        a = (~(xa ^ ya) & s.Mask) | b;
                        break;

                    case PackedOp.Not:
                        b = xb;
                        a = (~xa & s.Mask) | xb;
                        break;

                    case PackedOp.Buffer:
                        b = xb;
                        a = xa | xb;
                        break;

                    case PackedOp.Add:
                        if ((xb | yb) != 0) goto Unknown;
                        a = unchecked(xa + ya) & s.Mask;
                        break;

                    case PackedOp.Subtract:
                        if ((xb | yb) != 0) goto Unknown;
                        a = unchecked(xa - ya) & s.Mask;
                        break;

                    case PackedOp.Multiply:
                        if ((xb | yb) != 0) goto Unknown;
                        a = unchecked(xa * ya) & s.Mask;
                        break;

                    case PackedOp.Divide:
                        if ((xb | yb) != 0 || ya == 0) goto Unknown;
                        a = xa / ya;
                        break;

                    case PackedOp.Modulo:
                        if ((xb | yb) != 0 || ya == 0) goto Unknown;
                        a = xa % ya;
                        break;

                    case PackedOp.DivideSigned:
                    case PackedOp.ModuloSigned:
                    {
                        if ((xb | yb) != 0 || ya == 0) goto Unknown;
                        long p = Signed(xa, s.N), q = Signed(ya, s.N);
                        if (q == -1)   // the one division a machine refuses is by -1
                            a = s.Op == PackedOp.ModuloSigned ? 0UL : unchecked((ulong)-p) & s.Mask;
                        else
                            a = unchecked((ulong)(s.Op == PackedOp.ModuloSigned ? p % q : p / q)) & s.Mask;
                        break;
                    }

                    case PackedOp.Negate:
                        if (xb != 0) goto Unknown;
                        a = unchecked(0UL - xa) & s.Mask;
                        break;

                    case PackedOp.Less:
                        if ((xb | yb) != 0) goto Unknown;
                        a = xa < ya ? 1UL : 0UL;
                        break;

                    case PackedOp.LessOrEqual:
                        if ((xb | yb) != 0) goto Unknown;
                        a = xa <= ya ? 1UL : 0UL;
                        break;

                    case PackedOp.LessSigned:
                        if ((xb | yb) != 0) goto Unknown;
                        a = Signed(xa, s.N) < Signed(ya, s.N) ? 1UL : 0UL;
                        break;

                    case PackedOp.LessOrEqualSigned:
                        if ((xb | yb) != 0) goto Unknown;
                        a = Signed(xa, s.N) <= Signed(ya, s.N) ? 1UL : 0UL;
                        break;

                    case PackedOp.Equal:
                    case PackedOp.NotEqual:
                    {
                        ulong unknown = xb | yb;
                        bool differ = ((xa ^ ya) & ~unknown) != 0;
                        if (!differ && unknown != 0) goto Unknown;
                        a = differ == (s.Op == PackedOp.NotEqual) ? 1UL : 0UL;
                        break;
                    }

                    case PackedOp.CaseEqual:
                        a = xa == ya && xb == yb ? 1UL : 0UL;
                        break;

                    case PackedOp.CaseNotEqual:
                        a = xa == ya && xb == yb ? 0UL : 1UL;
                        break;

                    case PackedOp.WildcardEqual:
                    case PackedOp.WildcardNotEqual:
                    {
                        bool differ = ((xa ^ ya) & ~yb & ~xb) != 0;
                        if (!differ && (xb & ~yb) != 0) goto Unknown;
                        a = differ == (s.Op == PackedOp.WildcardNotEqual) ? 1UL : 0UL;
                        break;
                    }

                    case PackedOp.LogicalAnd:
                    {
                        bool x1 = (xa & ~xb) != 0, y1 = (ya & ~yb) != 0;
                        if ((!x1 && xb == 0) || (!y1 && yb == 0)) { a = 0; break; }
                        if (!x1 || !y1) goto Unknown;
                        a = 1;
                        break;
                    }

                    case PackedOp.LogicalOr:
                        if ((xa & ~xb) != 0 || (ya & ~yb) != 0) { a = 1; break; }
                        if ((xb | yb) != 0) goto Unknown;
                        a = 0;
                        break;

                    case PackedOp.LogicalNot:
                    case PackedOp.ReduceNor:
                        if ((xa & ~xb) != 0) { a = 0; break; }
                        if (xb != 0) goto Unknown;
                        a = 1;
                        break;

                    case PackedOp.ReduceOr:
                        if ((xa & ~xb) != 0) { a = 1; break; }
                        if (xb != 0) goto Unknown;
                        a = 0;
                        break;

                    case PackedOp.ReduceAnd:
                    case PackedOp.ReduceNand:
                    {
                        // The operand's bits are what N says, not the result's one.
                        bool zero = (~xa & ~xb & LogicVec.LowMask(s.N)) != 0;
                        if (!zero && xb != 0) goto Unknown;
                        a = zero == (s.Op == PackedOp.ReduceNand) ? 1UL : 0UL;
                        break;
                    }

                    case PackedOp.ReduceXor:
                        if (xb != 0) goto Unknown;
                        a = (ulong)LogicVec.Ones(xa) & 1;
                        break;

                    case PackedOp.ReduceXnor:
                        if (xb != 0) goto Unknown;
                        a = (ulong)~LogicVec.Ones(xa) & 1;
                        break;

                    case PackedOp.CountOnes:
                        a = (ulong)LogicVec.Ones(xa & ~xb);
                        break;

                    case PackedOp.OneHot:
                        a = LogicVec.Ones(xa & ~xb) == 1 ? 1UL : 0UL;
                        break;

                    case PackedOp.OneHot0:
                        a = LogicVec.Ones(xa & ~xb) <= 1 ? 1UL : 0UL;
                        break;

                    case PackedOp.IsUnknown:
                        a = xb != 0 ? 1UL : 0UL;
                        break;

                    case PackedOp.ShiftLeft:
                        if (yb != 0) goto Unknown;
                        if (ya >= (ulong)s.N) { a = 0; break; }
                        a = xa << (int)ya & s.Mask;
                        b = xb << (int)ya & s.Mask;
                        break;

                    case PackedOp.ShiftRight:
                        if (yb != 0) goto Unknown;
                        if (ya >= (ulong)s.N) { a = 0; break; }
                        a = xa >> (int)ya;
                        b = xb >> (int)ya;
                        break;

                    case PackedOp.ShiftRightSigned:
                    {
                        if (yb != 0) goto Unknown;
                        int by = ya >= (ulong)s.N ? s.N - 1 : (int)ya;   // the sign alone, from there on
                        a = unchecked((ulong)(Signed(xa, s.N) >> by)) & s.Mask;
                        b = unchecked((ulong)(Signed(xb, s.N) >> by)) & s.Mask;
                        break;
                    }

                    case PackedOp.Concat:
                        a = xa << s.N | ya;
                        b = xb << s.N | yb;
                        break;

                    case PackedOp.Replicate:
                        a = xa;
                        b = xb;
                        for (int k = 1; k < s.M; k++)
                        {
                            a = a << s.N | xa;
                            b = b << s.N | xb;
                        }
                        break;

                    case PackedOp.Slice:
                        a = xa >> s.N & s.Mask;
                        b = xb >> s.N & s.Mask;
                        break;

                    case PackedOp.SliceWide:
                        wide[s.M].ReadBits(s.N, out a, out b);
                        a &= s.Mask;
                        b &= s.Mask;
                        break;

                    case PackedOp.SignExtend:
                        a = unchecked((ulong)Signed(xa, s.N + 1)) & s.Mask;
                        b = unchecked((ulong)Signed(xb, s.N + 1)) & s.Mask;
                        break;

                    case PackedOp.TwoState:
                        a = xa & ~xb;
                        break;

                    case PackedOp.Bit:
                        // N is the value's width, M the index's.
                        if (yb != 0 || ya >= (ulong)s.N || (s.Signed && (ya >> (s.M - 1) & 1) != 0)) goto Unknown;
                        a = xa >> (int)ya & 1;
                        b = xb >> (int)ya & 1;
                        break;

                    case PackedOp.Part:
                    {
                        // Z holds the step; N is the value's width, M the index's.
                        if (yb != 0) goto Unknown;
                        long at = s.Signed ? Signed(ya, s.M) : (long)ya;
                        if (at < 0 && !s.Signed || at > 128 || at < -128) goto Unknown;
                        long lowest = at * s.Z;
                        if (lowest >= s.N || lowest <= -64) goto Unknown;

                        // Outside the value is x.
                        ulong outside = ~LogicVec.LowMask(s.N);
                        a = xa | outside;
                        b = xb | outside;
                        if (lowest > 0)
                        {
                            ulong above = ~(ulong.MaxValue >> (int)lowest);
                            a = a >> (int)lowest | above;
                            b = b >> (int)lowest | above;
                        }
                        else if (lowest < 0)
                        {
                            ulong below = (1UL << (int)-lowest) - 1;
                            a = a << (int)-lowest | below;
                            b = b << (int)-lowest | below;
                        }
                        a &= s.Mask;
                        b &= s.Mask;
                        break;
                    }

                    case PackedOp.Word:
                        // M is the memory's first word, N its depth, Z the index's width.
                        if (yb != 0 || ya >= (ulong)s.N || (s.Signed && (ya >> (s.Z - 1) & 1) != 0)) goto Unknown;
                        a = v[s.M + (int)ya].A;
                        b = v[s.M + (int)ya].B;
                        break;

                    case PackedOp.Select:
                    {
                        // X or Y, by the truth of Z; unknown, x wherever they are not the same known bit.
                        ulong ca = v[s.Z].A, cb = v[s.Z].B;
                        if ((ca & ~cb) != 0) { a = xa; b = xb; break; }
                        if (cb == 0) { a = ya; b = yb; break; }
                        b = (xb | yb | (xa ^ ya)) & s.Mask;
                        a = xa | b;
                        break;
                    }

                    default:   // TriState: N the control's value that opens it
                        if (yb != 0) goto Unknown;
                        if ((int)ya != s.N) { a = 0; b = 1; break; }
                        b = xb;
                        a = s.Invert ? (~xa & 1) | xb : xa | xb;
                        break;
                }

                ref Planes to0 = ref v[s.To];
                to0.A = a;
                to0.B = b;
                continue;

            Unknown:
                ref Planes to1 = ref v[s.To];
                to1.A = s.Mask;
                to1.B = s.Mask;
            }
        }

        internal static long Signed(ulong value, int width)
        {
            int shift = 64 - width;
            return unchecked((long)(value << shift)) >> shift;
        }
    }
}
