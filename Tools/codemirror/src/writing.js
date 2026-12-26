// How SystemVerilog is written in the code editor: its lines indented and its brackets closed. Kept out of bitsorter-code.js,
// which needs a page, so that test/writing.test.mjs can run it under Node.

import { EditorState } from "@codemirror/state";
import { EditorView, drawSelection, rectangularSelection, crosshairCursor } from "@codemirror/view";
import { StreamLanguage, indentOnInput, indentService, indentUnit } from "@codemirror/language";
import { verilog } from "@codemirror/legacy-modes/mode/verilog";
import { ENDINGS, ENDERS, wordsOf } from "./folds.js";

const mode = verilog.languageData;

/** CodeMirror's Verilog, with what BitSorter asks of it besides. */
const language = StreamLanguage.define({
  ...verilog,
  languageData: {
    ...mode,
    // An else is lined up as it is typed, as an end is.
    indentOnInput: new RegExp(mode.indentOnInput.source + "|^\\s*else$"),
  },
});

/**
 * How far in the line of the if stands that an else at <at> answers, in <text>'s characters, or -1 for none. The mode puts
 * an else level with the last statement ended, which with no begin is the always the if is in, and it read as nobody's.
 */
export function ifOf(text, at) {
  const words = wordsOf(text.slice(0, at));
  let others = 0;
  for (let i = words.length - 1; i >= 0; i--) {
    const word = words[i].word;
    if (ENDERS.has(word)) {        // a block that is over, passed whole
      let depth = 1;
      while (depth > 0 && --i >= 0) {
        if (ENDERS.has(words[i].word)) depth++;
        else if (ENDINGS[words[i].word]) depth--;
      }
    } else if (ENDINGS[word]) return -1;   // the start of the block the else is in
    else if (word === "else") others++;
    else if (word === "if" && others-- === 0) return words[i].at;
  }
  return -1;
}

const elseIndent = indentService.of((context, pos) => {
  const line = context.lineAt(pos, 1);
  if (!/^\s*else\b/.test(line.text)) return undefined;
  const at = ifOf(context.state.doc.toString(), line.from);
  return at < 0 ? undefined : context.lineIndent(at);
});

/** The language, and what typing it does. */
export const writing = [
  elseIndent, language, indentOnInput(), indentUnit.of("    "), EditorState.tabSize.of(4),
  // Ctrl+D and Ctrl+click write in several places at once, and Alt and a drag take a column. Without this Ctrl+D went to the
  // next match and let go of the last.
  EditorState.allowMultipleSelections.of(true), drawSelection(), rectangularSelection(), crosshairCursor(),
];
