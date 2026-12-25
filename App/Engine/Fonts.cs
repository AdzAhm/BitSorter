using System;
using System.Collections.Generic;

namespace UnityEngine
{
    /// <summary>A typeface read from its TrueType file: what a line of it measures, before the page draws a letter.</summary>
    public sealed class Font : Object
    {
        private static int _numbers;

        /// <summary>The number the page knows it by.</summary>
        public readonly int Number = ++_numbers;

        private readonly byte[] _file;
        private readonly Dictionary<string, int> _tables = new Dictionary<string, int>();
        private readonly Dictionary<int, int> _glyphs = new Dictionary<int, int>();
        private readonly int _units, _wide;
        private readonly bool _longPlaces;

        /// <summary>Over the baseline, under it (below nought) and from line to line, for a size of one.</summary>
        public float Ascent { get; }
        public float Descent { get; }
        public float LineHeight { get; }

        public Font(string name, byte[] file)
        {
            this.name = name;
            _file = file;
            int count = U16(4);
            for (int i = 0; i < count; i++)
            {
                int at = 12 + i * 16;
                _tables[new string(new[] { (char)file[at], (char)file[at + 1], (char)file[at + 2], (char)file[at + 3] })] = (int)U32(at + 8);
            }
            int head = _tables["head"], across = _tables["hhea"];
            _units = U16(head + 18);
            _longPlaces = S16(head + 50) != 0;
            Ascent = S16(across + 4) / (float)_units;
            Descent = S16(across + 6) / (float)_units;
            LineHeight = Ascent - Descent + S16(across + 8) / (float)_units;
            _wide = U16(across + 34);
            ReadLetters();
        }

        private int U16(int at) => (_file[at] << 8) | _file[at + 1];
        private int S16(int at) => (short)U16(at);
        private uint U32(int at) => ((uint)U16(at) << 16) | (uint)U16(at + 2);

        private void ReadLetters()
        {
            int map = _tables["cmap"], count = U16(map + 2);
            for (int i = 0; i < count; i++)
            {
                int at = map + (int)U32(map + 4 + i * 8 + 4);
                if (U16(at) != 4)
                    continue;
                int parts = U16(at + 6) / 2, ends = at + 14, starts = ends + parts * 2 + 2, deltas = starts + parts * 2, offsets = deltas + parts * 2;
                for (int p = 0; p < parts; p++)
                {
                    int from = U16(starts + p * 2), to = U16(ends + p * 2), offset = U16(offsets + p * 2);
                    for (int c = from; c <= to && c != 0xFFFF; c++)
                    {
                        int glyph = offset == 0 ? c : U16(offsets + p * 2 + offset + (c - from) * 2);
                        if (offset == 0 || glyph != 0)
                            glyph = (glyph + U16(deltas + p * 2)) & 0xFFFF;
                        if (glyph != 0)
                            _glyphs[c] = glyph;
                    }
                }
                return;
            }
        }

        public bool Has(char c) => _glyphs.ContainsKey(c);

        /// <summary>How far a letter moves the pen, for a size of one; one the face does not have is as wide as its mark for that.</summary>
        public float Advance(char c)
        {
            if (c < 128)
            {
                _quick ??= new float[128];
                if (_quick[c] == 0f)
                    _quick[c] = Measure(c) + 1f;   // kept one more than it is, so nought says not yet measured
                return _quick[c] - 1f;
            }
            return Measure(c);
        }

        private float[] _quick;

        private float Measure(char c)
        {
            if (c == '\n' || c == '\r' || c == '\u200B')
                return 0f;
            _glyphs.TryGetValue(c == '\u00A0' ? ' ' : c, out int glyph);
            return U16(_tables["hmtx"] + Math.Min(glyph, _wide - 1) * 4) / (float)_units;
        }

        /// <summary>How far a letter's ink goes down and up from the baseline, for a size of one; false for one with none.</summary>
        public bool Ink(char c, out float low, out float high)
        {
            low = high = 0f;
            if (!_tables.TryGetValue("glyf", out int shapes))
                return false;
            _glyphs.TryGetValue(c, out int glyph);
            int places = _tables["loca"];
            long at = _longPlaces ? U32(places + glyph * 4) : U16(places + glyph * 2) * 2L;
            long next = _longPlaces ? U32(places + glyph * 4 + 4) : U16(places + glyph * 2 + 2) * 2L;
            if (next <= at)
                return false;
            low = S16(shapes + (int)at + 4) / (float)_units;
            high = S16(shapes + (int)at + 8) / (float)_units;
            return true;
        }

        public float Width(string text, float size)
        {
            float width = 0f;
            foreach (char c in text)
                width += Advance(c);
            return width * size;
        }
    }
}
