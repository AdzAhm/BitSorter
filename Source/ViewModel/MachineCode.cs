using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BitSorter.ViewModel
{
    /// <summary>One instruction of a student's own program: its word, where it stands, and what it says.</summary>
    public readonly struct MachineWord
    {
        public MachineWord(uint word, uint address, string trouble, bool added)
        {
            Word = word;
            Address = address;
            Trouble = trouble;
            Added = added;
        }

        public uint Word { get; }

        /// <summary>Its byte address, the first instruction's 0.</summary>
        public uint Address { get; }

        /// <summary>The word read back as an instruction.</summary>
        public string Text => RiscVText.Of(Word, Address);

        /// <summary>What the processors do with it that its author may not expect, or null.</summary>
        public string Trouble { get; }

        /// <summary>Whether BitSorter put it there: the jump to itself that ends a program with none.</summary>
        public bool Added { get; }
    }

    /// <summary>
    /// A student's own machine code for a processor sample (Ahmad, 2026-12-25): text pasted or opened from a file, read as the
    /// words of a program. A word is 8 hex digits, with or without <c>0x</c>, or 32 binary ones; <c>//</c>, <c>#</c> and <c>;</c>
    /// begin a comment; and a disassembler's line -- an address, a colon, the word, the instruction in words -- gives its word.
    /// Already assembled: an assembler is out of BitSorter's scope (CLAUDE.md, "Syllabus scope").
    /// </summary>
    /// <remarks>
    /// **A word is all its digits.** <c>$readmemh</c> takes a short one and fills it with zeros, so a digit lost in copying would
    /// run as another instruction without a word said.
    /// </remarks>
    public sealed class MachineCode
    {
        /// <summary>The words an instruction memory holds.</summary>
        public const int Most = 1024;

        /// <summary><c>jal zero, 0</c>, a jump to itself: how a program says it is done.</summary>
        public const uint End = 0x0000006f;

        private readonly List<MachineWord> _words = new List<MachineWord>();

        private MachineCode() { }

        /// <summary>The program, in order, with a jump to itself somewhere in it to end on.</summary>
        public IReadOnlyList<MachineWord> Words => _words;

        /// <summary>How many of the words were given, and how many of those the processors do not run as written.</summary>
        public int Given { get; private set; }

        /// <inheritdoc cref="Given"/>
        public int Troubled { get; private set; }

        /// <summary>What is wrong with the text, with its line; null for a program that can be run.</summary>
        public string Error { get; private set; }

        /// <summary>The line <see cref="Error"/> is on, from 1; 0 for none.</summary>
        public int ErrorLine { get; private set; }

        /// <summary>The program as <c>$readmemh</c> reads it, the student's comments kept; null while there is an error.</summary>
        public string Image { get; private set; }

        /// <summary>Reads <paramref name="text"/>.</summary>
        public static MachineCode Read(string text)
        {
            var code = new MachineCode();
            var image = new StringBuilder();
            string[] lines = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF').Split('\n');
            for (int i = 0; i < lines.Length; i++)
                if (!code.ReadLine(lines[i], i + 1, image))
                    return code;

            if (code._words.Count == 0)
                return code.Wrong(0, "Paste a program, or open a file of one: an instruction a line, 8 hex digits each.");
            code.Given = code._words.Count;
            if (!code._words.Exists(w => w.Word == End))   // a program may end before its functions, so anywhere
            {
                if (code._words.Count == Most)
                    return code.Wrong(0, $"The program fills all {Most} words and has no jump to itself, 0000006f, to end on.");
                code._words.Add(new MachineWord(End, 4u * (uint)code._words.Count, null, true));
                Trim(image).Append('\n').Append(Hex(End)).Append("  // the end, added by BitSorter: a jump to itself");
            }
            code.Image = Trim(image).Append('\n').ToString();
            return code;
        }

        /// <summary><paramref name="image"/> without the empty lines at its end.</summary>
        private static StringBuilder Trim(StringBuilder image)
        {
            while (image.Length > 0 && image[image.Length - 1] == '\n')
                image.Length--;
            return image;
        }

        private MachineCode Wrong(int line, string why)
        {
            ErrorLine = line;
            Error = line > 0 ? $"Line {line.ToString(CultureInfo.InvariantCulture)}: {why}" : why;
            return this;
        }

        /// <summary>One line read into words, and written to <paramref name="image"/>; false once something in it is wrong.</summary>
        private bool ReadLine(string line, int number, StringBuilder image)
        {
            int cut = CommentStart(line, out int marks);
            string comment = cut < 0 ? "" : line.Substring(cut + marks).Trim();
            string[] parts = (cut < 0 ? line : line.Substring(0, cut)).Split(new[] { ' ', '\t', ',', '\u00a0' }, StringSplitOptions.RemoveEmptyEntries);
            int count = parts.Length, from = 0;

            // A disassembler's: "00000000 <main>:" names a place, and "   4:  00100293  addi t0, zero, 1" is one word.
            if (count > 1 && parts[count - 1].EndsWith(">:", StringComparison.Ordinal) && IsHex(parts[0]))
                return true;
            if (count > 1 && parts[0].Length > 1 && parts[0][parts[0].Length - 1] == ':' && IsHex(parts[0].Substring(0, parts[0].Length - 1)))
            {
                from = 1;
                count = 2;
            }

            int before = _words.Count;
            for (int i = from; i < count; i++)
            {
                if (!TryWord(parts[i], out uint word, out string why))
                {
                    Wrong(number, why);
                    return false;
                }
                if (_words.Count == Most)
                {
                    Wrong(number, $"The program is longer than the instruction memory, which holds {Most} words.");
                    return false;
                }
                string trouble = TroubleWith(word);
                if (trouble != null)
                    Troubled++;
                image.Append(_words.Count > before ? " " : "").Append(Hex(word));
                _words.Add(new MachineWord(word, 4u * (uint)_words.Count, trouble, false));
            }

            if (_words.Count == before + 1 && (comment.Length == 0 || IsOurs(comment)))
                comment = RiscVText.Address(_words[before].Address) + ": " + _words[before].Text;
            if (comment.Length > 0)
                image.Append(_words.Count > before ? "  // " : "// ").Append(comment);
            image.Append('\n');
            return true;
        }

        /// <summary>Whether <paramref name="comment"/> is one written here, "010: jal zero, 010": made again, as its word may have changed.</summary>
        private static bool IsOurs(string comment)
        {
            int colon = comment.IndexOf(": ", StringComparison.Ordinal);
            return colon == 3 && IsHex(comment.Substring(0, colon));
        }

        private static int CommentStart(string line, out int marks)
        {
            marks = 1;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '#' || line[i] == ';')
                    return i;
                if (line[i] == '/' && i + 1 < line.Length && line[i + 1] == '/')
                {
                    marks = 2;
                    return i;
                }
            }
            return -1;
        }

        private static bool TryWord(string part, out uint word, out string why)
        {
            word = 0;
            why = null;
            string digits = (part.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? part.Substring(2) : part).Replace("_", "");
            string shown = part.Length > 40 ? part.Substring(0, 40) + "..." : part;
            if (digits.Length == 32 && IsBinary(digits))
            {
                foreach (char c in digits)
                    word = word << 1 | (uint)(c - '0');
                return true;
            }
            if (part[0] == '@')
                why = $"{shown} is an address. The program starts at address 0, one instruction after another, so leave it out.";
            else if (!IsHex(digits))
                why = $"{shown} is not machine code. Each instruction is 8 hex digits, as 00500513; an assembler turns a program into them.";
            else if (digits.Length != 8)
                why = $"{shown} has {digits.Length.ToString(CultureInfo.InvariantCulture)} digits. An instruction is 8 in hex, or 32 in binary.";
            else
                word = uint.Parse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            return why == null;
        }

        private static bool IsHex(string digits)
        {
            foreach (char c in digits)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F'))
                    return false;
            return digits.Length > 0;
        }

        private static bool IsBinary(string digits)
        {
            foreach (char c in digits)
                if (c != '0' && c != '1')
                    return false;
            return true;
        }

        private static string Hex(uint word) => word.ToString("x8", CultureInfo.InvariantCulture);

        /// <summary>
        /// What the three processors do with <paramref name="word"/> where it is not one of the instructions they run, or null.
        /// They read the opcode and little more, as a teaching processor does, so a byte is loaded as a word and a
        /// multiplication adds.
        /// </summary>
        private static string TroubleWith(uint word)
        {
            uint three = word >> 12 & 7, seven = word >> 25;
            switch (word & 127)
            {
                case 0x37: case 0x17: case 0x6f: return null;
                case 0x67: return three == 0 ? null : "not an instruction";
                case 0x63: return three == 2 || three == 3 ? "not an instruction" : null;
                case 0x03: return three == 2 ? null : "runs as lw, a whole word";
                case 0x23: return three == 2 ? null : "runs as sw, a whole word";
                case 0x13:
                    return three == 1 && seven != 0 || three == 5 && seven != 0 && seven != 0x20 ? "not an instruction" : null;
                case 0x33:
                    if (seven == 0 || seven == 0x20 && (three == 0 || three == 5))
                        return null;
                    return seven == 1 ? "no multiply or divide here"
                        : "not an instruction";
                case 0x73: return "skipped: no system calls here";
                default: return "skipped: not known here";
            }
        }
    }
}
