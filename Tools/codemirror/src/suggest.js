// What the code editor suggests as code is typed: SystemVerilog's words, the simulator's $ tasks, and the names the code
// declares. Kept out of bitsorter-code.js, which needs a page, so that test/suggest.test.mjs can run it under Node.

import { Prec } from "@codemirror/state";
import { keymap } from "@codemirror/view";
import {
  autocompletion, acceptCompletion, closeBracketsKeymap, closeCompletion, completionStatus, currentCompletions, moveCompletionSelection,
  selectedCompletionIndex, snippetCompletion, startCompletion,
} from "@codemirror/autocomplete";
import { classify } from "./folds.js";

/** The words a type starts with, after input or logic or where a name is declared. */
const TYPES = ["logic", "wire", "reg", "bit", "byte", "int", "integer", "shortint", "longint", "real", "realtime", "time", "string",
  "event", "genvar", "tri", "supply0", "supply1", "signed", "unsigned"];

/** The rest of the language that is written for this course. The simulator reads more; nobody wants accept_on after typing a. */
const WORDS = ["always", "always_latch", "assign", "automatic", "break", "casex", "continue", "default", "disable", "do", "else", "end",
  "endcase", "endfunction", "endgenerate", "endmodule", "endpackage", "endtask", "forever", "fork", "import", "inout",
  "input", "inside", "join", "join_any", "join_none", "localparam", "negedge", "or", "output", "package", "packed", "parameter",
  "posedge", "priority", "repeat", "return", "static", "timeprecision", "timeunit", "typedef", "unique", "void", "wait", "while"];

const BLOCKS = [
  ["module", "module ${name} (\n\t${ports}\n);\n\t${}\nendmodule"],
  ["always_ff", "always_ff @(posedge ${clk}) begin\n\t${}\nend"],
  ["always_comb", "always_comb begin\n\t${}\nend"],
  ["initial", "initial begin\n\t${}\nend"],
  ["begin", "begin\n\t${}\nend"],
  ["if", "if (${condition}) begin\n\t${}\nend"],
  ["for", "for (int ${i} = 0; ${i} < ${count}; ${i}++) begin\n\t${}\nend"],
  ["case", "case (${value})\n\t${choice}: ${};\n\tdefault: ;\nendcase"],
  ["casez", "casez (${value})\n\t${choice}: ${};\n\tdefault: ;\nendcase"],
  ["function", "function automatic ${logic} ${name}(${inputs});\n\t${}\nendfunction"],
  ["task", "task automatic ${name}(${inputs});\n\t${}\nendtask"],
  ["generate", "generate\n\t${}\nendgenerate"],
  ["enum", "enum logic [1:0] {${IDLE}, ${RUN}}"],
  ["struct", "struct packed {\n\t${}\n}"],
];

/** The system tasks and functions the simulator runs: test/suggest.test.mjs holds each to its source. */
export const SYSTEM = ["$bits", "$clog2", "$countones", "$display", "$dumpfile", "$dumpvars", "$error", "$fatal", "$finish", "$info",
  "$isunknown", "$monitor", "$onehot", "$onehot0", "$random", "$readmemb", "$readmemh", "$realtime", "$sformatf", "$signed", "$stop",
  "$strobe", "$time", "$unsigned", "$urandom", "$urandom_range", "$warning", "$write"];

const plain = (label, type) => ({ label, type });
const typeWords = TYPES.map((w) => plain(w, "type"));
const words = [...typeWords, ...WORDS.map((w) => plain(w, "keyword")),
  ...BLOCKS.map(([label, text]) => snippetCompletion(text, { label, type: "block", detail: "block" }))];
const system = SYSTEM.map((w) => plain(w, "system"));

/** The words suggested, for the test that holds them to the simulator's. */
export const KEYWORDS = words.map((w) => w.label);

const DIRECTIONS = new Set(["input", "output", "inout", "ref"]);
const DECLARES = new Set([...DIRECTIONS, ...TYPES, "parameter", "localparam", "uwire", "wand", "wor", "triand", "trior", "var", "void", "chandle", "const"]);
const NAMES_ONE = new Set(["module", "macromodule", "function", "task", "package", "interface"]);
const QUALIFIERS = new Set(["automatic", "static", "packed"]);
const RESERVED = new Set([...DECLARES, ...KEYWORDS, ...NAMES_ONE, ...QUALIFIERS]);

/** <text>'s words and marks, with no comment, string or number's digits among them: [{ t, at, word }]. */
function tokensOf(text) {
  const kinds = classify(text), tokens = [];
  for (let at = 0; at < text.length; ) {
    const kind = kinds[at];
    if (kind === "c" || /\s/.test(text[at])) { at++; continue; }
    let end = at + 1;
    if (kind !== " ") while (end < text.length && kinds[end] === kind) end++;
    else if (/[$`]/.test(text[at])) while (end < text.length && /[\w$]/.test(text[end])) end++;
    tokens.push({ t: text.slice(at, end), at, word: kind === "w" && /[A-Za-z_]/.test(text[at]) });
    at = end;
  }
  return tokens;
}

/**
 * The names <text> declares: [{ name, detail, at }], <detail> what each is as the code says it -- `output logic [3:0]`,
 * `module` -- and <at> where. Read from the words alone, so code half typed gives the names it has so far.
 */
export function namesOf(text) {
  const tokens = tokensOf(text), names = [], types = new Set();
  const add = (token, detail) => names.push({ name: token.t, detail, at: token.at });
  const named = (i) => tokens[i] && tokens[i].word && !RESERVED.has(tokens[i].t);
  // Past [..], (..) or {..} opening at i.
  const past = (i) => {
    for (let depth = 0; i < tokens.length; i++) {
      if ("([{".includes(tokens[i].t)) depth++;
      else if (")]}".includes(tokens[i].t) && --depth === 0) return i + 1;
    }
    return i;
  };
  // The names from i, one or more with commas between, each with its sizes after it and what it starts at. The place after.
  const list = (i, detail) => {
    while (named(i)) {
      add(tokens[i++], detail);
      while (tokens[i]?.t === "[") i = past(i);
      if (tokens[i]?.t === "=") {
        while (i < tokens.length && !",;)}".includes(tokens[i].t)) i = "([{".includes(tokens[i].t) ? past(i) : i + 1;
      }
      if (tokens[i]?.t !== "," || !named(i + 1) || named(i + 2)) break;   // .., state_t next: a type, not a name
      i++;
    }
    return i;
  };
  const closes = [];   // for each { open, what the names after its } are, or null
  for (let i = 0; i < tokens.length; ) {
    const { t, word } = tokens[i];
    const typed = word && (types.has(t) && tokens[i - 1]?.t !== "." && (named(i + 1) || tokens[i + 1]?.t === "["));
    if (word && NAMES_ONE.has(t)) {
      let j = i + 1;
      while (QUALIFIERS.has(tokens[j]?.t)) j++;
      if (named(j) && "(;#".includes(tokens[j + 1]?.t ?? ";")) { add(tokens[j], t); j++; }
      i = j;
    } else if (word && (t === "enum" || t === "struct" || t === "union")) {
      let j = i + 1;
      while (j < tokens.length && !"{;".includes(tokens[j].t)) j++;
      if (tokens[j]?.t === "{") {
        closes.push({ detail: t, type: tokens[i - 1]?.t === "typedef" });
        j++;
        if (t === "enum") while (named(j)) {
          const after = list(j, "enum");
          j = tokens[after]?.t === "," ? after + 1 : after;
        }
      }
      i = j;
    } else if (t === "{") { closes.push(null); i++; }
    else if (t === "}") {
      const closed = closes.pop();
      i++;
      if (closed && named(i)) {
        if (closed.type) types.add(tokens[i].t);
        i = list(i, closed.type ? "type" : closed.detail);
      }
    } else if ((word && DECLARES.has(t)) || typed) {
      const from = i, type = tokens[i - 1]?.t === "typedef";
      let end = i;
      while (tokens[i] && ((tokens[i].word && (DECLARES.has(tokens[i].t) || (types.has(tokens[i].t) && named(i + 1)))) || tokens[i].t === "[")) {
        if (tokens[i].t === "[") i = past(i); else i++;
        end = i;
      }
      if (i === from) { i++; continue; }
      if (named(i) && named(i + 1) && DECLARES.has(t)) i = ++end;   // input state_t s: a type declared elsewhere
      if (named(i)) {
        if (type) types.add(tokens[i].t);
        const last = tokens[end - 1];
        i = list(i, type ? "type" : text.slice(tokens[from].at, last.at + last.t.length).replace(/\s+/g, " "));
      }
    } else i++;
  }
  return names;
}

// The last code read, and its names: asked again at each letter of a word only where the code changed.
let lastDoc = null, lastNames = [];

/** What is suggested where the caret is, as CodeMirror asks it; none in a comment, a string, a number or a new name. */
export function suggestions(context) {
  if (context.state.readOnly) return null;
  const typed = context.matchBefore(/[\w$]+/);
  if (!typed && !context.explicit) return null;
  const from = typed ? typed.from : context.pos, word = typed ? typed.text : "";
  if (/^\d/.test(word)) return null;
  const doc = context.state.doc, text = doc.toString();
  const kinds = classify(text.slice(0, context.pos) + (word ? "" : "_"));
  const kind = kinds[from];
  if (kind === "c" || kind === "s" || kind === "n") return null;
  const before = from > 0 ? text[from - 1] : "";
  if (before === "'" || before === "`") return null;   // 4'b, `timescale
  if (word.startsWith("$")) return { from, options: system, validFor: /^\$\w*$/ };

  if (doc !== lastDoc) { lastDoc = doc; lastNames = namesOf(text); }
  const after = /([A-Za-z_]\w*)\s*$/.exec(text.slice(Math.max(0, from - 200), from))?.[1];
  const being = lastNames.some((n) => n.at === from);
  // After input a type or a new name comes: only the types are of use. A name being made up is not completed at all.
  if (DIRECTIONS.has(after) || after === "typedef" || after === "parameter" || after === "localparam")
    return { from, options: after === "typedef" ? words : typeWords, validFor: /^\w*$/ };
  if (being && !context.explicit) return null;

  const names = new Map();
  for (const n of lastNames) if (n.at !== from && !names.has(n.name)) names.set(n.name, { label: n.name, type: "name", detail: n.detail, boost: 1 });
  return { from, options: before === "." ? [...names.values()] : [...names.values(), ...words], validFor: /^\w*$/ };
}

/**
 * Tab and Enter take what is lit -- but where the word is typed out in full already and nothing else was picked, there is
 * nothing to take: Enter is a new line and Tab goes on, or `y = a` and Enter stayed on its line. Tab after `case` in full
 * still writes the block.
 */
const take = (tab) => (view) => {
  if (completionStatus(view.state) !== "active") return false;
  if (selectedCompletionIndex(view.state) === 0) {
    const at = view.state.selection.main.head, line = view.state.doc.lineAt(at);
    const word = /[\w$]*$/.exec(line.text.slice(0, at - line.from))[0];
    const full = currentCompletions(view.state).find((c) => c.label === word);
    if (full && !(tab && full.type === "block")) {
      closeCompletion(view);
      return false;
    }
  }
  return acceptCompletion(view);
};

/** The suggestions, their keys before every other key of the editor's: Escape shuts them before it lets the code go. */
export const suggesting = [
  autocompletion({ override: [suggestions], defaultKeymap: false, icons: false }),
  Prec.highest(keymap.of([
    { key: "Ctrl-Space", run: startCompletion },
    { key: "Escape", run: closeCompletion },
    { key: "ArrowDown", run: moveCompletionSelection(true) },
    { key: "ArrowUp", run: moveCompletionSelection(false) },
    { key: "PageDown", run: moveCompletionSelection(true, "page") },
    { key: "PageUp", run: moveCompletionSelection(false, "page") },
    { key: "Enter", run: take(false) },
    { key: "Tab", run: take(true) },
  ])),
  keymap.of(closeBracketsKeymap),
];
