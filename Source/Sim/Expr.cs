using System;
using System.Collections.Generic;
using BitSorter.SystemVerilog;

namespace BitSorter.Sim
{
    /// <summary>The unary operators an expression can apply.</summary>
    public enum UnaryOp
    {
        Not, Negate, LogicalNot,
        ReduceAnd, ReduceOr, ReduceXor, ReduceNand, ReduceNor, ReduceXnor,

        /// <summary><c>$countones</c>: an <c>int</c>.</summary>
        CountOnes,

        /// <summary><c>$onehot</c>, <c>$onehot0</c>, <c>$isunknown</c>: one bit each.</summary>
        OneHot, OneHot0, IsUnknown,
    }

    /// <summary>The binary operators an expression can apply.</summary>
    public enum BinaryOp
    {
        And, Or, Xor, Xnor,
        Add, Subtract, Multiply, Divide, Modulo,
        Less, LessOrEqual, Greater, GreaterOrEqual,
        Equal, NotEqual, CaseEqual, CaseNotEqual,
        LogicalAnd, LogicalOr,
        ShiftLeft, ShiftRight, ArithmeticShiftLeft, ArithmeticShiftRight,

        /// <summary><c>==?</c> and <c>!=?</c>: x and z on the right match anything.</summary>
        WildcardEqual, WildcardNotEqual,
    }

    /// <summary>
    /// An expression the engine evaluates: what a continuous assignment drives, and later what a
    /// procedural statement computes. Built by <see cref="NetlistBuilder"/> now and by the
    /// elaborator from Part 4.
    /// </summary>
    /// <remarks>
    /// A tree of nodes that each apply one <see cref="LogicVec"/> operator, read through virtual
    /// calls on the simulator's array of current values. Nothing is allocated evaluating a tree whose
    /// values are 64 bits or fewer. Every node knows its result's width, which is the operator's own
    /// (IEEE 1800, table 11-21); widening it to a context is a <see cref="Resize"/> node the builder
    /// or elaborator puts in.
    /// </remarks>
    public abstract partial class Expr
    {
        /// <summary>How wide the value it gives is.</summary>
        public abstract int Width { get; }

        /// <summary>Its value, given every signal's current value by index.</summary>
        public abstract LogicVec Evaluate(LogicVec[] values);

        /// <summary>Adds the signals it reads -- what it is sensitive to -- to <paramref name="reads"/>.</summary>
        /// <remarks>
        /// A call of a function adds its arguments' reads, not what the function's statements read: a
        /// continuous assignment and <c>@*</c> wait on a call's arguments only (IEEE 1800, 9.2.2.2.1). An
        /// <c>always_comb</c> waits on what the functions it calls read as well, through <see cref="CollectCalls"/>.
        /// </remarks>
        public abstract void CollectReads(ICollection<int> reads);

        /// <summary>Adds every function it calls, at any depth of the tree, to <paramref name="calls"/>.</summary>
        internal virtual void CollectCalls(ICollection<FunctionInfo> calls) { }

        /// <summary>
        /// How deep the tree goes, itself counting one: how many evaluations one evaluation of it nests, each a frame on the
        /// machine's stack. A function's calls are held to a stack's worth of them (<see cref="FunctionRunner.MaxFrames"/>,
        /// Part 13f). Every expression with operands walks them here as it does in <see cref="CollectCalls"/>.
        /// </summary>
        internal virtual int Height => 1;

        internal static int HeightOf(Expr e) => e?.Height ?? 0;

        internal static int MaxHeight(IEnumerable<Expr> all)
        {
            int height = 0;
            foreach (Expr e in all)
                height = Math.Max(height, HeightOf(e));
            return height;
        }

        internal static int MaxHeight<T>(IEnumerable<T> all, Func<T, Expr> of)
        {
            int height = 0;
            foreach (T item in all)
                height = Math.Max(height, HeightOf(of(item)));
            return height;
        }

        /// <summary>
        /// Whether it is a read of one whole signal and nothing more -- <c>a</c>, never <c>~a</c>, <c>a[0]</c>
        /// or <c>{a, b}</c> -- and of which. A port connected to a net is joined to it by a zero-delay
        /// assignment of exactly this kind, which is how a waveform finds every name one node has, down
        /// through the blocks (Part 9b-2b).
        /// </summary>
        public virtual bool TryRead(out SignalId signal)
        {
            signal = default;
            return false;
        }

        /// <summary>
        /// What each bit of its value depends on, for the timing (Part 14a): by default every bit on every bit it reads, a
        /// change passed either way. A node that knows better -- a read, a select, a concatenation, a bitwise operator --
        /// says so itself.
        /// </summary>
        /// <param name="first">The timing graph's first node of each signal, by index, and one past the last signal's.</param>
        internal virtual BitDeps Depends(int[] first) => BitDeps.Unknown(this, first);

        /// <summary>
        /// <see cref="Depends"/> for a value written to the whole of <paramref name="held"/>: a ?: arm that reads all of it is its
        /// hold -- the register keeping its value, an enable -- and adds nothing, as an else that gives it back adds nothing
        /// (Ahmad, 2026-11-02: written <c>q &lt;= en ? d : q</c>, the flip-flop read as a loop). The condition of a ?: with a
        /// hold anywhere in it decides whether the register takes a value at all, as an if's does: its signals go into
        /// <paramref name="gates"/>, a way and never a stage's data (the M2 review).
        /// </summary>
        internal virtual BitDeps DependsHolding(int[] first, int held, ICollection<int> gates) => Depends(first);

        /// <summary>Whether a ?: in this value gives <paramref name="held"/> back whole on one of its ways.</summary>
        internal virtual bool HoldsSomewhere(int[] first, int held) => false;

        /// <summary>Whether <paramref name="e"/> reads the whole of <paramref name="held"/> and nothing else.</summary>
        private static bool IsHold(Expr e, int[] first, int held) =>
            e.TryRead(out SignalId read) && read.Index == held && e.Width == first[held + 1] - first[held];

        /// <summary>
        /// Whether its value can be z, so a driver of it can let go of a bus (Part 14e, for lint): a z written in it, or a
        /// signal read, selected or joined that <paramref name="floats"/> says can be z -- a net passed on, as a port is.
        /// </summary>
        internal virtual bool CanFloat(Func<int, bool> floats) => false;

        /// <summary>
        /// Whether it only carries bits from one place to another (Part 14g, for a gate library): a signal read, a select at
        /// a fixed place, a concatenation, a replication, a widening, a constant -- no gate's work, so a design held to a
        /// library may write it. An operator, a choice, or a select by a signal -- a multiplexer -- is logic.
        /// </summary>
        internal virtual bool IsWiring => false;

        /// <summary>
        /// Whether an event control on it hears each update of the NBA region as it lands, as ModelSim 2020.1 runs it (the
        /// review of the 16d engine batch; Docs/oracle-notes.md): a signal read, a select of one at a fixed place, a
        /// concatenation of them, a constant. An operator, a cast, a replication, a choice or a select by a signal is judged
        /// once they have all landed, on what the region left -- and so is a memory's word, which the simulator asks of the
        /// signals read.
        /// </summary>
        internal virtual bool IsSelection => false;

        /// <summary>Whether a constant is written in it (Part 14g): what a library that takes none refuses.</summary>
        internal virtual bool HasConstant => false;

        /// <summary>Its value, when it is a constant and nothing else.</summary>
        internal virtual bool TryConstant(out LogicVec value)
        {
            value = default;
            return false;
        }

        /// <summary>
        /// Itself as cells of a netlist (Part 15h), its value's net returned: each node of the tree one cell, a read of a
        /// signal that signal's net. A node that is no hardware -- a call, a string, a real, <c>$random</c> -- is an opaque box
        /// the evaluator works out as the engine does.
        /// </summary>
        internal virtual int ToRtl(RtlBuilder b) => b.Opaque(this);

        /// <summary>
        /// Makes this expression into steps over packed values (<see cref="PackedCode"/>), each what <see cref="Evaluate"/> does:
        /// false when it cannot be -- a call, a real, a string, a value over 64 bits -- and then the whole expression is
        /// evaluated as the tree it is.
        /// </summary>
        internal virtual bool Lower(PackedCode c, out PackedCode.Operand value)
        {
            value = default;
            return false;
        }

        /// <summary>A unary operator applied to a value: what <see cref="Apply(UnaryOp, Expr)"/> evaluates, and a netlist's cell.</summary>
        internal static LogicVec Apply(UnaryOp op, LogicVec a)
        {
            switch (op)
            {
                case UnaryOp.Not: return LogicVec.Not(a);
                case UnaryOp.Negate: return LogicVec.Negate(a);
                case UnaryOp.LogicalNot: return LogicVec.LogicalNot(a);
                case UnaryOp.ReduceAnd: return LogicVec.ReduceAnd(a);
                case UnaryOp.ReduceOr: return LogicVec.ReduceOr(a);
                case UnaryOp.ReduceXor: return LogicVec.ReduceXor(a);
                case UnaryOp.ReduceNand: return LogicVec.ReduceNand(a);
                case UnaryOp.ReduceNor: return LogicVec.ReduceNor(a);
                case UnaryOp.CountOnes: return LogicVec.CountOnes(a);
                case UnaryOp.OneHot: return LogicVec.OneHot(a);
                case UnaryOp.OneHot0: return LogicVec.OneHot0(a);
                case UnaryOp.IsUnknown: return LogicVec.IsUnknown(a);
                default: return LogicVec.ReduceXnor(a);
            }
        }

        /// <summary>A binary operator applied to two values: what <see cref="Apply(BinaryOp, Expr, Expr)"/> evaluates, and a netlist's cell.</summary>
        internal static LogicVec Apply(BinaryOp op, LogicVec a, LogicVec b)
        {
            switch (op)
            {
                case BinaryOp.And: return LogicVec.And(a, b);
                case BinaryOp.Or: return LogicVec.Or(a, b);
                case BinaryOp.Xor: return LogicVec.Xor(a, b);
                case BinaryOp.Xnor: return LogicVec.Xnor(a, b);
                case BinaryOp.Add: return LogicVec.Add(a, b);
                case BinaryOp.Subtract: return LogicVec.Subtract(a, b);
                case BinaryOp.Multiply: return LogicVec.Multiply(a, b);
                case BinaryOp.Divide: return LogicVec.Divide(a, b);
                case BinaryOp.Modulo: return LogicVec.Modulo(a, b);
                case BinaryOp.Less: return LogicVec.LessThan(a, b);
                case BinaryOp.LessOrEqual: return LogicVec.LessOrEqual(a, b);
                case BinaryOp.Greater: return LogicVec.GreaterThan(a, b);
                case BinaryOp.GreaterOrEqual: return LogicVec.GreaterOrEqual(a, b);
                case BinaryOp.Equal: return LogicVec.Equal(a, b);
                case BinaryOp.NotEqual: return LogicVec.NotEqual(a, b);
                case BinaryOp.CaseEqual: return LogicVec.CaseEqual(a, b);
                case BinaryOp.CaseNotEqual: return LogicVec.CaseNotEqual(a, b);
                case BinaryOp.LogicalAnd: return LogicVec.LogicalAnd(a, b);
                case BinaryOp.LogicalOr: return LogicVec.LogicalOr(a, b);
                case BinaryOp.ShiftLeft: return LogicVec.ShiftLeft(a, b);
                case BinaryOp.ShiftRight: return LogicVec.ShiftRight(a, b);
                case BinaryOp.ArithmeticShiftLeft: return LogicVec.ArithmeticShiftLeft(a, b);
                case BinaryOp.WildcardEqual: return LogicVec.WildcardEqual(a, b);
                case BinaryOp.WildcardNotEqual: return LogicVec.WildcardNotEqual(a, b);
                default: return LogicVec.ArithmeticShiftRight(a, b);
            }
        }

        /// <summary>
        /// The place an indexed select's offset gives, in steps -- false when the offset is unknown or too large to be one: what
        /// <see cref="Part"/> evaluates, and a netlist's cell.
        /// </summary>
        internal static bool TryOffset(LogicVec offset, out long at)
        {
            at = 0;
            if (!offset.IsKnown)
                return false;
            if (offset.IsSigned)
                return offset.TryGetInt64(out at);
            if (offset.TryGetUInt64(out ulong unsigned) && unsigned <= long.MaxValue)
            {
                at = (long)unsigned;
                return true;
            }
            return false;
        }

        /// <summary>The <paramref name="width"/> bits of <paramref name="value"/> from step <paramref name="at"/>, or <paramref name="unknown"/> past either end.</summary>
        internal static LogicVec PartAt(LogicVec value, long at, int step, int width, LogicVec unknown)
        {
            // Far enough past either end, nothing of the value is in it; that also keeps the product small.
            long reach = (value.Width + (long)width) / step + 1;
            if (at > reach || at < -reach)
                return unknown;

            long lowest = at * step;
            if (lowest >= value.Width || lowest + width <= 0)
                return unknown;

            return value.Slice((int)lowest, width);
        }

        /// <summary>
        /// Which word of a memory of <paramref name="depth"/> words an address picks, or -1 for none -- unknown, negative or
        /// past its end: what <see cref="WordOf"/> evaluates, and a netlist's cell.
        /// </summary>
        internal static int WordAt(LogicVec offset, int depth)
        {
            if (!offset.IsKnown || (offset.IsSigned && offset[offset.Width - 1] == Logic4.One))
                return -1;
            return offset.TryGetUInt64(out ulong at) && at < (ulong)depth ? (int)at : -1;
        }

        // -----------------------------------------------------------------
        // Building expressions
        // -----------------------------------------------------------------

        /// <summary>A signal's current value.</summary>
        public static Expr Read(SignalId signal, int width) => new ReadExpr(signal.Index, width);

        /// <summary>A constant.</summary>
        public static Expr Constant(LogicVec value) => new ConstantExpr(value);

        public static Expr Apply(UnaryOp op, Expr a) => new UnaryExpr(op, a);

        public static Expr Apply(BinaryOp op, Expr a, Expr b) => new BinaryExpr(op, a, b);

        /// <summary><c>{high, low}</c>.</summary>
        public static Expr Concat(Expr high, Expr low) => new ConcatExpr(high, low);

        /// <summary>
        /// <c>{parts[0], parts[1], ...}</c>, the first the most significant, of two parts or more. Of three or more it is one
        /// node, as deep as its deepest part however many it has: joined part on part, a concatenation of tens of thousands
        /// was as deep as it was long, and every walk of it overflowed the machine's stack (the Part 16d sweep). As a netlist
        /// it is the same cells as the parts joined one on the next, so a drawing of code draws it as it always has.
        /// </summary>
        public static Expr Concat(IReadOnlyList<Expr> mostSignificantFirst)
        {
            if (mostSignificantFirst == null) throw new ArgumentNullException(nameof(mostSignificantFirst));
            if (mostSignificantFirst.Count < 2)
                throw new ArgumentException("A concatenation of parts joins two or more.", nameof(mostSignificantFirst));
            return mostSignificantFirst.Count == 2
                ? new ConcatExpr(mostSignificantFirst[0], mostSignificantFirst[1])
                : new ConcatAllExpr(mostSignificantFirst);
        }

        /// <summary>
        /// <c>terms[0] || terms[1] || ...</c>, of two terms or more, worked out from the left as the operator groups (IEEE 1800,
        /// 11.4.7): an <c>inside</c> set's matches. Of three or more it is one node, as deep as its deepest term however many
        /// it has -- joined term on term, a set of tens of thousands overflowed the machine's stack, and joined half and half
        /// it was drawn as a tree (the Part 16d sweep and its review). As a netlist it is the same cells as the terms joined
        /// one on the next, so a drawing of code draws it as it always has.
        /// </summary>
        public static Expr AnyOf(IReadOnlyList<Expr> terms)
        {
            if (terms == null) throw new ArgumentNullException(nameof(terms));
            if (terms.Count < 2)
                throw new ArgumentException("A || of terms joins two or more.", nameof(terms));
            return terms.Count == 2 ? new BinaryExpr(BinaryOp.LogicalOr, terms[0], terms[1]) : new AnyOfExpr(terms);
        }

        /// <summary><c>{count{a}}</c>.</summary>
        public static Expr Replicate(Expr a, int count) => new ReplicateExpr(a, count);

        /// <summary>The bits <paramref name="lowest"/> up to <paramref name="lowest"/> + <paramref name="width"/> - 1.</summary>
        public static Expr Slice(Expr a, int lowest, int width) => new SliceExpr(a, lowest, width);

        /// <summary><c>a[index]</c>.</summary>
        public static Expr Bit(Expr a, Expr index) => new BitExpr(a, index);

        /// <summary>
        /// An element of a packed array, <c>a[i]</c>, or an indexed part-select, <c>a[i +: 4]</c>, with
        /// <c>i</c> known only as the design runs (Part L4): the <paramref name="width"/> bits from bit
        /// <paramref name="offset"/> times <paramref name="step"/>. A bit outside <paramref name="a"/> reads
        /// x, and every bit does when the offset is unknown; a signed offset may be below 0.
        /// </summary>
        public static Expr Part(Expr a, Expr offset, int step, int width) => new PartExpr(a, offset, step, width);

        /// <summary>
        /// <c>condition ? whenTrue : whenFalse</c>. Given the signedness both choices are worked out at --
        /// <paramref name="signed"/>, the context's -- a known condition works out only its choice where the other calls a
        /// function (IEEE 1800, 11.4.11); without it, both are always worked out, as nothing else can tell.
        /// </summary>
        public static Expr Conditional(Expr condition, Expr whenTrue, Expr whenFalse, bool? signed = null) =>
            new ConditionalExpr(condition, whenTrue, whenFalse, signed);

        /// <summary>The value at another width, sign-extended or not: how a context widens an operand.</summary>
        public static Expr Resize(Expr a, int width, bool signExtend) =>
            a.Width == width ? a : new ResizeExpr(a, width, signExtend);

        /// <summary>
        /// <c>mem[i]</c> with <c>i</c> known only as the design runs: the word <paramref name="offset"/>
        /// after <paramref name="first"/>, or x when the offset is unknown or past the memory's
        /// <paramref name="depth"/> words. It reads every word, so it is evaluated again when any changes.
        /// </summary>
        public static Expr WordOf(SignalId first, int depth, int width, Expr offset) => new WordExpr(first.Index, depth, width, offset);

        private sealed class WordExpr : Expr
        {
            private readonly int _first;
            private readonly int _depth;
            private readonly int _width;
            private readonly Expr _offset;
            private readonly LogicVec _unknown;

            public WordExpr(int first, int depth, int width, Expr offset)
            {
                _first = first;
                _depth = depth;
                _width = width;
                _offset = offset ?? throw new ArgumentNullException(nameof(offset));
                _unknown = LogicVec.AllX(width);
            }

            public override int Width => _width;

            public override LogicVec Evaluate(LogicVec[] values)
            {
                int at = WordAt(_offset.Evaluate(values), _depth);
                return at >= 0 ? values[_first + at] : _unknown;
            }

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (_width > 64 || !c.CanWord(_first, _depth) || !_offset.Lower(c, out PackedCode.Operand at))
                    return false;
                value = c.Step(PackedOp.Word, _width, false, at, at, new PackedCode.Operand(at.Width, 0, false), n: _depth, m: _first, indexSigned: at.Signed);
                return true;
            }

            internal override int ToRtl(RtlBuilder b) => b.Word(_first, _depth, _width, b.Of(_offset));

            public override void CollectReads(ICollection<int> reads)
            {
                _offset.CollectReads(reads);
                for (int i = 0; i < _depth; i++)
                    reads.Add(_first + i);
            }

            internal override void CollectCalls(ICollection<FunctionInfo> calls) => _offset.CollectCalls(calls);

            internal override int Height => 1 + HeightOf(_offset);

            /// <summary>Bit i of the word is bit i of any word, as the offset picks, and the offset either way.</summary>
            internal override BitDeps Depends(int[] first)
            {
                SourceSet offset = _offset.Depends(first).Union.Through(Sense.Either);
                return BitDeps.Bits(_width, routing: false, i =>
                {
                    var parts = new (SourceSet, Sense)[_depth + 1];
                    parts[0] = (offset, Sense.Positive);
                    for (int w = 0; w < _depth; w++)
                        parts[w + 1] = (i < first[_first + w + 1] - first[_first + w] ? SourceSet.Of(first[_first + w] + i) : SourceSet.Empty, Sense.Positive);
                    return SourceSet.Union(parts);
                });
            }
        }

        /// <summary><c>$signed(a)</c> or <c>$unsigned(a)</c>: the same bits, read with another signedness.</summary>
        public static Expr WithSignedness(Expr a, bool signed) => new SignednessExpr(a, signed);

        /// <summary>The value as a 2-state type holds it, x and z as 0: what a cast to <c>int</c> or <c>bit</c> does.</summary>
        public static Expr AsTwoState(Expr a) => new TwoStateExpr(a);

        private sealed class TwoStateExpr : Expr
        {
            private readonly Expr _a;

            public TwoStateExpr(Expr a) => _a = a ?? throw new ArgumentNullException(nameof(a));

            public override int Width => _a.Width;
            public override LogicVec Evaluate(LogicVec[] values) => _a.Evaluate(values).ToTwoState();
            public override void CollectReads(ICollection<int> reads) => _a.CollectReads(reads);
            internal override void CollectCalls(ICollection<FunctionInfo> calls) => _a.CollectCalls(calls);
            internal override int ToRtl(RtlBuilder b) => b.TwoState(b.Of(_a), Width);

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                if (!_a.Lower(c, out value))
                    return false;
                value = c.Step(PackedOp.TwoState, value.Width, value.Signed, value);
                return true;
            }


            internal override int Height => 1 + HeightOf(_a);
            internal override BitDeps Depends(int[] first) => _a.Depends(first);
        }

        private sealed class SignednessExpr : Expr
        {
            internal override bool IsWiring => _a.IsWiring;
            internal override bool HasConstant => _a.HasConstant;

            private readonly Expr _a;
            private readonly bool _signed;

            public SignednessExpr(Expr a, bool signed)
            {
                _a = a ?? throw new ArgumentNullException(nameof(a));
                _signed = signed;
            }

            public override int Width => _a.Width;

            public override LogicVec Evaluate(LogicVec[] values)
            {
                LogicVec v = _a.Evaluate(values);
                return _signed ? v.AsSigned() : v.AsUnsigned();
            }

            internal override int ToRtl(RtlBuilder b) => b.Signedness(b.Of(_a), _signed, Width);

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                if (!_a.Lower(c, out value))
                    return false;
                value = new PackedCode.Operand(value.Slot, value.Width, _signed);
                return true;
            }


            public override void CollectReads(ICollection<int> reads) => _a.CollectReads(reads);
            internal override void CollectCalls(ICollection<FunctionInfo> calls) => _a.CollectCalls(calls);

            internal override int Height => 1 + HeightOf(_a);

            internal override bool CanFloat(Func<int, bool> floats) => _a.CanFloat(floats);
            internal override BitDeps Depends(int[] first) => _a.Depends(first);
        }

        // -----------------------------------------------------------------
        // The nodes
        // -----------------------------------------------------------------

        private sealed class ReadExpr : Expr
        {
            internal override bool IsWiring => true;
            internal override bool IsSelection => true;

            private readonly int _signal;
            private readonly int _width;

            public ReadExpr(int signal, int width)
            {
                _signal = signal;
                _width = width;
            }

            public override int Width => _width;
            public override LogicVec Evaluate(LogicVec[] values) => values[_signal];
            public override void CollectReads(ICollection<int> reads) => reads.Add(_signal);
            internal override int ToRtl(RtlBuilder b) => b.Read(_signal, _width);
            internal override bool Lower(PackedCode c, out PackedCode.Operand value) => c.Read(_signal, out value);

            internal override bool CanFloat(Func<int, bool> floats) => floats != null && floats(_signal);

            internal override BitDeps Depends(int[] first)
            {
                int bits = first[_signal + 1] - first[_signal];
                return BitDeps.Bits(_width, routing: true, i => i < bits ? SourceSet.Of(first[_signal] + i) : SourceSet.Empty);
            }

            public override bool TryRead(out SignalId signal)
            {
                signal = new SignalId(_signal);
                return true;
            }
        }

        private sealed class ConstantExpr : Expr
        {
            internal override bool IsWiring => true;
            internal override bool IsSelection => true;
            internal override bool HasConstant => true;

            private readonly LogicVec _value;

            public ConstantExpr(LogicVec value) => _value = value;

            public override int Width => _value.Width;
            public override LogicVec Evaluate(LogicVec[] values) => _value;
            public override void CollectReads(ICollection<int> reads) { }
            internal override int ToRtl(RtlBuilder b) => b.Constant(_value);

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (_value.Width > 64)
                    return false;
                value = c.Constant(_value);
                return true;
            }


            internal override bool CanFloat(Func<int, bool> floats)
            {
                for (int i = 0; i < _value.Width; i++)
                    if (_value[i] == Logic4.Z)
                        return true;
                return false;
            }
            internal override BitDeps Depends(int[] first) => BitDeps.Bits(_value.Width, routing: true, i => SourceSet.Empty);

            internal override bool TryConstant(out LogicVec value)
            {
                value = _value;
                return true;
            }
        }

        private sealed class UnaryExpr : Expr
        {
            private readonly UnaryOp _op;
            private readonly Expr _a;

            public UnaryExpr(UnaryOp op, Expr a)
            {
                _op = op;
                _a = a ?? throw new ArgumentNullException(nameof(a));
            }

            public override int Width => _op == UnaryOp.Not || _op == UnaryOp.Negate ? _a.Width : _op == UnaryOp.CountOnes ? 32 : 1;

            public override LogicVec Evaluate(LogicVec[] values) => Apply(_op, _a.Evaluate(values));

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (!_a.Lower(c, out PackedCode.Operand a))
                    return false;
                switch (_op)
                {
                    case UnaryOp.Not: value = c.Step(PackedOp.Not, a.Width, a.Signed, a); return true;
                    case UnaryOp.Negate: value = c.Step(PackedOp.Negate, a.Width, a.Signed, a); return true;
                    case UnaryOp.LogicalNot: value = c.Step(PackedOp.LogicalNot, 1, false, a); return true;
                    case UnaryOp.ReduceAnd: value = c.Step(PackedOp.ReduceAnd, 1, false, a, n: a.Width); return true;
                    case UnaryOp.ReduceNand: value = c.Step(PackedOp.ReduceNand, 1, false, a, n: a.Width); return true;
                    case UnaryOp.ReduceOr: value = c.Step(PackedOp.ReduceOr, 1, false, a); return true;
                    case UnaryOp.ReduceNor: value = c.Step(PackedOp.ReduceNor, 1, false, a); return true;
                    case UnaryOp.ReduceXor: value = c.Step(PackedOp.ReduceXor, 1, false, a); return true;
                    case UnaryOp.ReduceXnor: value = c.Step(PackedOp.ReduceXnor, 1, false, a); return true;
                    case UnaryOp.CountOnes: value = c.Step(PackedOp.CountOnes, 32, true, a); return true;
                    case UnaryOp.OneHot: value = c.Step(PackedOp.OneHot, 1, false, a); return true;
                    case UnaryOp.OneHot0: value = c.Step(PackedOp.OneHot0, 1, false, a); return true;
                    case UnaryOp.IsUnknown: value = c.Step(PackedOp.IsUnknown, 1, false, a); return true;
                    default: return false;
                }
            }

            internal override int ToRtl(RtlBuilder b) => b.Unary(_op, b.Of(_a), Width);

            public override void CollectReads(ICollection<int> reads) => _a.CollectReads(reads);
            internal override void CollectCalls(ICollection<FunctionInfo> calls) => _a.CollectCalls(calls);

            internal override int Height => 1 + HeightOf(_a);

            /// <summary>A NOT inverts each bit; a negation is a sum; AND and OR of all the bits pass a change the same way round, NAND, NOR and ! the other.</summary>
            internal override BitDeps Depends(int[] first)
            {
                BitDeps a = _a.Depends(first);
                switch (_op)
                {
                    case UnaryOp.Not:
                        return BitDeps.Bits(Width, routing: false, i => a.Of(i).Through(Sense.Negative));
                    case UnaryOp.Negate:
                        return BitDeps.Upward(Width, a);
                    case UnaryOp.ReduceAnd:
                    case UnaryOp.ReduceOr:
                        return BitDeps.Uniform(Width, a.Union);
                    case UnaryOp.LogicalNot:
                    case UnaryOp.ReduceNand:
                    case UnaryOp.ReduceNor:
                        return BitDeps.Uniform(Width, a.Union.Through(Sense.Negative));
                    default:
                        return BitDeps.Uniform(Width, a.Union.Through(Sense.Either));
                }
            }
        }

        private sealed class BinaryExpr : Expr
        {
            private readonly BinaryOp _op;
            private readonly Expr _a;
            private readonly Expr _b;

            public BinaryExpr(BinaryOp op, Expr a, Expr b)
            {
                _op = op;
                _a = a ?? throw new ArgumentNullException(nameof(a));
                _b = b ?? throw new ArgumentNullException(nameof(b));
            }

            public override int Width
            {
                get
                {
                    switch (_op)
                    {
                        case BinaryOp.ShiftLeft: case BinaryOp.ShiftRight:
                        case BinaryOp.ArithmeticShiftLeft: case BinaryOp.ArithmeticShiftRight:
                            return _a.Width;
                        case BinaryOp.And: case BinaryOp.Or: case BinaryOp.Xor: case BinaryOp.Xnor:
                        case BinaryOp.Add: case BinaryOp.Subtract: case BinaryOp.Multiply:
                        case BinaryOp.Divide: case BinaryOp.Modulo:
                            return Math.Max(_a.Width, _b.Width);
                        default:
                            return 1;
                    }
                }
            }

            public override LogicVec Evaluate(LogicVec[] values)
            {
                LogicVec a = _a.Evaluate(values);

                // && and || stop once the first operand decides (IEEE 1800, 11.3.5): the second is not worked out, so a
                // function in it does not run. The answer is the one both operands would give.
                if (_op == BinaryOp.LogicalAnd || _op == BinaryOp.LogicalOr)
                {
                    Logic4 truth = LogicVec.Truth(a);
                    if (_op == BinaryOp.LogicalAnd ? truth == Logic4.Zero : truth == Logic4.One)
                        return _op == BinaryOp.LogicalAnd ? LogicVec.LogicalAnd(a, a) : LogicVec.LogicalOr(a, a);
                }

                return Apply(_op, a, _b.Evaluate(values));
            }

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (!_a.Lower(c, out PackedCode.Operand a) || !_b.Lower(c, out PackedCode.Operand b))
                    return false;

                switch (_op)
                {
                    // The left operand's width and signedness, and the amount read as unsigned.
                    case BinaryOp.ShiftLeft: case BinaryOp.ArithmeticShiftLeft:
                        value = c.Step(PackedOp.ShiftLeft, a.Width, a.Signed, a, b, n: a.Width);
                        return true;
                    case BinaryOp.ShiftRight:
                        value = c.Step(PackedOp.ShiftRight, a.Width, a.Signed, a, b, n: a.Width);
                        return true;
                    case BinaryOp.ArithmeticShiftRight:
                        value = c.Step(a.Signed ? PackedOp.ShiftRightSigned : PackedOp.ShiftRight, a.Width, a.Signed, a, b, n: a.Width);
                        return true;
                    case BinaryOp.LogicalAnd: value = c.Step(PackedOp.LogicalAnd, 1, false, a, b); return true;
                    case BinaryOp.LogicalOr: value = c.Step(PackedOp.LogicalOr, 1, false, a, b); return true;
                }

                bool signed = c.Align(ref a, ref b);
                int width = a.Width;
                switch (_op)
                {
                    case BinaryOp.And: value = c.Step(PackedOp.And, width, signed, a, b); return true;
                    case BinaryOp.Or: value = c.Step(PackedOp.Or, width, signed, a, b); return true;
                    case BinaryOp.Xor: value = c.Step(PackedOp.Xor, width, signed, a, b); return true;
                    case BinaryOp.Xnor: value = c.Step(PackedOp.Xnor, width, signed, a, b); return true;
                    case BinaryOp.Add: value = c.Step(PackedOp.Add, width, signed, a, b); return true;
                    case BinaryOp.Subtract: value = c.Step(PackedOp.Subtract, width, signed, a, b); return true;
                    case BinaryOp.Multiply: value = c.Step(PackedOp.Multiply, width, signed, a, b); return true;
                    case BinaryOp.Divide: value = c.Step(signed ? PackedOp.DivideSigned : PackedOp.Divide, width, signed, a, b, n: width); return true;
                    case BinaryOp.Modulo: value = c.Step(signed ? PackedOp.ModuloSigned : PackedOp.Modulo, width, signed, a, b, n: width); return true;
                    case BinaryOp.Less: value = c.Step(signed ? PackedOp.LessSigned : PackedOp.Less, 1, false, a, b, n: width); return true;
                    case BinaryOp.LessOrEqual: value = c.Step(signed ? PackedOp.LessOrEqualSigned : PackedOp.LessOrEqual, 1, false, a, b, n: width); return true;
                    case BinaryOp.Greater: value = c.Step(signed ? PackedOp.LessSigned : PackedOp.Less, 1, false, b, a, n: width); return true;
                    case BinaryOp.GreaterOrEqual: value = c.Step(signed ? PackedOp.LessOrEqualSigned : PackedOp.LessOrEqual, 1, false, b, a, n: width); return true;
                    case BinaryOp.Equal: value = c.Step(PackedOp.Equal, 1, false, a, b); return true;
                    case BinaryOp.NotEqual: value = c.Step(PackedOp.NotEqual, 1, false, a, b); return true;
                    case BinaryOp.CaseEqual: value = c.Step(PackedOp.CaseEqual, 1, false, a, b); return true;
                    case BinaryOp.CaseNotEqual: value = c.Step(PackedOp.CaseNotEqual, 1, false, a, b); return true;
                    case BinaryOp.WildcardEqual: value = c.Step(PackedOp.WildcardEqual, 1, false, a, b); return true;
                    case BinaryOp.WildcardNotEqual: value = c.Step(PackedOp.WildcardNotEqual, 1, false, a, b); return true;
                    default: return false;
                }
            }

            internal override int ToRtl(RtlBuilder b)
            {
                int a = b.Of(_a);
                return b.Binary(_op, a, b.Of(_b), Width);
            }

            public override void CollectReads(ICollection<int> reads)
            {
                _a.CollectReads(reads);
                _b.CollectReads(reads);
            }

            internal override void CollectCalls(ICollection<FunctionInfo> calls)
            {
                _a.CollectCalls(calls);
                _b.CollectCalls(calls);
            }

            internal override int Height => 1 + Math.Max(HeightOf(_a), HeightOf(_b));

            /// <summary>
            /// AND and OR bit by bit, the same way round; XOR either way; a sum or a difference from the bottom bit up; a shift
            /// by a constant moves the bits; &amp;&amp; and || the same way round. Anything else mixes every bit of both.
            /// </summary>
            internal override BitDeps Depends(int[] first)
            {
                BitDeps a = _a.Depends(first), b = _b.Depends(first);
                switch (_op)
                {
                    case BinaryOp.And:
                    case BinaryOp.Or:
                        return BitDeps.Bits(Width, routing: false, i => SourceSet.Union((a.Of(i), Sense.Positive), (b.Of(i), Sense.Positive)));
                    case BinaryOp.Xor:
                    case BinaryOp.Xnor:
                        return BitDeps.Bits(Width, routing: false, i => SourceSet.Union((a.Of(i), Sense.Either), (b.Of(i), Sense.Either)));
                    case BinaryOp.Add:
                    case BinaryOp.Subtract:
                        return BitDeps.Upward(Width, a, b);
                    case BinaryOp.LogicalAnd:
                    case BinaryOp.LogicalOr:
                        return BitDeps.Uniform(Width, SourceSet.Union((a.Union, Sense.Positive), (b.Union, Sense.Positive)));
                    case BinaryOp.ShiftLeft:
                    case BinaryOp.ArithmeticShiftLeft:
                    case BinaryOp.ShiftRight:
                    case BinaryOp.ArithmeticShiftRight:
                        if (_b.TryConstant(out LogicVec by) && by.TryGetUInt64(out ulong k) && k <= int.MaxValue)
                        {
                            int n = (int)k, top = _a.Width - 1;
                            if (_op == BinaryOp.ShiftLeft || _op == BinaryOp.ArithmeticShiftLeft)
                                return BitDeps.Bits(Width, a.Routing, i => (long)i - n >= 0 ? a.Of(i - n) : SourceSet.Empty);
                            bool arithmetic = _op == BinaryOp.ArithmeticShiftRight;
                            return BitDeps.Bits(Width, a.Routing, i => (long)i + n <= top ? a.Of(i + n) : arithmetic ? a.Of(top) : SourceSet.Empty);
                        }
                        return BitDeps.Uniform(Width, BitDeps.Mixed(a, b));
                    default:
                        return BitDeps.Uniform(Width, BitDeps.Mixed(a, b));
                }
            }
        }

        private sealed class ConcatExpr : Expr
        {
            internal override bool IsWiring => _high.IsWiring && _low.IsWiring;
            internal override bool IsSelection => _high.IsSelection && _low.IsSelection;
            internal override bool HasConstant => _high.HasConstant || _low.HasConstant;

            private readonly Expr _high;
            private readonly Expr _low;

            public ConcatExpr(Expr high, Expr low)
            {
                _high = high ?? throw new ArgumentNullException(nameof(high));
                _low = low ?? throw new ArgumentNullException(nameof(low));
            }

            public override int Width => _high.Width + _low.Width;
            public override LogicVec Evaluate(LogicVec[] values) => LogicVec.Concat(_high.Evaluate(values), _low.Evaluate(values));

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (Width > 64 || !_high.Lower(c, out PackedCode.Operand high) || !_low.Lower(c, out PackedCode.Operand low))
                    return false;
                value = c.Step(PackedOp.Concat, Width, false, high, low, n: low.Width);
                return true;
            }

            internal override int ToRtl(RtlBuilder b)
            {
                int high = b.Of(_high);
                return b.Concat(high, b.Of(_low), Width);
            }

            internal override bool CanFloat(Func<int, bool> floats) => _high.CanFloat(floats) || _low.CanFloat(floats);

            public override void CollectReads(ICollection<int> reads)
            {
                _high.CollectReads(reads);
                _low.CollectReads(reads);
            }

            internal override void CollectCalls(ICollection<FunctionInfo> calls)
            {
                _high.CollectCalls(calls);
                _low.CollectCalls(calls);
            }

            internal override int Height => 1 + Math.Max(HeightOf(_high), HeightOf(_low));

            internal override BitDeps Depends(int[] first)
            {
                BitDeps high = _high.Depends(first), low = _low.Depends(first);
                int below = _low.Width;
                return BitDeps.Bits(Width, high.Routing && low.Routing, i => i < below ? low.Of(i) : high.Of(i - below));
            }
        }

        /// <summary>
        /// A concatenation of three parts or more as one node (<see cref="Concat(IReadOnlyList{Expr})"/>): what the parts joined
        /// one on the next would give, every walk of it a loop over its parts rather than a recursion through them.
        /// </summary>
        private sealed class ConcatAllExpr : Expr
        {
            /// <summary>The parts, the most significant first.</summary>
            private readonly Expr[] _parts;

            /// <summary>Each part's lowest bit in the whole: falling, the first part's the highest.</summary>
            private readonly int[] _lowest;

            private readonly int _width;

            public ConcatAllExpr(IReadOnlyList<Expr> mostSignificantFirst)
            {
                _parts = new Expr[mostSignificantFirst.Count];
                long width = 0;
                for (int i = 0; i < _parts.Length; i++)
                {
                    _parts[i] = mostSignificantFirst[i] ?? throw new ArgumentNullException(nameof(mostSignificantFirst), "A part of a concatenation is null.");
                    width += _parts[i].Width;
                }

                if (width > LogicVec.MaxWidth)
                    throw new ArgumentOutOfRangeException(nameof(mostSignificantFirst), width, $"A concatenation is at most {LogicVec.MaxWidth} bits.");
                _width = (int)width;

                _lowest = new int[_parts.Length];
                int lowest = _width;
                for (int i = 0; i < _parts.Length; i++)
                    _lowest[i] = lowest -= _parts[i].Width;
            }

            internal override bool IsWiring
            {
                get
                {
                    foreach (Expr part in _parts)
                        if (!part.IsWiring)
                            return false;
                    return true;
                }
            }

            internal override bool HasConstant
            {
                get
                {
                    foreach (Expr part in _parts)
                        if (part.HasConstant)
                            return true;
                    return false;
                }
            }

            public override int Width => _width;

            public override LogicVec Evaluate(LogicVec[] values)
            {
                // Narrow, joined in place as the parts joined one on the next were, and nothing allocated; wide, every part
                // written once into the whole.
                if (_width <= 64)
                {
                    LogicVec joined = _parts[0].Evaluate(values);
                    for (int i = 1; i < _parts.Length; i++)
                        joined = LogicVec.Concat(joined, _parts[i].Evaluate(values));
                    return joined;
                }

                var all = new LogicVec[_parts.Length];
                for (int i = 0; i < _parts.Length; i++)
                    all[i] = _parts[i].Evaluate(values);
                return LogicVec.Concat(all);
            }

            /// <summary>The cells of the parts joined one on the next, the first two first: a drawing of code draws it as it did.</summary>
            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (_width > 64 || !_parts[0].Lower(c, out value))
                    return false;
                for (int i = 1; i < _parts.Length; i++)
                {
                    if (!_parts[i].Lower(c, out PackedCode.Operand low))
                        return false;
                    value = c.Step(PackedOp.Concat, value.Width + low.Width, false, value, low, n: low.Width);
                }
                value = new PackedCode.Operand(value.Slot, value.Width, value.Signed && _parts.Length == 1);
                return true;
            }

            internal override int ToRtl(RtlBuilder b)
            {
                int joined = b.Of(_parts[0]);
                int width = _parts[0].Width;
                for (int i = 1; i < _parts.Length; i++)
                {
                    int low = b.Of(_parts[i]);
                    width += _parts[i].Width;
                    joined = b.Concat(joined, low, width);
                }

                return joined;
            }

            internal override bool CanFloat(Func<int, bool> floats)
            {
                foreach (Expr part in _parts)
                    if (part.CanFloat(floats))
                        return true;
                return false;
            }

            public override void CollectReads(ICollection<int> reads)
            {
                foreach (Expr part in _parts)
                    part.CollectReads(reads);
            }

            internal override void CollectCalls(ICollection<FunctionInfo> calls)
            {
                foreach (Expr part in _parts)
                    part.CollectCalls(calls);
            }

            internal override int Height
            {
                get
                {
                    int height = 0;
                    foreach (Expr part in _parts)
                        height = Math.Max(height, HeightOf(part));
                    return 1 + height;
                }
            }

            internal override BitDeps Depends(int[] first)
            {
                var parts = new BitDeps[_parts.Length];
                bool routing = true;
                for (int i = 0; i < _parts.Length; i++)
                {
                    parts[i] = _parts[i].Depends(first);
                    routing &= parts[i].Routing;
                }

                return BitDeps.Bits(_width, routing, i =>
                {
                    int k = PartAt(i);
                    return parts[k].Of(i - _lowest[k]);
                });
            }

            /// <summary>Which part bit <paramref name="bit"/> of the whole is in.</summary>
            private int PartAt(int bit)
            {
                int low = 0, high = _parts.Length - 1;
                while (low < high)
                {
                    int middle = (low + high) / 2;
                    if (_lowest[middle] <= bit)
                        high = middle;
                    else
                        low = middle + 1;
                }

                return low;
            }
        }

        /// <summary>
        /// A || of three terms or more, worked out as the terms joined one on the next by <see cref="BinaryExpr"/> were -- the
        /// same value, the same reads in the same order, the same cells, the same timing -- with every walk a loop over the
        /// terms rather than a recursion through them.
        /// </summary>
        private sealed class AnyOfExpr : Expr
        {
            private readonly Expr[] _terms;

            public AnyOfExpr(IReadOnlyList<Expr> terms)
            {
                _terms = new Expr[terms.Count];
                for (int i = 0; i < _terms.Length; i++)
                    _terms[i] = terms[i] ?? throw new ArgumentNullException(nameof(terms), "A term of a || is null.");
            }

            public override int Width => 1;

            public override LogicVec Evaluate(LogicVec[] values)
            {
                LogicVec any = _terms[0].Evaluate(values);
                for (int i = 1; i < _terms.Length; i++)
                    any = Apply(BinaryOp.LogicalOr, any, _terms[i].Evaluate(values));
                return any;
            }

            /// <summary>The cells of the terms joined one on the next, the first two first: a drawing of code draws it as it did.</summary>
            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                if (!_terms[0].Lower(c, out value))
                    return false;
                for (int i = 1; i < _terms.Length; i++)
                {
                    if (!_terms[i].Lower(c, out PackedCode.Operand term))
                        return false;
                    value = c.Step(PackedOp.LogicalOr, 1, false, value, term);
                }
                return true;
            }

            internal override int ToRtl(RtlBuilder b)
            {
                int any = b.Of(_terms[0]);
                for (int i = 1; i < _terms.Length; i++)
                    any = b.Binary(BinaryOp.LogicalOr, any, b.Of(_terms[i]), 1);
                return any;
            }

            public override void CollectReads(ICollection<int> reads)
            {
                foreach (Expr term in _terms)
                    term.CollectReads(reads);
            }

            internal override void CollectCalls(ICollection<FunctionInfo> calls)
            {
                foreach (Expr term in _terms)
                    term.CollectCalls(calls);
            }

            internal override int Height
            {
                get
                {
                    int height = 0;
                    foreach (Expr term in _terms)
                        height = Math.Max(height, HeightOf(term));
                    return 1 + height;
                }
            }

            /// <summary>As <see cref="BinaryExpr"/>'s || is, one term on the next: the value on every term, either way round.</summary>
            internal override BitDeps Depends(int[] first)
            {
                BitDeps any = _terms[0].Depends(first);
                for (int i = 1; i < _terms.Length; i++)
                {
                    BitDeps term = _terms[i].Depends(first);
                    any = BitDeps.Uniform(1, SourceSet.Union((any.Union, Sense.Positive), (term.Union, Sense.Positive)));
                }

                return any;
            }
        }

        private sealed class ReplicateExpr : Expr
        {
            internal override bool IsWiring => _a.IsWiring;
            internal override bool HasConstant => _a.HasConstant;

            private readonly Expr _a;
            private readonly int _count;

            public ReplicateExpr(Expr a, int count)
            {
                _a = a ?? throw new ArgumentNullException(nameof(a));
                if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), count, "A replication repeats at least once.");
                _count = count;
            }

            public override int Width => _a.Width * _count;
            public override LogicVec Evaluate(LogicVec[] values) => LogicVec.Replicate(_a.Evaluate(values), _count);
            internal override int ToRtl(RtlBuilder b) => b.Replicate(b.Of(_a), _count, Width);

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (Width > 64 || !_a.Lower(c, out PackedCode.Operand a))
                    return false;
                value = c.Step(PackedOp.Replicate, Width, false, a, n: a.Width, m: _count);
                return true;
            }

            public override void CollectReads(ICollection<int> reads) => _a.CollectReads(reads);

            internal override bool CanFloat(Func<int, bool> floats) => _a.CanFloat(floats);
            internal override void CollectCalls(ICollection<FunctionInfo> calls) => _a.CollectCalls(calls);

            internal override int Height => 1 + HeightOf(_a);

            internal override BitDeps Depends(int[] first)
            {
                BitDeps a = _a.Depends(first);
                int each = _a.Width;
                return BitDeps.Bits(Width, a.Routing, i => each == 0 ? SourceSet.Empty : a.Of(i % each));
            }
        }

        private sealed class SliceExpr : Expr
        {
            internal override bool IsWiring => _a.IsWiring;
            internal override bool IsSelection => _a.IsSelection;
            internal override bool HasConstant => _a.HasConstant;

            private readonly Expr _a;
            private readonly int _lowest;
            private readonly int _width;

            public SliceExpr(Expr a, int lowest, int width)
            {
                _a = a ?? throw new ArgumentNullException(nameof(a));
                _lowest = lowest;
                _width = width;
            }

            public override int Width => _width;
            public override LogicVec Evaluate(LogicVec[] values) => _a.Evaluate(values).Slice(_lowest, _width);
            internal override int ToRtl(RtlBuilder b) => b.Slice(b.Of(_a), _lowest, _width);

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (_width > 64)
                    return false;
                if (_a.Width > 64)
                    return _a.TryRead(out SignalId wide) && c.SliceOfWide(wide.Index, _lowest, _width, out value);
                if (_lowest < 0 || _lowest + _width > _a.Width || !_a.Lower(c, out PackedCode.Operand a))
                    return false;
                value = c.Step(PackedOp.Slice, _width, false, a, n: _lowest);
                return true;
            }


            internal override bool CanFloat(Func<int, bool> floats) => _a.CanFloat(floats);
            public override void CollectReads(ICollection<int> reads) => _a.CollectReads(reads);
            internal override void CollectCalls(ICollection<FunctionInfo> calls) => _a.CollectCalls(calls);

            internal override int Height => 1 + HeightOf(_a);

            internal override BitDeps Depends(int[] first)
            {
                BitDeps a = _a.Depends(first);
                return BitDeps.Bits(_width, a.Routing, i => a.Of(_lowest + i));
            }
        }

        private sealed class BitExpr : Expr
        {
            // A bit chosen by a signal is a multiplexer; one chosen by a constant is a wire.
            internal override bool IsWiring => _a.IsWiring && _index.TryConstant(out _);
            internal override bool IsSelection => _a.IsSelection && _index.TryConstant(out _);
            internal override bool HasConstant => _a.HasConstant;

            private readonly Expr _a;
            private readonly Expr _index;

            public BitExpr(Expr a, Expr index)
            {
                _a = a ?? throw new ArgumentNullException(nameof(a));
                _index = index ?? throw new ArgumentNullException(nameof(index));
            }

            public override int Width => 1;
            public override LogicVec Evaluate(LogicVec[] values) => _a.Evaluate(values).Bit(_index.Evaluate(values));

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (!_a.Lower(c, out PackedCode.Operand a) || !_index.Lower(c, out PackedCode.Operand at))
                    return false;
                value = c.Step(PackedOp.Bit, 1, false, a, at, n: a.Width, m: at.Width, indexSigned: at.Signed);
                return true;
            }

            internal override int ToRtl(RtlBuilder b)
            {
                int a = b.Of(_a);
                return b.BitOf(a, b.Of(_index));
            }

            internal override bool CanFloat(Func<int, bool> floats) => _a.CanFloat(floats);

            public override void CollectReads(ICollection<int> reads)
            {
                _a.CollectReads(reads);
                _index.CollectReads(reads);
            }

            internal override void CollectCalls(ICollection<FunctionInfo> calls)
            {
                _a.CollectCalls(calls);
                _index.CollectCalls(calls);
            }

            internal override int Height => 1 + Math.Max(HeightOf(_a), HeightOf(_index));

            /// <summary>The bit an index picks: any bit of the value the same way round, and the index either way.</summary>
            internal override BitDeps Depends(int[] first) =>
                BitDeps.Uniform(1, SourceSet.Union((_a.Depends(first).Union, Sense.Positive), (_index.Depends(first).Union, Sense.Either)));
        }

        private sealed class PartExpr : Expr
        {
            internal override bool IsWiring => _a.IsWiring && _offset.TryConstant(out _);
            internal override bool IsSelection => _a.IsSelection && _offset.TryConstant(out _);
            internal override bool HasConstant => _a.HasConstant;

            private readonly Expr _a;
            private readonly Expr _offset;
            private readonly int _step;
            private readonly int _width;
            private readonly LogicVec _unknown;

            internal override bool CanFloat(Func<int, bool> floats) => _a.CanFloat(floats);

            public PartExpr(Expr a, Expr offset, int step, int width)
            {
                if (step < 1)
                    throw new ArgumentOutOfRangeException(nameof(step), step, "A step is at least one bit.");

                _a = a ?? throw new ArgumentNullException(nameof(a));
                _offset = offset ?? throw new ArgumentNullException(nameof(offset));
                _step = step;
                _width = width;
                _unknown = LogicVec.AllX(width);
            }

            public override int Width => _width;

            public override LogicVec Evaluate(LogicVec[] values) =>
                TryOffset(_offset.Evaluate(values), out long at) ? PartAt(_a.Evaluate(values), at, _step, _width, _unknown) : _unknown;

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (_width > 64 || !_a.Lower(c, out PackedCode.Operand a) || !_offset.Lower(c, out PackedCode.Operand at))
                    return false;
                value = c.Step(PackedOp.Part, _width, false, a, at, new PackedCode.Operand(_step, 0, false), n: a.Width, m: at.Width, indexSigned: at.Signed);
                return true;
            }

            internal override int ToRtl(RtlBuilder b)
            {
                int a = b.Of(_a);
                return b.PartOf(a, b.Of(_offset), _step, _width);
            }

            public override void CollectReads(ICollection<int> reads)
            {
                _a.CollectReads(reads);
                _offset.CollectReads(reads);
            }

            internal override void CollectCalls(ICollection<FunctionInfo> calls)
            {
                _a.CollectCalls(calls);
                _offset.CollectCalls(calls);
            }

            internal override int Height => 1 + Math.Max(HeightOf(_a), HeightOf(_offset));

            internal override BitDeps Depends(int[] first) =>
                BitDeps.Uniform(_width, SourceSet.Union((_a.Depends(first).Union, Sense.Positive), (_offset.Depends(first).Union, Sense.Either)));
        }

        private sealed class ConditionalExpr : Expr
        {
            private readonly Expr _condition;
            private readonly Expr _whenTrue;
            private readonly Expr _whenFalse;

            /// <summary>The signedness both choices are worked out at, the context's; null where it is not known.</summary>
            private readonly bool? _signed;

            /// <summary>Whether each choice calls a function, which a condition known to pass it over must not run.</summary>
            private readonly bool _trueCalls, _falseCalls;

            public ConditionalExpr(Expr condition, Expr whenTrue, Expr whenFalse, bool? signed)
            {
                _condition = condition ?? throw new ArgumentNullException(nameof(condition));
                _whenTrue = whenTrue ?? throw new ArgumentNullException(nameof(whenTrue));
                _whenFalse = whenFalse ?? throw new ArgumentNullException(nameof(whenFalse));
                _signed = signed;

                if (signed.HasValue)
                {
                    var calls = new List<FunctionInfo>();
                    whenTrue.CollectCalls(calls);
                    _trueCalls = calls.Count > 0;
                    calls.Clear();
                    whenFalse.CollectCalls(calls);
                    _falseCalls = calls.Count > 0;
                }
            }

            public override int Width => Math.Max(_whenTrue.Width, _whenFalse.Width);

            /// <summary>
            /// A known condition gives its choice without working out the other (IEEE 1800, 11.4.11) where the other calls a
            /// function -- which would run, and a recursion whose base case is a ?: would never reach it (the 16d sweep,
            /// engine-2). Elsewhere both are worked out, which gives the same value. An x or z condition works out both.
            /// </summary>
            public override LogicVec Evaluate(LogicVec[] values)
            {
                LogicVec condition = _condition.Evaluate(values);
                if (_trueCalls || _falseCalls)
                {
                    Logic4 truth = LogicVec.Truth(condition);
                    if (truth == Logic4.One && _falseCalls)
                        return Chosen(_whenTrue.Evaluate(values));
                    if (truth == Logic4.Zero && _trueCalls)
                        return Chosen(_whenFalse.Evaluate(values));
                }

                return LogicVec.Conditional(condition, _whenTrue.Evaluate(values), _whenFalse.Evaluate(values));
            }

            /// <summary>The choice as <see cref="LogicVec.Conditional"/> gives it: at the wider width, signed only if both are.</summary>
            private LogicVec Chosen(LogicVec value)
            {
                bool signed = value.IsSigned && _signed.Value;
                value = value.Extend(Width, signed);
                return value.IsSigned == signed ? value : signed ? value.AsSigned() : value.AsUnsigned();
            }

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (!_condition.Lower(c, out PackedCode.Operand condition) || !_whenTrue.Lower(c, out PackedCode.Operand whenTrue) ||
                    !_whenFalse.Lower(c, out PackedCode.Operand whenFalse))
                    return false;
                bool signed = c.Align(ref whenTrue, ref whenFalse);
                value = c.Step(PackedOp.Select, whenTrue.Width, signed, whenTrue, whenFalse, condition);
                return true;
            }

            internal override int ToRtl(RtlBuilder b)
            {
                int condition = b.Of(_condition);
                int whenTrue = b.Of(_whenTrue);
                return b.Mux(condition, whenTrue, b.Of(_whenFalse), Width);
            }

            public override void CollectReads(ICollection<int> reads)
            {
                _condition.CollectReads(reads);
                _whenTrue.CollectReads(reads);
                _whenFalse.CollectReads(reads);
            }

            internal override void CollectCalls(ICollection<FunctionInfo> calls)
            {
                _condition.CollectCalls(calls);
                _whenTrue.CollectCalls(calls);
                _whenFalse.CollectCalls(calls);
            }

            internal override int Height => 1 + Math.Max(HeightOf(_condition), Math.Max(HeightOf(_whenTrue), HeightOf(_whenFalse)));

            internal override bool CanFloat(Func<int, bool> floats) => _whenTrue.CanFloat(floats) || _whenFalse.CanFloat(floats);

            /// <summary>Each bit of either side the same way round, and the condition, either way, under every bit.</summary>
            internal override BitDeps Depends(int[] first)
            {
                SourceSet condition = _condition.Depends(first).Union;
                BitDeps t = _whenTrue.Depends(first), f = _whenFalse.Depends(first);
                return BitDeps.Bits(Width, routing: false, i => SourceSet.Union((t.Of(i), Sense.Positive), (f.Of(i), Sense.Positive), (condition, Sense.Either)));
            }

            internal override bool HoldsSomewhere(int[] first, int held) =>
                IsHold(_whenTrue, first, held) || IsHold(_whenFalse, first, held)
                || _whenTrue.HoldsSomewhere(first, held) || _whenFalse.HoldsSomewhere(first, held);

            /// <summary>
            /// The same, an arm that is the register's hold adding nothing, one inside an arm found as deep as it is; and the
            /// condition of a ?: on the way to a hold a gate rather than data, as an enable's if is.
            /// </summary>
            internal override BitDeps DependsHolding(int[] first, int held, ICollection<int> gates)
            {
                BitDeps t = IsHold(_whenTrue, first, held) ? null : _whenTrue.DependsHolding(first, held, gates);
                BitDeps f = IsHold(_whenFalse, first, held) ? null : _whenFalse.DependsHolding(first, held, gates);
                if (HoldsSomewhere(first, held))
                {
                    _condition.CollectReads(gates);
                    return BitDeps.Bits(Width, routing: false, i => SourceSet.Union(
                        (t?.Of(i) ?? SourceSet.Empty, Sense.Positive), (f?.Of(i) ?? SourceSet.Empty, Sense.Positive)));
                }

                SourceSet condition = _condition.Depends(first).Union;
                return BitDeps.Bits(Width, routing: false, i => SourceSet.Union(
                    (t.Of(i), Sense.Positive), (f.Of(i), Sense.Positive), (condition, Sense.Either)));
            }
        }

        private sealed class ResizeExpr : Expr
        {
            internal override bool IsWiring => _a.IsWiring;
            internal override bool IsSelection => _a.IsSelection;
            // Widened with 0s, its top bits are constants; widened by its sign, they are its top bit again.
            internal override bool HasConstant => _a.HasConstant || (_width > _a.Width && !_signExtend);

            private readonly Expr _a;
            private readonly int _width;
            private readonly bool _signExtend;

            public ResizeExpr(Expr a, int width, bool signExtend)
            {
                _a = a ?? throw new ArgumentNullException(nameof(a));
                _width = width;
                _signExtend = signExtend;
            }

            public override int Width => _width;
            public override LogicVec Evaluate(LogicVec[] values) => _a.Evaluate(values).Extend(_width, _signExtend);
            internal override int ToRtl(RtlBuilder b) => b.Resize(b.Of(_a), _width, _signExtend);

            internal override bool Lower(PackedCode c, out PackedCode.Operand value)
            {
                value = default;
                if (_width > 64 || !_a.Lower(c, out value))
                    return false;
                value = c.Extend(value, _width, _signExtend);
                return true;
            }

            public override void CollectReads(ICollection<int> reads) => _a.CollectReads(reads);
            internal override void CollectCalls(ICollection<FunctionInfo> calls) => _a.CollectCalls(calls);

            internal override int Height => 1 + HeightOf(_a);

            internal override bool CanFloat(Func<int, bool> floats) => _a.CanFloat(floats);

            /// <summary>Widened, the bits above are the top bit again when the sign is extended, and nothing otherwise.</summary>
            internal override BitDeps Depends(int[] first)
            {
                BitDeps a = _a.Depends(first);
                int top = _a.Width - 1;
                return BitDeps.Bits(_width, a.Routing, i => i <= top ? a.Of(i) : _signExtend ? a.Of(top) : SourceSet.Empty);
            }
        }
    }
}
