using System;

namespace BitSorter.SystemVerilog
{
    // The planes of a value as words, for an engine that keeps values of up to 64 bits as two words of its own.
    public readonly partial struct LogicVec
    {
        /// <summary>The low 64 bits of the a-plane: a known bit's value.</summary>
        public ulong LowA => _wide == null ? _a : _wide[0];

        /// <summary>The low 64 bits of the b-plane: whether a bit is unknown.</summary>
        public ulong LowB => _wide == null ? _b : _wide[Words];

        /// <summary>A value of 1 to 64 bits from its planes. Bits above the width are dropped.</summary>
        public static LogicVec FromPlanes(int width, bool signed, ulong a, ulong b)
        {
            if (width < 1 || width > 64)
                throw new ArgumentOutOfRangeException(nameof(width), width, "Two words hold 1 to 64 bits.");
            return new LogicVec(width, signed, a, b);
        }

        /// <summary>The low <paramref name="width"/> bits of a word, for a width of 1 to 64.</summary>
        public static ulong LowMask(int width) => width >= 64 ? ulong.MaxValue : (1UL << width) - 1;

        /// <summary>How many bits of a word are 1.</summary>
        public static int Ones(ulong word) => PopCount(word);

        /// <summary>Two drivers of one wire, word by word, as <see cref="ResolveWire"/> has it.</summary>
        public static void ResolvePlanes(ulong pa, ulong pb, ulong qa, ulong qb, out ulong a, out ulong b) => ResolveWord(pa, pb, qa, qb, out a, out b);

        /// <summary>The 64 bits of each plane from <paramref name="lowest"/>, 0 past the width's words.</summary>
        public void ReadBits(int lowest, out ulong a, out ulong b)
        {
            a = ReadWord(lowest, isB: false);
            b = ReadWord(lowest, isB: true);
        }
    }
}
