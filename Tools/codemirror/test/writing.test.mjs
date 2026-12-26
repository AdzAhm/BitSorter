// How code is written in the editor, under Node's own test runner: `node --test "test/*.test.mjs"` from Tools/codemirror.

import { test } from "node:test";
import assert from "node:assert/strict";
import { EditorState } from "@codemirror/state";
import { getIndentation } from "@codemirror/language";
import { selectNextOccurrence } from "@codemirror/search";
import { writing } from "../src/writing.js";

const stateOf = (doc, at = doc.length) => EditorState.create({ doc, selection: { anchor: at }, extensions: writing });
/** How far in the editor puts the last line of <doc>. */
const lastLine = (doc) => { const s = stateOf(doc); return getIndentation(s, s.doc.line(s.doc.lines).from); };

test("an else stands under the if it answers, with no begin about them", () => {
  assert.equal(lastLine("module m;\n    always_comb\n        if (a)\n            y = 1;\nelse"), 8);
  assert.equal(lastLine("module m;\n    always_comb begin\n        if (a)\n            y = 1;\nelse"), 8);
});

test("and under its own, past others that are answered or over", () => {
  assert.equal(lastLine("always_comb\n    if (a)\n        if (b)\n            y = 1;\n        else\n            y = 2;\nelse"), 4);
  assert.equal(lastLine("always_comb begin\n    if (a) begin\n        if (b)\n            y = 1;\n    end\nelse"), 4);
  assert.equal(lastLine("always_comb begin\n    if (a)\n        y = 1; // if (c)\n    else if (b)\n        y = 2;\nelse"), 4);
});

test("Ctrl+D takes the next match as well, not in place of the last", () => {
  let state = stateOf("ab ab ab", 0);
  for (let i = 0; i < 3; i++) selectNextOccurrence({ state, dispatch: (tr) => { state = tr.state; } });
  assert.equal(state.selection.ranges.length, 3);
});
