using System;

namespace BitSorter.SystemVerilog
{
    /// <summary>What a wire reads when more than one thing drives it.</summary>
    public readonly partial struct LogicVec
    {
        /// <summary>
        /// Two drivers of one <c>wire</c>, resolved bit by bit (IEEE 1800, 6.6.1): a driver that is z
        /// gives way to the other; two that agree give their value; two that disagree give x. 0
        /// against 1 is the course's "two drivers on a net" mistake, and it reads x.
        /// </summary>
        /// <remarks>
        /// Only for nets. A variable -- anything declared <c>logic</c> -- may have one continuous
        /// driver at most (IEEE 1800, 6.5), and Icarus refuses to compile two (Docs/oracle-notes.md).
        /// Strengths are not modelled: every driver drives at full strength, as every one the course
        /// writes does.
        /// </remarks>
        public static LogicVec ResolveWire(LogicVec p, LogicVec q)
        {
            Require(p);
            Require(q);

            int width = Math.Max(p._width, q._width);
            p = p.Extend(width, false);
            q = q.Extend(width, false);

            if (width <= 64)
            {
                ResolveWord(p._a, p._b, q._a, q._b, out ulong ra, out ulong rb);
                return new LogicVec(width, false, ra, rb);
            }

            int n = WordsFor(width);
            ulong[] planes = NewPlanes(width);
            for (int i = 0; i < n; i++)
                ResolveWord(p._wide[i], p._wide[n + i], q._wide[i], q._wide[n + i], out planes[i], out planes[n + i]);

            return new LogicVec(width, false, planes);
        }

        /// <summary>
        /// A value put together from the pieces that drive its bits, one after another in the same words: a bus of 800 bits, a
        /// gate to each, was made afresh for each gate, all its bits copied one at a time, each time any one of them changed.
        /// </summary>
        public sealed class Pieces
        {
            private readonly int _width, _words;

            /// <summary>The a-plane's words and then the b-plane's, as a wide value keeps them; null once a value has them.</summary>
            private ulong[] _planes;

            /// <summary>Every bit <paramref name="undriven"/> until a piece reaches it.</summary>
            public Pieces(Logic4 undriven, int width)
            {
                CheckWidth(width);
                _width = width;
                _words = WordsFor(width);
                _planes = NewPlanes(width);
                for (int i = 0; i < _words; i++)
                {
                    _planes[i] = ((int)undriven & 1) != 0 ? ulong.MaxValue : 0UL;
                    _planes[_words + i] = ((int)undriven & 2) != 0 ? ulong.MaxValue : 0UL;
                }
            }

            /// <summary><paramref name="part"/> in place of the bits from <paramref name="lowest"/>, as a variable's slice is.</summary>
            public void Put(int lowest, LogicVec part) => Take(lowest, part, false);

            /// <summary><paramref name="part"/> resolved with what drives the bits from <paramref name="lowest"/> so far (<see cref="ResolveWire"/>).</summary>
            public void Resolve(int lowest, LogicVec part) => Take(lowest, part, true);

            /// <summary>What the pieces make, unsigned. The last thing asked: the value keeps the words, and is never written again.</summary>
            public LogicVec ToValue()
            {
                ulong[] planes = _planes;
                _planes = null;
                return _width <= 64 ? new LogicVec(_width, false, planes[0], planes[1]) : new LogicVec(_width, false, planes);
            }

            /// <summary>What the pieces make so far, unsigned, in words of its own: more may be put in after.</summary>
            public LogicVec Copy() =>
                _width <= 64 ? new LogicVec(_width, false, _planes[0], _planes[1]) : new LogicVec(_width, false, (ulong[])_planes.Clone());

            private void Take(int lowest, LogicVec part, bool resolve)
            {
                Require(part);
                if (lowest < 0 || part._width > _width - lowest)
                    throw new ArgumentOutOfRangeException(nameof(lowest), "a piece must lie inside the value it is a piece of");

                for (int done = 0; done < part._width;)
                {
                    int at = lowest + done, word = at >> 6, shift = at & 63, from = done >> 6, skip = done & 63;
                    int count = Math.Min(part._width - done, Math.Min(64 - shift, 64 - skip));
                    ulong here = Mask64(count) << shift;
                    ulong qa = part.AWord(from) >> skip << shift & here, qb = part.BWord(from) >> skip << shift & here;
                    if (resolve)
                    {
                        // z everywhere else, which leaves what is there as it is.
                        ResolveWord(_planes[word], _planes[_words + word], qa, qb | ~here, out _planes[word], out _planes[_words + word]);
                    }
                    else
                    {
                        _planes[word] = _planes[word] & ~here | qa;
                        _planes[_words + word] = _planes[_words + word] & ~here | qb;
                    }
                    done += count;
                }
            }
        }

        private static void ResolveWord(ulong pa, ulong pb, ulong qa, ulong qb, out ulong ra, out ulong rb)
        {
            ulong pz = ~pa & pb, qz = ~qa & qb;
            ulong same = ~((pa ^ qa) | (pb ^ qb));

            ulong takeQ = pz;                       // p is z: q's bit, whatever it is
            ulong takeP = ~pz & (qz | same);        // q is z, or they agree: p's bit
            ulong clash = ~pz & ~qz & ~same;        // two values that disagree

            ra = (takeQ & qa) | (takeP & pa) | clash;
            rb = (takeQ & qb) | (takeP & pb) | clash;
        }
    }
}
