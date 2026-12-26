// How SystemVerilog is written in the code editor: its lines indented and its brackets closed. Kept out of bitsorter-code.js,
// which needs a page, so that test/writing.test.mjs can run it under Node.

import { EditorState } from "@codemirror/state";
import { EditorView, drawSelection, rectangularSelection, crosshairCursor } from "@codemirror/view";
import { StreamLanguage, indentOnInput, indentService, indentUnit } from "@codemirror/language";
import { closeBrackets } from "@codemirror/autocomplete";
import { verilog } from "@codemirror/legacy-modes/mode/verilog";
import { classify, ENDINGS, ENDERS, wordsOf } from "./folds.js";

const mode = verilog.languageData;

/** CodeMirror's Verilog, with what BitSorter asks of it besides. */
const language = StreamLanguage.define({
  ...verilog,
  languageData: {
    ...mode,
    // An else is lined up as it is typed, as an end is.
    indentOnInput: new RegExp(mode.indentOnInput.source + "|^\\s*else$"),
    // Never ': a number has one with no other to close it, 4'b1010.
    closeBrackets: { brackets: ["(", "[", "{", '"'] },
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

/**
 * The change a closing bracket typed on a line of its own makes, where the one that closed itself stands on the next line
 * and is all that is missing: over to that one, or null to type it. A header written ( Enter ports Enter ) had two.
 */
export function overToBracket(state, at, bracket) {
  const open = { ")": "(", "]": "[", "}": "{" }[bracket];
  if (!open) return null;
  const line = state.doc.lineAt(at);
  if (line.number === state.doc.lines || line.text.trim()) return null;
  const next = state.doc.line(line.number + 1), close = next.from + next.text.search(/\S/);
  if (next.text.trim()[0] !== bracket) return null;
  const text = state.doc.toString(), kinds = classify(text);
  let depth = 0;
  for (let i = 0; i < text.length; i++) {
    if (kinds[i] === "c" || kinds[i] === "s") continue;
    if (text[i] === open) depth++;
    else if (text[i] === bracket) depth--;
  }
  if (depth !== 0) return null;    // one more is wanted
  return { changes: { from: line.from, to: next.from }, selection: { anchor: close - (next.from - line.from) + 1 }, userEvent: "input.type", scrollIntoView: true };
}

const closeOver = EditorView.inputHandler.of((view, from, to, typed) => {
  if (from !== to || view.state.readOnly || view.composing || view.state.selection.ranges.length > 1) return false;
  const change = overToBracket(view.state, from, typed);
  if (!change) return false;
  view.dispatch(change);
  return true;
});

/** In a comment nothing closes itself, and in a string only the string: "don't (" is not code. */
const noBrackets = EditorState.languageData.of((state, pos) => {
  const kind = classify(state.doc.sliceString(0, pos) + "_")[pos];
  if (kind === "c") return [{ closeBrackets: { brackets: [] } }];
  return kind === "s" ? [{ closeBrackets: { brackets: ['"'] } }] : [];
});

/** The language, and what typing it does. */
export const writing = [
  elseIndent, noBrackets, language, indentOnInput(), indentUnit.of("    "), EditorState.tabSize.of(4),
  closeOver, closeBrackets(),
  // Ctrl+D and Ctrl+click write in several places at once, and Alt and a drag take a column. Without this Ctrl+D went to the
  // next match and let go of the last.
  EditorState.allowMultipleSelections.of(true), drawSelection(), rectangularSelection(), crosshairCursor(),
];
