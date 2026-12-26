using System;
using BitSorter.SystemVerilog;
using NUnit.Framework;

namespace BitSorter.Sim.Tests
{
    /// <summary>
    /// Drivers of part of a signal: <c>assign y[3] = a;</c>, a gate whose output is one bit of a
    /// vector, and a module output connected to part of one -- what the course writes in its
    /// exam questions and what flattening a hierarchy produces.
    /// </summary>
    public class SliceDriverTests
    {
        private static LogicVec B(string bits) => LogicVec.FromBinary(bits);

        private static string At(Simulator sim, SignalId signal) => sim.Value(signal).Format(Radix.Binary);

        [Test]
        public void SlicesOfAWire_EachDriveTheirOwnBits_AndTheRestIsUndriven()
        {
            var b = new NetlistBuilder();
            SignalId a = b.Variable("a"), c = b.Variable("c"), y = b.Net("y", 4);
            b.AssignSlice(y, 0, 1, b.Read(a), Delay.Of(1));
            b.AssignSlice(y, 2, 1, b.Read(c), Delay.Of(2));

            var sim = new Simulator(b.Build(), new Stimulus().Set(0, a, Logic4.One).Set(0, c, Logic4.Zero));

            sim.RunTo(0);
            Assert.AreEqual("zxzx", At(sim, y), "before their delays, each driven bit is x and the others are z");
            sim.RunTo(1);
            Assert.AreEqual("zxz1", At(sim, y));
            sim.RunTo(2);
            Assert.AreEqual("z0z1", At(sim, y));
        }

        [Test]
        public void SlicesOfAVariable_Compose_AndABitNoDriverReachesIsX()
        {
            var b = new NetlistBuilder();
            SignalId lo = b.Variable("lo", 2), hi = b.Variable("hi"), z = b.Variable("z", 4);
            b.AssignSlice(z, 0, 2, b.Read(lo), Delay.Zero);
            b.AssignSlice(z, 3, 1, b.Read(hi), Delay.Zero);

            var sim = new Simulator(b.Build(), new Stimulus().Set(0, lo, B("10")).Set(0, hi, Logic4.One));
            sim.RunTo(0);

            Assert.AreEqual("1x10", At(sim, z), "assign z[3] = hi; assign z[1:0] = lo; and nothing drives z[2]");
        }

        [Test]
        public void OverlappingSlicesOfAVariable_AreRefused_AndSaySoByBit()
        {
            var b = new NetlistBuilder();
            SignalId a = b.Variable("a", 2), z = b.Variable("z", 4);
            b.AssignSlice(z, 0, 2, b.Read(a), Delay.Zero);

            var e = Assert.Throws<InvalidOperationException>(() => b.AssignSlice(z, 1, 2, b.Read(a), Delay.Zero));
            StringAssert.Contains("bit 1", e.Message);
            StringAssert.Contains("wire", e.Message, "and it says the way out");
        }

        [Test]
        public void OverlappingSlicesOfAWire_Resolve_BitByBit()
        {
            var b = new NetlistBuilder();
            SignalId p = b.Variable("p", 2), q = b.Variable("q", 2), w = b.Net("w", 3);
            b.AssignSlice(w, 0, 2, b.Read(p), Delay.Zero);
            b.AssignSlice(w, 1, 2, b.Read(q), Delay.Zero);

            var sim = new Simulator(b.Build(), new Stimulus().Set(0, p, B("01")).Set(0, q, B("10")));
            sim.RunTo(0);

            // w[0] = p[0] = 1; w[1] = p[1] = 0 against q[0] = 0, agreeing; w[2] = q[1] = 1.
            Assert.AreEqual("101", At(sim, w));
        }

        [Test]
        public void AGate_ReadsBitsOfVectors_AndDrivesOneBitOfAnother()
        {
            var b = new NetlistBuilder();
            SignalId bus = b.Variable("bus", 2), sel = b.Variable("sel"), y = b.Variable("y", 3);
            b.Gate(GateKind.And, "a1", y, 2, Delay.Of(2), Expr.Slice(b.Read(bus), 0, 1), b.Read(sel));

            var sim = new Simulator(b.Build(), new Stimulus().Set(0, bus, B("01")).Set(0, sel, Logic4.One).Set(5, bus, B("10")));

            sim.RunTo(2);
            Assert.AreEqual("1xx", At(sim, y), "and a1 (y[2], bus[0], sel): 1 after its delay; y[1:0] have no driver");
            sim.RunTo(7);
            Assert.AreEqual("0xx", At(sim, y), "bus[0] fell at 5");
        }

        [Test]
        public void ASliceDriver_StillHasInertialDelay()
        {
            var b = new NetlistBuilder();
            SignalId a = b.Variable("a"), w = b.Net("w", 2);
            b.AssignSlice(w, 1, 1, b.Read(a), Delay.Of(3));

            var sim = new Simulator(b.Build(), new Stimulus().Set(0, a, Logic4.Zero).Set(10, a, Logic4.One).Set(11, a, Logic4.Zero));
            sim.RunTo(20);

            Assert.AreEqual("0z", At(sim, w), "a 1-unit pulse into a 3-unit delay is swallowed");

            bool swallowed = false;
            for (int i = 0; i < sim.History.TransitionCount; i++)
                swallowed |= sim.History.TransitionAt(i).Outcome == TransitionOutcome.Swallowed;
            Assert.IsTrue(swallowed, "and the history says so");
        }

        [Test]
        public void ASliceOutsideItsTarget_IsRefused()
        {
            var b = new NetlistBuilder();
            SignalId a = b.Variable("a"), w = b.Net("w", 2);
            Assert.Throws<ArgumentOutOfRangeException>(() => b.AssignSlice(w, 2, 1, b.Read(a), Delay.Zero));
        }

        [Test]
        public void AGateInputWiderThanOneBit_IsRefused()
        {
            var b = new NetlistBuilder();
            SignalId bus = b.Variable("bus", 2), y = b.Net("y");
            Assert.Throws<ArgumentException>(() => b.Gate(GateKind.Not, "n", y, 0, Delay.Zero, b.Read(bus)));
        }

        /// <summary>
        /// A carry that ripples down a wide bus, a gate to each bit of it: every change made the bus again once for each gate,
        /// all its bits copied each time, and a 4,000-gate adder took fifteen seconds to run once as it was imported (2026-12-25).
        /// </summary>
        [TestCase(SignalKind.Net)]
        [TestCase(SignalKind.Variable)]
        public void AWideBus_AGateToEachBit_IsPutTogetherOnceAChange(SignalKind kind)
        {
            const int width = 512;
            var b = new NetlistBuilder();
            SignalId a = b.Variable("a"), y = kind == SignalKind.Net ? b.Net("y", width) : b.Variable("y", width);
            b.AssignSlice(y, 0, 1, b.Read(a), Delay.Of(1));
            for (int i = 1; i < width; i++)
                b.AssignSlice(y, i, 1, Expr.Slice(b.Read(y), i - 1, 1), Delay.Of(1));
            Design design = b.Build();

            long before = GC.GetAllocatedBytesForCurrentThread();
            var sim = new Simulator(design, new Stimulus().Set(0, a, Logic4.One));
            sim.RunTo(width / 2);
            Assert.AreEqual(new string('x', width / 2) + new string('1', width / 2), At(sim, y), "the 1 half way along it");
            sim.RunTo(width);
            long made = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreEqual(new string('1', width), At(sim, y));
            TestContext.WriteLine($"{made / 1024.0 / 1024.0:F1} MB");
            Assert.Less(made, 8L << 20, "what the run makes");
        }

        /// <summary>
        /// The bits of a bus over 64 wide, put together as each driver changes: a driver of a few of them, one of more than 64,
        /// and bits nothing drives. The first is a pair of words in the engine and the second is not.
        /// </summary>
        [TestCase(SignalKind.Net, 'z')]
        [TestCase(SignalKind.Variable, 'x')]
        public void AWideBus_DrivenInPieces_WideAndNarrow_HoldsEachInItsPlace(SignalKind kind, char undriven)
        {
            var b = new NetlistBuilder();
            SignalId wide = b.Variable("wide", 70), few = b.Variable("few", 5);
            SignalId y = kind == SignalKind.Net ? b.Net("y", 130) : b.Variable("y", 130);
            b.AssignSlice(y, 3, 70, b.Read(wide), Delay.Zero);
            b.AssignSlice(y, 80, 5, b.Read(few), Delay.Of(2));

            string first = "1" + new string('0', 68) + "z", second = new string('1', 35) + new string('0', 34) + "x";
            var sim = new Simulator(b.Build(), new Stimulus().Set(0, wide, B(first)).Set(0, few, B("10011")).Set(5, wide, B(second)).Set(9, few, B("0x1z0")));
            string Whole(string fewBits, string wideBits) => new string(undriven, 45) + fewBits + new string(undriven, 7) + wideBits + new string(undriven, 3);

            sim.RunTo(0);
            Assert.AreEqual(Whole("xxxxx", first), At(sim, y));
            sim.RunTo(2);
            Assert.AreEqual(Whole("10011", first), At(sim, y));
            sim.RunTo(5);
            Assert.AreEqual(Whole("10011", second), At(sim, y));
            sim.RunTo(11);
            Assert.AreEqual(Whole("0x1z0", second), At(sim, y));
        }
    }
}
