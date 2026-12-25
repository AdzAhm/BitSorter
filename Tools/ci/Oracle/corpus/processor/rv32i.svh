// The numbers the RV32I processors share -- mcpu's, scpu's and pcpu's: the opcodes they run and
// their ALU's operations. Included once, outside every module, so each sees them. Written for
// BitSorter's oracle from the published RISC-V specification; not taken from any course material.

`ifndef RV32I_SVH
`define RV32I_SVH

// The programs a processor's testbench can run, its PROGRAM (Part 15h-6c): the sum of 1 to 10, the first ten
// Fibonacci numbers, or the instruction set -- ISA, every instruction once -- each checking itself; or YOURS, the
// student's own machine code, rv_own.hex.
typedef enum {SUM, FIBONACCI, ISA, YOURS} rv_program_t;

localparam logic [6:0] OP_LUI    = 7'b0110111;
localparam logic [6:0] OP_AUIPC  = 7'b0010111;
localparam logic [6:0] OP_JAL    = 7'b1101111;
localparam logic [6:0] OP_JALR   = 7'b1100111;
localparam logic [6:0] OP_BRANCH = 7'b1100011;
localparam logic [6:0] OP_LOAD   = 7'b0000011;
localparam logic [6:0] OP_STORE  = 7'b0100011;
localparam logic [6:0] OP_IMM    = 7'b0010011;
localparam logic [6:0] OP_REG    = 7'b0110011;

localparam logic [3:0] ALU_ADD   = 4'd0;
localparam logic [3:0] ALU_SUB   = 4'd1;
localparam logic [3:0] ALU_AND   = 4'd2;
localparam logic [3:0] ALU_OR    = 4'd3;
localparam logic [3:0] ALU_XOR   = 4'd4;
localparam logic [3:0] ALU_SLL   = 4'd5;
localparam logic [3:0] ALU_SRL   = 4'd6;
localparam logic [3:0] ALU_SRA   = 4'd7;
localparam logic [3:0] ALU_SLT   = 4'd8;
localparam logic [3:0] ALU_SLTU  = 4'd9;
localparam logic [3:0] ALU_PASSB = 4'd10;

`endif
