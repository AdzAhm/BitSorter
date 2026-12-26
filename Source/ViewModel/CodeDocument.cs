using System.Collections.Generic;
using System.Globalization;
using BitSorter.Board;

namespace BitSorter.ViewModel
{
    /// <summary>A fault the code editor marks: where it is in the text, counted from 1, how serious, and what.</summary>
    public readonly struct CodeMark
    {
        public CodeMark(int line, int column, string message, bool isError)
        {
            Line = line;
            Column = column;
            Message = message;
            IsError = isError;
        }

        public int Line { get; }
        public int Column { get; }
        public string Message { get; }
        public bool IsError { get; }

        /// <summary>The mark as a line of the editor's list: where, then what.</summary>
        public override string ToString() => "line " + Line.ToString(CultureInfo.InvariantCulture) + ": " + Message;
    }

    /// <summary>
    /// The text of a written block being edited (Part 12d): what the editor shows, which may run ahead of the document --
    /// typed and not yet applied, or with an error the document would refuse -- and the faults in it, each at its line.
    /// </summary>
    /// <remarks>
    /// **Typing applies itself.** Once the typing has paused for <see cref="PauseMilliseconds"/> the text is checked, as the
    /// document would check it, and with no error it is applied -- one undo step -- and the run made again, so the waves
    /// follow the code as it is written. Ctrl+Enter applies at once (<see cref="Apply"/>). Text with an error stays the
    /// editor's, marked, and the document keeps the last text that worked, so the run is never of a design that does not
    /// build.
    ///
    /// **Undo is the document's.** An undo or a redo changes the module's text under the editor, and the editor follows
    /// it, setting aside anything typed since: what was undone to is the last text that applied.
    ///
    /// **And the typing has its own, inside the page's editor** (Part 14g): Ctrl+Z and Ctrl+Y while it has the keyboard are
    /// CodeMirror's, and what they come to is typed here as any typing is.
    ///
    /// **Text that is not applied is a draft, kept for its module** (Ahmad, 2026-11-03): the session keeps one document for
    /// each written module it has shown, so stepping out of the code, into another block or onto the drawing never drops
    /// what was typed -- text with an error, which never applies, or text typed within the pause -- and the workbench keeps
    /// it in the save under the circuit's key, so opening another circuit or a sample, and quitting, do not either. Shown
    /// again it is as it was left, marked; a draft with no error applies once the pause is over, as typing does. Only the
    /// document changing under it -- an undo, an edit of the drawing -- sets it aside, as the editor follows the document.
    /// </remarks>
    public sealed class CodeDocument
    {
        /// <summary>How long the typing pauses before the text is checked and applied, in milliseconds.</summary>
        public const double PauseMilliseconds = 700;

        /// <summary>
        /// Whether code typed and not yet applied is applied as BitSorter loses the focus, before the circuit is kept (Part
        /// 16d's sweep): in a desktop build put behind another window, or closed, no frame may come to end the pause.
        /// </summary>
        /// <remarks>
        /// Not in the editor, whose focus comes and goes under a test run, where a test typing inside the pause would find its
        /// code applied by a click elsewhere. And not in a browser (the review of the sweep): the code editor there is a box
        /// the page lays over the canvas, and if Unity takes the focus going to it for the focus lost -- which nothing here
        /// settles -- every click into it would apply code typed a moment before, or put a refusal on the chip. A browser
        /// draws no frame in a hidden tab, so code typed just before it is hidden applies on the first frame it is shown
        /// again, and is kept half a second later; nothing runs as a tab closes, so code typed inside the pause before it is
        /// closed is lost, as an edit is inside the half second before its keep.
        /// </remarks>
        public static bool AppliedAsTheFocusGoes(bool inEditor, bool inBrowser) => !inEditor && !inBrowser;

        private readonly WorkbenchSession _session;
        private readonly List<CodeMark> _marks = new List<CodeMark>();
        private readonly List<string> _elsewhere = new List<string>();

        /// <summary>The module's text the editor last took from the document, or gave it.</summary>
        private string _base;

        /// <summary>When the text last changed, if it has not been checked since; NaN when it has.</summary>
        private double _typedAt = double.NaN;

        /// <summary>
        /// The editor's document for <paramref name="module"/>, its text the module's -- or <paramref name="draft"/>, text
        /// typed into it and not applied, kept from before: due to apply at once, as text whose pause is over is, where it
        /// has no error.
        /// </summary>
        internal CodeDocument(WorkbenchSession session, string module, string draft = null)
        {
            _session = session;
            Module = module;
            _base = Applied ?? string.Empty;
            Text = _base;
            if (draft != null && draft != _base)
            {
                Text = draft;
                _typedAt = double.NegativeInfinity;
            }
            Check();
        }

        /// <summary>The module edited: a written one, or since 5.1 a drawn one typed as code until what is typed makes it written.</summary>
        public string Module { get; }

        /// <summary>The text as the editor has it.</summary>
        public string Text { get; private set; }

        /// <summary>
        /// The module's text in the document: the last text that applied -- or, for a drawn module, the code it prints as
        /// (<see cref="WorkbenchSession.TextOf"/>), which changes with its drawing as a written module's text changes with an
        /// undo.
        /// </summary>
        public string Applied => _session.TextOf(Module);

        /// <summary>
        /// Whether the editor's text is not the document's: typed and not yet applied, or refused. Never while the editor is
        /// <see cref="Behind"/> the document, whose text it then sets aside rather than applies.
        /// </summary>
        public bool Pending => !Behind && Text != (Applied ?? string.Empty);

        /// <summary>
        /// Whether the document's text has moved under the editor since the editor last took it or gave it: an undo or a redo,
        /// or an edit of the drawing of code written into the code (Part 15h-4g) while the drawing was up and the editor kept
        /// its text. The editor follows the document on its next frame, setting aside what it had. Until then its text is
        /// the code before that change, not code typed: applying it, as leaving a circuit, CHECK, EXPORT and the lock apply
        /// what is pending, wrote the old code back over the undo or the edit (the review of Part 16d's sweep).
        /// </summary>
        public bool Behind => (Applied ?? string.Empty) != _base;

        /// <summary>The faults in the text, by line: errors, which keep it from applying, and warnings, which do not.</summary>
        public IReadOnlyList<CodeMark> Marks => _marks;

        /// <summary>What the text would break outside itself -- a wire left on a pin the header no longer has -- in the document's words.</summary>
        public IReadOnlyList<string> Elsewhere => _elsewhere;

        /// <summary>Whether the text, as it is, would be refused.</summary>
        public bool HasErrors
        {
            get
            {
                if (_elsewhere.Count > 0)
                    return true;
                foreach (CodeMark mark in _marks)
                    if (mark.IsError)
                        return true;
                return false;
            }
        }

        /// <summary>What keeps the text from applying, the first of it; null when nothing does.</summary>
        public string FirstProblem
        {
            get
            {
                foreach (CodeMark mark in _marks)
                    if (mark.IsError)
                        return mark.ToString();
                return _elsewhere.Count > 0 ? _elsewhere[0] : null;
            }
        }

        /// <summary>Changes each time the text, its marks or what it breaks change: what the editor redraws on.</summary>
        public int Version { get; private set; }

        /// <summary>
        /// The editor's text changed to <paramref name="text"/> at <paramref name="now"/> milliseconds: checked once the typing
        /// pauses.
        /// </summary>
        public void Type(string text, double now)
        {
            text = text ?? string.Empty;
            if (text == Text)
                return;
            Text = text;
            _typedAt = now;
            Changed();
        }

        /// <summary>
        /// One frame at <paramref name="now"/> milliseconds: the editor following the document if an undo or a redo changed
        /// it, or, once the typing has paused, the text checked and, with no error, applied. True when anything changed.
        /// </summary>
        public bool Frame(double now)
        {
            if (Follow())
                return true;

            if (double.IsNaN(_typedAt) || now - _typedAt < PauseMilliseconds)
                return false;
            Apply();
            return true;
        }

        /// <summary>
        /// The editor following the document, if an undo, a redo or an edit of the drawing changed the module's text under
        /// it: what was typed against the text before is set aside. The session asks it of a document not shown -- its
        /// module's drawing up, or the module stepped out of -- before it says what is typed there (the 16d sweep: never
        /// followed while the drawing was up, its old text was applied over an edit of the drawing). True when it changed.
        /// </summary>
        internal bool Follow()
        {
            string applied = Applied ?? string.Empty;
            if (ReferenceEquals(applied, _base) || applied == _base)
                return false;
            _base = applied;
            Text = applied;
            _typedAt = double.NaN;
            Check();
            _session.TypingChanged();
            return true;
        }

        /// <summary>
        /// The text checked now and, with no error, applied (Ctrl+Enter): one undo step, and the run made again. An editor
        /// <see cref="Behind"/> the document follows it instead, as its next frame would, and nothing is applied.
        /// </summary>
        public EditResult Apply()
        {
            if (Behind)
            {
                Follow();
                return EditResult.Ok();
            }

            _typedAt = double.NaN;
            bool clean = Check();
            if (!Pending)
                return EditResult.Ok();
            if (!clean)
                return EditResult.Refused(FirstProblem);

            EditResult result = _session.SetSourceOf(Module, Text);   // its own module's, shown or not
            if (result.Done)
            {
                _base = Text;
            }
            else
            {
                _elsewhere.Add(result.Refusal);
                Version++;
            }

            _session.TypingChanged();
            return result;
        }

        /// <summary>The editor's text put back to the document's, setting aside what was typed since it last applied.</summary>
        public void Revert()
        {
            _base = Applied ?? string.Empty;
            Text = _base;
            _typedAt = double.NaN;
            Check();
            _session.TypingChanged();
        }

        /// <summary>The text changed: the editor redraws it, and the session's drafts are not what they were.</summary>
        private void Changed()
        {
            Version++;
            _session.TypingChanged();
        }

        /// <summary>The text held to the document's rules as it would be with it: its marks, and what it would break elsewhere. True with no error.</summary>
        private bool Check()
        {
            _marks.Clear();
            _elsewhere.Clear();
            Version++;

            Project project = _session.Project;
            Module module = project.Find(Module);
            if (module == null)
                return false;

            // A drawn module is held to the rules as the written module the text would make it (5.1).
            Project edited = project.WithModule(module.IsWritten ? module with { Source = Text } : WorkbenchSession.AsWritten(module, Text));
            List<BoardDiagnostic> before = new List<BoardDiagnostic>(_session.Editor.Diagnostics);
            List<BoardDiagnostic> after = BoardRules.Check(edited);
            foreach (BoardDiagnostic d in after)
                if (d.Module == Module && d.Line > 0)
                    _marks.Add(new CodeMark(d.Line, d.Column, d.Message, d.IsError));
            _marks.Sort((a, b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Column.CompareTo(b.Column));

            // What it breaks elsewhere only once the text itself reads: a text that does not has no pins for a while, and
            // every wire on its block would be listed as broken by the one fault already marked.
            bool reads = true;
            foreach (CodeMark mark in _marks)
                reads &= !mark.IsError;
            if (reads)
                foreach (BoardDiagnostic d in BoardRules.NewErrors(before, after))
                    if (!(d.Module == Module && d.Line > 0))
                        _elsewhere.Add(d.Module != null && d.Module != Module ? d.Module + ": " + d.Message : d.Message);

            return !HasErrors;
        }
    }
}
