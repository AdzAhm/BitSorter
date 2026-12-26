// What the editor suggests, under Node's own test runner: `node --test "test/*.test.mjs"` from Tools/codemirror.

import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { EditorState } from "@codemirror/state";
import { CompletionContext } from "@codemirror/autocomplete";
import { KEYWORDS, SYSTEM, namesOf, suggestions } from "../src/suggest.js";
import { writing } from "../src/writing.js";

const source = new URL("../../../Source/", import.meta.url);
const detail = (text) => Object.fromEntries(namesOf(text).map((n) => [n.name, n.detail]));
/** What is suggested at the first | in <text>, or null; any other is the code's. */
const at = (text, explicit = false, more = []) => {
  const pos = text.indexOf("|");
  const state = EditorState.create({ doc: text.slice(0, pos) + text.slice(pos + 1), extensions: [writing, more] });
  const found = suggestions(new CompletionContext(state, pos, explicit));
  return found && found.options.map((o) => o.label);
};

test("every word suggested is one the simulator reads", () => {
  const known = readFileSync(new URL("SystemVerilog/Syntax/Token.cs", source), "utf8");
  for (const word of KEYWORDS) assert.ok(known.includes(`"${word}"`), word);
  const folder = new URL("Sim/Elaboration/", source);
  const sim = readdirSync(folder).filter((f) => f.endsWith(".cs")).map((f) => readFileSync(new URL(f, folder), "utf8")).join("\n");
  for (const task of SYSTEM) assert.ok(sim.includes(`"${task}"`), task);
});

test("the names a module declares are found, each with what it is", () => {
  assert.deepEqual(detail(`module counter #(parameter WIDTH = 4, parameter int DEPTH = 1 << WIDTH) (
    input logic clk, rst_n,     // not_this
    input  logic [WIDTH-1:0] a, b,
    output logic signed [3:0] q
);
    logic [7:0] mem [0:15], other = {a, b};
    wire carry;
    localparam LAST = 8'hFF;
    genvar g;
    function automatic logic [3:0] twice(input logic [3:0] x); return x; endfunction
    initial for (int i = 0; i < 4; i++) $display("nor_this %d", i);
endmodule`), {
    counter: "module", WIDTH: "parameter", DEPTH: "parameter int", clk: "input logic", rst_n: "input logic",
    a: "input logic [WIDTH-1:0]", b: "input logic [WIDTH-1:0]", q: "output logic signed [3:0]", mem: "logic [7:0]", other: "logic [7:0]",
    carry: "wire", LAST: "localparam", g: "genvar", twice: "logic [3:0]", x: "input logic [3:0]", i: "int",
  });
});

test("a state machine's states, its type and what is of that type", () => {
  assert.deepEqual(detail("typedef enum logic [1:0] {IDLE, RUN = 2, DONE} state_t;\nstate_t state, next;"),
    { IDLE: "enum", RUN: "enum", DONE: "enum", state_t: "type", state: "state_t", next: "state_t" });
  assert.deepEqual(detail("typedef struct packed { logic [3:0] op; logic valid; } packet_t;\ninput packet_t p;"),
    { op: "logic [3:0]", valid: "logic", packet_t: "type", p: "input packet_t" });
  assert.deepEqual(detail("typedef logic [7:0] byte_t;\nbyte_t d;"), { byte_t: "type", d: "byte_t" });
});

test("code half typed gives what it has so far, and ends", () => {
  const whole = "module m #(parameter W = 4) (input logic [W-1:0] a, output state_t s);\ntypedef enum {A, B} t;\nstruct packed { logic x; } y;\nt u = A;\nendmodule";
  for (let n = 0; n <= whole.length; n++) namesOf(whole.slice(0, n));
  for (let n = 0; n <= whole.length; n++) namesOf(whole.slice(n));
});

test("names come with the words, and after a . by themselves", () => {
  const all = at("module m(input logic clk);\n always_ff @(posedge c|");
  assert.ok(all.includes("clk") && all.includes("case"));
  const pins = at("module m(input logic clk);\n adder u1(.c|");
  assert.deepEqual(pins, ["m", "clk"]);
});

test("after $ the simulator's tasks", () => assert.deepEqual(at("initial $d|"), SYSTEM));

test("nothing in a comment, a string, a number or a new name", () => {
  for (const text of ["// th|", "/* th|", '$display("a|', "x = 4'b|", "x = 4'hA|", "x = 12|", "logic [3:0] co|", "module ad|", "`ti|"])
    assert.equal(at(text), null, text);
  assert.ok(at("// done\na|"), "but on the line after a comment");
  assert.ok(at('$display("a", b|'), "and after a string");
});

test("after input the types, no block and no name", () => {
  const found = at("module m(input logic clk, input l|");
  assert.ok(found.includes("logic") && !found.includes("clk") && !found.includes("case"));
});

test("nothing while the code is locked", () => assert.equal(at("a|", true, EditorState.readOnly.of(true)), null));
