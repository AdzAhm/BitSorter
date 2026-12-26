// How SystemVerilog is written in the code editor: its lines indented and its brackets closed. Kept out of bitsorter-code.js,
// which needs a page, so that test/writing.test.mjs can run it under Node.

import { EditorState } from "@codemirror/state";
import { drawSelection } from "@codemirror/view";
import { StreamLanguage, indentOnInput, indentUnit } from "@codemirror/language";
import { verilog } from "@codemirror/legacy-modes/mode/verilog";

/** The language, and what typing it does. */
export const writing = [
  StreamLanguage.define(verilog), indentOnInput(), indentUnit.of("    "), EditorState.tabSize.of(4), drawSelection(),
];
