// A signed index counts below 0 however narrow it is, so a 3-bit -1 is outside an array from 0 and inside one
// from -2; and a concatenation is unsigned, even of one signed part, so what it is shifted, compared or divided
// by takes it so (IEEE 1800, 11.8.1). Read, written, a bit at a time and a word at a time.
// Written for BitSorter; not taken from any course material.

module signed_index_tb;
    logic signed [2:0] three;
    byte eight;
    int whole;
    logic [2:0] plain;
    logic [7:0] words [0:7];
    logic [7:0] around [-2:2];
    logic [7:0] bits;
    logic [3:-4] below;

    logic signed [7:0] a, b;
    logic [7:0] narrow;
    logic [15:0] wide;

    initial begin
        for (int i = 0; i < 8; i++) words[i] = 8'h10 + i[7:0];
        for (int i = -2; i <= 2; i++) around[i] = 8'h50 + i[7:0];
        bits = 8'b1010_0101;
        below = 8'b0011_0101;
        three = -1; eight = -1; whole = -1; plain = 7;

        $display("word: %h %h %h %h", words[three], words[eight], words[whole], words[plain]);
        $display("around: %h %h %h", around[three], around[eight], around[whole]);
        $display("bit: %b %b %b %b", bits[three], bits[eight], bits[whole], bits[plain]);
        $display("below: %b %b %b", below[three], below[eight], below[whole]);

        words[three] = 8'hEE;
        bits[three] = 1'b0;
        around[three] = 8'hAA;
        $display("written: %h %b %h %h", words[7], bits, around[-1], around[1]);
        bits[three +: 3] = 3'b010;
        $display("part: %b", bits);
        for (three = -2; three < 3; three = three + 1) $display("each: %h", around[three]);

        a = -100; b = 3;
        narrow = {a} >>> 3;           $display("shift: %b", narrow);
        narrow = {a} / {b};           $display("divide: %b", narrow);
        narrow = (1 ? {a} : {b}) >>> 2; $display("choice: %b", narrow);
        wide = -{a} >>> 2;            $display("minus: %b", wide);
        $display("less: %b %b", {a} < {b}, a < b);
        narrow = a >>> 3;             $display("signed: %b", narrow);
        #1 $finish;
    end
endmodule
