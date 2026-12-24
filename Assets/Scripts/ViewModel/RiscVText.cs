using System.Globalization;

namespace BitSorter.ViewModel
{
    /// <summary>
    /// A RISC-V instruction read back from its word, as a listing writes it: <c>addi t0, zero, 1</c>. RV32I without the system
    /// instructions, which is what a teaching processor runs; a word that is none of them is shown as the word. A branch's or a
    /// jump's target is the address it goes to, since a word holds no label.
    /// </summary>
    public static class RiscVText
    {
        private static readonly string[] Registers =
        {
            "zero", "ra", "sp", "gp", "tp", "t0", "t1", "t2", "s0", "s1", "a0", "a1", "a2", "a3", "a4", "a5",
            "a6", "a7", "s2", "s3", "s4", "s5", "s6", "s7", "s8", "s9", "s10", "s11", "t3", "t4", "t5", "t6",
        };

        private static readonly string[] Branches = { "beq", "bne", null, null, "blt", "bge", "bltu", "bgeu" };
        private static readonly string[] Loads = { "lb", "lh", "lw", null, "lbu", "lhu", null, null };
        private static readonly string[] Stores = { "sb", "sh", "sw", null, null, null, null, null };
        private static readonly string[] Operations = { "add", "sll", "slt", "sltu", "xor", "srl", "or", "and" };

        /// <summary>A register's name in a listing: x5 is t0.</summary>
        public static string Register(int number) => Registers[number & 31];

        /// <summary>An address, or any number a program's listing gives in hex: three digits or more.</summary>
        public static string Address(uint value) => value.ToString("x3", CultureInfo.InvariantCulture);

        /// <summary>The register the instruction writes, 0 for one that writes none.</summary>
        public static int Written(uint word)
        {
            switch (word & 127)
            {
                case 0x33: case 0x13: case 0x37: case 0x17: case 0x6f: case 0x67: case 0x03: return (int)(word >> 7 & 31);
                default: return 0;
            }
        }

        /// <summary>The first register it reads, 0 for none.</summary>
        public static int First(uint word)
        {
            switch (word & 127)
            {
                case 0x33: case 0x13: case 0x67: case 0x03: case 0x63: case 0x23: return (int)(word >> 15 & 31);
                default: return 0;
            }
        }

        /// <summary>The second register it reads, 0 for none.</summary>
        public static int Second(uint word)
        {
            switch (word & 127)
            {
                case 0x33: case 0x63: case 0x23: return (int)(word >> 20 & 31);
                default: return 0;
            }
        }

        /// <summary>The instruction at <paramref name="address"/> whose word is <paramref name="word"/>.</summary>
        public static string Of(uint word, uint address)
        {
            int three = (int)(word >> 12 & 7);
            uint seven = word >> 25;
            string rd = Register((int)(word >> 7)), rs1 = Register((int)(word >> 15)), rs2 = Register((int)(word >> 20));
            int i = (int)word >> 20;
            switch (word & 127)
            {
                case 0x33 when seven == 0 || seven == 0x20 && (three == 0 || three == 5):
                    return (seven == 0 ? Operations[three] : three == 0 ? "sub" : "sra") + $" {rd}, {rs1}, {rs2}";
                case 0x13 when three == 1 && seven == 0 || three == 5 && (seven == 0 || seven == 0x20):
                    return (three == 1 ? "slli" : seven == 0 ? "srli" : "srai") + $" {rd}, {rs1}, {Number(i & 31)}";
                case 0x13 when three != 1 && three != 5:
                    return (three == 3 ? "sltiu" : Operations[three] + "i") + $" {rd}, {rs1}, {Number(i)}";
                case 0x37: return $"lui {rd}, 0x{word >> 12:x}";
                case 0x17: return $"auipc {rd}, 0x{word >> 12:x}";
                case 0x03 when Loads[three] != null: return $"{Loads[three]} {rd}, {Number(i)}({rs1})";
                case 0x23 when Stores[three] != null:
                    return $"{Stores[three]} {rs2}, {Number(((int)word >> 25 << 5) | (int)(word >> 7 & 31))}({rs1})";
                case 0x67 when three == 0: return $"jalr {rd}, {Number(i)}({rs1})";
                case 0x63 when Branches[three] != null:
                {
                    int by = (int)word >> 31 << 12 | (int)(word >> 7 & 1) << 11 | (int)(word >> 25 & 63) << 5 | (int)(word >> 8 & 15) << 1;
                    return $"{Branches[three]} {rs1}, {rs2}, {Address(address + (uint)by)}";
                }
                case 0x6f:
                {
                    int by = (int)word >> 31 << 20 | (int)(word >> 12 & 255) << 12 | (int)(word >> 20 & 1) << 11 | (int)(word >> 21 & 1023) << 1;
                    return $"jal {rd}, {Address(address + (uint)by)}";
                }
                default: return "word " + word.ToString("x8", CultureInfo.InvariantCulture);
            }
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
