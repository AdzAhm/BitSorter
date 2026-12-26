using System;
using System.Collections.Generic;
using BitSorter.Board;
using BitSorter.Sim;
using BitSorter.SystemVerilog;
using BitSorter.SystemVerilog.Syntax;

namespace BitSorter.ViewModel
{
    /// <summary>What a frame of a <see cref="WorkbenchSession"/> did.</summary>
    public enum SessionFrame
    {
        /// <summary>Nothing new to show.</summary>
        Nothing,

        /// <summary>The run shown has more to read: the same run, further on.</summary>
        Grew,

        /// <summary>
        /// A replay took over: <see cref="WorkbenchSession.Run"/> is a new run, of the document as edited,
        /// and what shows the run is built again round it.
        /// </summary>
        Switched,
    }

    /// <summary>
    /// The document the workbench shows, kept for editing and undo, its run, and the run of it as edited
    /// while that is being made (Part 9b-3).
    /// </summary>
    /// <remarks>
    /// **An edit is replayed beside the run it replaces.** The run shown is the document's before the
    /// edit; the edited document is compiled and run a slice a frame (<see cref="RunSession"/>), as the
    /// first run was, and takes over only once it has reached the moment shown -- run on as far as the
    /// shown run had been, past a <c>$stop</c> -- so the waveform never goes blank and the playhead
    /// never jumps. A replay is the whole run again rather than a run picked up from the edit, since the
    /// testbench is one <c>initial</c> block that drives every input (a replay means compiling again);
    /// an input changes nothing before it changes, so what comes before the edit is the same history,
    /// and <c>WorkbenchSessionTests</c> holds every replay to that.
    ///
    /// **The latest edit wins**: one made while a replay is still being made drops that replay and
    /// starts its own, of the document with both edits in. Undo and redo are edits like any other. A
    /// change of unit is one too: it rescales nothing, but every time on screen and every delay drawn is
    /// written in it, so the run that writes them is made again. **RESTART takes a replay at once**
    /// (<see cref="TakeReplay"/>): the moment it goes to, 0, is made already.
    ///
    /// **The canvas's edits (Part 10a) are drawn at once.** A part placed or taken away replays as an input
    /// does, and is drawn over the run there is straight away (<see cref="RunSession.Relayout"/>) rather than
    /// when its replay takes over. A part moved, turned or mirrored changes nothing the circuit does, so it
    /// is only drawn again: no replay, and the run goes on. <see cref="LayoutVersion"/> counts each.
    /// </remarks>
    public sealed class WorkbenchSession
    {
        private const double Epsilon = 1e-9;

        private readonly Func<double> _now;
        private readonly int _chunkEvents;
        private readonly double _budgetMilliseconds;

        /// <summary>Whether the replay has been asked to run on as far as the shown run's timeline.</summary>
        private bool _replayRanOn;

        // The instances stepped through from the top, outermost first (Part 12a); and beside each, the module of a step taken
        // through written code (Part 15h-4), which no block says -- null for a step into a block.
        private readonly List<string> _path = new List<string>();
        private readonly List<string> _codeSteps = new List<string>();

        /// <summary>
        /// <paramref name="project"/>, compiled and its first slice run, each slice timed by
        /// <paramref name="nowMilliseconds"/>. Throws when the document does not compile. <paramref name="drafts"/> is the
        /// text typed into its modules and not applied, by module, as the save kept it (<see cref="Drafts"/>): each module with
        /// one opens on its code, the draft in its editor. <paramref name="writtenAs"/> is how a drawn module reads as code where
        /// that is not as it prints (<see cref="TextOf"/>): an exercise's answer under the exercise's header. <paramref name="made"/>
        /// is the project's run where an import has made it, shown rather than made again.
        /// </summary>
        public WorkbenchSession(Project project, Func<double> nowMilliseconds,
            int chunkEvents = RunSlicer.ChunkEvents, double budgetMilliseconds = RunSlicer.BudgetMilliseconds,
            IReadOnlyDictionary<string, string> drafts = null, Func<Project, string, string> writtenAs = null, MadeRun made = null)
        {
            _now = nowMilliseconds ?? throw new ArgumentNullException(nameof(nowMilliseconds));
            _chunkEvents = chunkEvents;
            _budgetMilliseconds = budgetMilliseconds;
            _writtenAs = writtenAs;
            Editor = new BoardEditor(project);
            if (drafts != null)
                foreach (KeyValuePair<string, string> draft in drafts)
                    if (draft.Key != null && draft.Value != null && project.Find(draft.Key) != null && TextOf(draft.Key) != draft.Value)
                    {
                        _codes[draft.Key] = new CodeDocument(this, draft.Key, draft.Value);
                        _codeChosen.Add(draft.Key);   // to be seen: its code, not its drawing
                    }
            Run = RunSession.Open(project, _now, _chunkEvents, _budgetMilliseconds, LayoutOf, made);
        }

        /// <summary>
        /// A session of <paramref name="project"/>, or null and <paramref name="why"/> there is none (save-1): a document read
        /// from the save that the rules refuse -- edited by hand, or written by a newer BitSorter -- or one that does not
        /// elaborate. The workbench opens only a document that compiles, and the constructor throws for any other, from the
        /// workbench's Start on every launch that opened it; this says why instead, in the rules' own words where they have any.
        /// </summary>
        public static WorkbenchSession TryOpen(Project project, Func<double> nowMilliseconds, out string why,
            IReadOnlyDictionary<string, string> drafts = null, Func<Project, string, string> writtenAs = null, MadeRun made = null)
        {
            why = null;
            try
            {
                return new WorkbenchSession(project, nowMilliseconds, drafts: drafts, writtenAs: writtenAs, made: made);
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                why = FirstError(project) ?? e.Message;
                return null;
            }
        }

        /// <summary>The first error the rules find in <paramref name="project"/>, in their words; null for none.</summary>
        private static string FirstError(Project project)
        {
            try
            {
                foreach (BoardDiagnostic found in BoardRules.Check(project))
                    if (found.IsError)
                        return found.Message;
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                // The rules threw too: the open's own words say what it could.
            }

            return null;
        }

        /// <summary>The document, and its undo; every change goes through it, and through this session's own edits for a replay.</summary>
        public BoardEditor Editor { get; }

        public Project Project => Editor.Project;

        /// <summary>The unit the document counts its time in.</summary>
        public string Unit => Project.Settings.TimeUnit;

        /// <summary>The run shown: the document's, or, while <see cref="Replay"/> is being made, the document's before its latest edit.</summary>
        public RunSession Run { get; private set; }

        /// <summary>The run of the document as edited, being made, which takes over <see cref="Run"/> once it has reached the moment shown; null when there is none.</summary>
        public RunSession Replay { get; private set; }

        /// <summary>Whether a replay is being made.</summary>
        public bool Replaying => Replay != null;

        /// <summary>The moment the latest edit changes the run from: before it, the replay's history is the shown run's.</summary>
        public long ChangedFrom { get; private set; }

        /// <summary>How many replays have taken over: what is built round a run checks this to know when to build again.</summary>
        public int Version { get; private set; }

        /// <summary>How many times the run shown has been drawn again round an edit (Part 10a): what tells the view the drawing changed under it.</summary>
        public int LayoutVersion { get; private set; }

        /// <summary>
        /// The module the canvas edits: the design's top, or the module of the instance stepped into last (Part 12a). Found
        /// once for each document and path (the 16d sweep): the panel asks it about a hundred times a frame, and inside a copy
        /// of an array each ask cut the block's name and the copy out of the step, two new strings.
        /// </summary>
        public string Module
        {
            get
            {
                if (!ReferenceEquals(_moduleOf, Project) || _moduleAt != _pathVersion)
                {
                    _module = ModuleOn(Project, _path, out _, _codeSteps);
                    _moduleOf = Project;
                    _moduleAt = _pathVersion;
                }
                return _module;
            }
        }

        // Module as last found, the document and the path's version it was found for; the version changes with every step.
        private string _module;
        private Project _moduleOf;
        private int _moduleAt = -1, _pathVersion;

        // -----------------------------------------------------------------
        // Stepping inside a block (Part 12a)
        // -----------------------------------------------------------------

        /// <summary>
        /// The instances stepped through from the top, outermost first -- <c>h1</c>, then whatever is inside it -- and
        /// empty at the top. The canvas draws and edits the last one's module, its wires showing that instance's
        /// values; the run is still the whole design's.
        /// </summary>
        public IReadOnlyList<string> Path => _path;

        /// <summary>How many times the canvas has stepped in or out: what tells the view it shows another module, rather than the same one edited.</summary>
        public int StepVersion { get; private set; }

        /// <summary>
        /// Steps inside the block <paramref name="part"/> of the module shown: false for anything that is not a block
        /// of a module the document has. **Editing inside edits the module**, so every instance of it changes, as in
        /// SystemVerilog.
        /// </summary>
        public bool StepInto(int part)
        {
            if (!CanStepInto(part))
                return false;

            // A block of the drawing of written code (Part 15h-4): the instance its code makes, which no block of the module is.
            if (ShownDrawing != null)
            {
                _path.Add(ShownDrawing.InstanceOf(part));
                _codeSteps.Add(((BlockPart)ShownDrawing.Module.FindPart(part)).Module);
                _pathVersion++;
                Stepped();
                return true;
            }

            var block = (BlockPart)Project.Find(Module).FindPart(part);
            _path.Add(block.Copies > 1 ? block.Name + "[0]" : block.Name);   // an array is stepped into at its first copy (Part 12c)
            _codeSteps.Add(null);
            _pathVersion++;
            Stepped();
            return true;
        }

        /// <summary>
        /// Whether <paramref name="part"/> of what the circuit's window draws is a block <see cref="StepInto"/> steps inside:
        /// one of a module the document has -- on the drawing of written code (Part 15h-4), an instance its code makes.
        /// </summary>
        public bool CanStepInto(int part)
        {
            if (ShowsDrawingOfCode)
                return ShownDrawing?.Module.FindPart(part) is BlockPart inCode && Project.Find(inCode.Module) != null
                    && ShownDrawing.InstanceOf(part) != null;
            return Project.Find(Module)?.FindPart(part) is BlockPart block && !string.IsNullOrEmpty(block.Name) && Project.Find(block.Module) != null;
        }

        /// <summary>
        /// The project and module the circuit's window draws, what a point of it is on: the module shown, or over a written
        /// module, the drawing of its code (Part 15h-4) -- and none while its code is shown.
        /// </summary>
        public Project DrawnProject => ShownDrawing?.Project ?? Project;

        /// <inheritdoc cref="DrawnProject"/>
        public Module DrawnModule => ShowsDrawingOfCode ? ShownDrawing?.Module : Project.Find(Module);

        /// <summary>Steps <paramref name="levels"/> out, no further than the top: false at the top already.</summary>
        public bool StepOut(int levels = 1)
        {
            if (_path.Count == 0 || levels < 1)
                return false;
            levels = Math.Min(levels, _path.Count);
            _path.RemoveRange(_path.Count - levels, levels);
            _codeSteps.RemoveRange(_codeSteps.Count - levels, levels);
            _pathVersion++;
            Stepped();
            return true;
        }

        /// <summary>
        /// Steps to the instance at <paramref name="scope"/>, a path of the design -- <c>full_adder_tb.dut.h1</c>, as the
        /// hierarchy lists it -- or to the top for the design's own path. False for a scope that is not the design or a
        /// block inside it: the testbench, or a cell a gate with a delay is printed as.
        /// </summary>
        public bool StepToScope(string scope)
        {
            CompiledProject compiled = BoardCompiler.Compile(Project);
            if (!compiled.Succeeded || scope == null)
                return false;
            if (scope == compiled.DesignPath)
                return _path.Count == 0 || StepOut(_path.Count);
            if (!scope.StartsWith(compiled.DesignPath + ".", StringComparison.Ordinal))
                return false;

            // A copy of an array is its generate block, name[i], and the one instance in it (Part 12c): one step either way.
            string[] parts = scope.Substring(compiled.DesignPath.Length + 1).Split('.');
            var names = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                names.Add(parts[i]);
                if (parts[i].EndsWith("]", StringComparison.Ordinal) && i + 1 < parts.Length && parts[i + 1] == BoardCompiler.ArrayInstance)
                    i++;
            }

            // Blocks all the way, as before code could be stepped through; past written code, the design says the way.
            var codeSteps = new List<string>();
            ModuleOn(Project, names, out int valid);
            if (valid == names.Count)
                codeSteps.AddRange(new string[names.Count]);
            else if (!WayThroughCode(compiled, scope, names, codeSteps))
                return false;
            _path.Clear();
            _path.AddRange(names);
            _codeSteps.Clear();
            _codeSteps.AddRange(codeSteps);
            _pathVersion++;
            Stepped();
            return true;
        }

        /// <summary>
        /// The steps from the top to the instance at <paramref name="scope"/>, found in the elaboration of the code as it is now
        /// (Part 15h-4): in a drawn module, a block -- an array's copy <c>name[i]</c>, and the one instance in it, one step --
        /// and in a written one, the outermost instance on the way, named from where it stands as the design names it,
        /// <c>h1</c> or <c>gen[2].u</c>, with the module it is of. False when there is no such instance.
        /// </summary>
        private bool WayThroughCode(CompiledProject compiled, string scope, List<string> steps, List<string> codeSteps)
        {
            steps.Clear();
            codeSteps.Clear();
            Design design = DesignOf(Project, compiled);
            if (design == null || !_scopes.TryGetValue(scope, out int goal) || design.Scopes[goal].Kind != ScopeKind.Instance)
                return false;

            string at = compiled.DesignPath;
            Module module = Project.TopModule;
            while (at != scope)
            {
                if (module == null || !scope.StartsWith(at + ".", StringComparison.Ordinal))
                    return false;
                if (module.IsWritten)
                {
                    ScopeInfo next = null;
                    for (int s = goal; s >= 0 && design.Scopes[s].Path != at; s = design.Scopes[s].Parent)
                        if (design.Scopes[s].Kind == ScopeKind.Instance)
                            next = design.Scopes[s];
                    if (next == null || !next.Path.StartsWith(at + ".", StringComparison.Ordinal) || !(Project.Find(next.Module) is Module of))
                        return false;
                    steps.Add(next.Path.Substring(at.Length + 1));
                    codeSteps.Add(next.Module);
                    at = next.Path;
                    module = of;
                    continue;
                }

                string rest = scope.Substring(at.Length + 1);
                int dot = rest.IndexOf('.');
                string step = dot < 0 ? rest : rest.Substring(0, dot);
                if (!BlockStep(Project, module, step, out Module inner, out bool copy))
                    return false;
                steps.Add(step);
                codeSteps.Add(null);
                at += copy ? "." + step + "." + BoardCompiler.ArrayInstance : "." + step;
                module = inner;
            }
            return true;
        }

        /// <summary>
        /// Each step's module where it was taken through written code (Part 15h-4) -- null for a step into a block -- side by
        /// side with <see cref="Path"/>, and checked against the code again whenever the document is drawn again.
        /// </summary>
        public IReadOnlyList<string> CodeSteps => _codeSteps;

        /// <summary>
        /// How many of the path's steps still lead somewhere: each block a block of the module before it, each step through
        /// code an instance the code as it is now makes -- its module read again from the design, for an edit, an undo or a redo
        /// may have changed which module the code makes it of (the review of #109).
        /// </summary>
        private int ValidSteps(CompiledProject compiled)
        {
            ModuleOn(Project, _path, out int valid, _codeSteps);
            if (!compiled.Succeeded || !_codeSteps.Exists(m => m != null) && valid == _path.Count)
                return valid;

            Design design = DesignOf(Project, compiled);
            string at = compiled.DesignPath;
            Module module = Project.TopModule;
            for (int i = 0; i < _path.Count; i++)
            {
                if (module == null)
                    return i;
                if (module.IsWritten)
                {
                    if (design == null || !_scopes.TryGetValue(at + "." + _path[i], out int s) || design.Scopes[s].Kind != ScopeKind.Instance
                        || !(Project.Find(design.Scopes[s].Module) is Module of))
                        return i;
                    if (_codeSteps[i] != of.Name)
                    {
                        _codeSteps[i] = of.Name;
                        _pathVersion++;
                    }
                    at = design.Scopes[s].Path;
                    module = of;
                    continue;
                }

                if (!BlockStep(Project, module, _path[i], out Module inner, out bool copy))
                    return i;
                if (_codeSteps[i] != null)
                {
                    _codeSteps[i] = null;
                    _pathVersion++;
                }
                at += copy ? "." + _path[i] + "." + BoardCompiler.ArrayInstance : "." + _path[i];
                module = inner;
            }
            return _path.Count;
        }

        /// <summary>Whether <paramref name="step"/> is a block of <paramref name="module"/>'s -- an array's at one of its copies -- and the module inside.</summary>
        private static bool BlockStep(Project project, Module module, string step, out Module inner, out bool copy)
        {
            inner = null;
            copy = false;
            if (!TryCopy(step, out string name, out int index) || !(module.FindPart(name) is BlockPart block)
                || !(project.Find(block.Module) is Module of) || (block.Copies > 1) != (index >= 0) || index >= block.Copies)
                return false;
            inner = of;
            copy = index >= 0;
            return true;
        }

        // The code elaborated as it is now, made once for the document's modules, and its scopes by their paths: what steps
        // through code are found and checked in, and what the drawing of code is drawn from.
        private IReadOnlyList<Module> _designModules;
        private IReadOnlyDictionary<string, string> _designParameters, _drawnParameters;
        private Design _design;
        private readonly Dictionary<string, int> _scopes = new Dictionary<string, int>(StringComparer.Ordinal);

        private Design DesignOf(Project project, CompiledProject compiled)
        {
            // The program chosen is the design's too (Part 15h-6c): another changes no module and every value.
            if (ReferenceEquals(_designModules, project.Modules) && ReferenceEquals(_designParameters, project.Settings?.BenchParameters))
                return _design;
            Elaboration elaboration = compiled.Elaborate();
            _design = elaboration.HasErrors ? null : elaboration.Design;
            _designModules = project.Modules;
            _designParameters = project.Settings?.BenchParameters;
            _scopes.Clear();
            if (_design != null)
                for (int i = 0; i < _design.Scopes.Count; i++)
                    _scopes[_design.Scopes[i].Path] = i;
            return _design;
        }

        /// <summary>How many instances of <paramref name="module"/> the design has: what an edit inside it changes.</summary>
        public int InstancesOf(string module)
        {
            int count = 0;
            foreach (ScopeInfo scope in Run.Model.Session.Design.Scopes)
                if (scope.Kind == ScopeKind.Instance && scope.Module == module)
                    count++;
            return count;
        }

        /// <summary>
        /// The module at the end of <paramref name="path"/> from the top of <paramref name="project"/>, and how many of
        /// its steps were blocks of modules the document has: the module of the last of those.
        /// </summary>
        public static string ModuleOn(Project project, IReadOnlyList<string> path, out int valid, IReadOnlyList<string> codeSteps = null)
        {
            Module module = project.TopModule;
            valid = 0;
            if (module == null)
                return project.Top;
            for (int i = 0; i < path.Count; i++)
            {
                // Inside written code a step is an instance its code makes (Part 15h-4), of the module noted beside it -- asked
                // every frame, so read, not found (the review of #109: it allocated a key a step).
                if (module.IsWritten)
                {
                    if (codeSteps == null || i >= codeSteps.Count || codeSteps[i] == null || !(project.Find(codeSteps[i]) is Module of))
                        break;
                    module = of;
                    valid++;
                    continue;
                }

                if (!BlockStep(project, module, path[i], out Module inner, out _))
                    break;
                module = inner;
                valid++;
            }

            return module.Name;
        }

        /// <summary>A step of a path: a block's name, or an array's and the copy, <c>fa[3]</c> (Part 12c); -1 for no copy.</summary>
        private static bool TryCopy(string step, out string name, out int copy)
        {
            copy = -1;
            name = step;
            int open = step.IndexOf('[');
            if (open < 0)
                return true;
            name = step.Substring(0, open);
            return step.EndsWith("]", StringComparison.Ordinal)
                && int.TryParse(step.Substring(open + 1, step.Length - open - 2), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out copy);
        }

        /// <summary>The design path of the instance stepped into, under the design's <paramref name="designPath"/>.</summary>
        private string InstancePathUnder(string designPath)
        {
            string path = designPath;
            for (int i = 0; i < _path.Count; i++)
            {
                string step = _path[i];
                bool inCode = i < _codeSteps.Count && _codeSteps[i] != null;
                path += step.EndsWith("]", StringComparison.Ordinal) && !inCode ? "." + step + "." + BoardCompiler.ArrayInstance : "." + step;
            }
            return path;
        }

        /// <summary>The drawing of the module stepped into, its signals read under the instance stepped through.</summary>
        private SchematicLayout LayoutOf(Project project, CompiledProject compiled)
        {
            double started = _now();
            string shown = ModuleOn(project, _path, out _, _codeSteps);
            SchematicLayout layout = null;
            _shownDrawing = null;
            if (project.Find(shown)?.IsWritten == true && !_codeChosen.Contains(shown))
            {
                // Built as the module opens, now that it opens as its drawing: anything that cannot be drawn is shown as its
                // code, never a project that will not open (the review of #111).
                try
                {
                    layout = DrawingLayout(project, compiled, InstancePathUnder(compiled.DesignPath), shown);
                }
                catch (Exception)
                {
                    layout = null;
                    _shownDrawing = null;
                    _drawing = null;
                    _drawnModules = null;
                }
            }
            layout ??= DocumentSchematic.Build(project, compiled, shown, InstancePathUnder(compiled.DesignPath),
                m => RoutesOf(project, m));
            _slowest = Math.Max(_slowest, _now() - started);
            return layout;
        }

        private double _slowest;

        /// <summary>
        /// The slowest the document took to draw, or its timing to work out, since this was last asked -- by the session's
        /// clock, in milliseconds -- and forgotten as it is told: what tells a browser it is slow (<see cref="DesktopHint"/>).
        /// The slowest, not the last: an edit draws the document twice, the second time from routes the first made, and the
        /// last alone said 6 ms of an edit that took 500 (the 15g-7 review).
        /// </summary>
        public double TakeSlowestMilliseconds()
        {
            double slowest = _slowest;
            _slowest = 0;
            return slowest;
        }

        private IReadOnlyList<Module> _routedModules;
        private Module _routedModule;
        private Dictionary<int, IReadOnlyList<Point>> _routes;

        /// <summary>
        /// Every wire of <paramref name="module"/> routed, once a document (Part 15g): the drawing, the canvas's hit map and a
        /// wire being drawn each routed the whole module for themselves, two and three times an edit. Kept by the module and
        /// the project's modules -- a block's outline is its module's -- so an edit to anything else, an input's steps, keeps
        /// them. Shared: nothing that asks may change what it is given.
        /// </summary>
        public IReadOnlyDictionary<int, IReadOnlyList<Point>> RoutesOf(Project project, Module module)
        {
            if (!ReferenceEquals(module, _routedModule) || !ReferenceEquals(project.Modules, _routedModules))
            {
                _routes = WireGeometry.Wires(project, module);
                _routedModule = module;
                _routedModules = project.Modules;
            }
            return _routes;
        }

        private void Stepped()
        {
            Relayout();
            StepVersion++;
        }

        // -----------------------------------------------------------------
        // The canvas's edits (Part 10a)
        // -----------------------------------------------------------------

        // -----------------------------------------------------------------
        // Written blocks (Part 12d)
        // -----------------------------------------------------------------

        /// <summary>
        /// The editor's document of each written module whose code has been shown, by module, kept for as long as the session
        /// is (Ahmad, 2026-11-03): what was typed into one and not applied -- text with an error, which never applies, or text
        /// within the pause -- is its draft, there again when its code is shown again, whatever was shown between.
        /// </summary>
        private readonly Dictionary<string, CodeDocument> _codes = new Dictionary<string, CodeDocument>(StringComparer.Ordinal);

        /// <summary>
        /// Changes each time anything typed into a written module changes, or what the document applied of it: what tells the
        /// workbench <see cref="Drafts"/> may need keeping in the save.
        /// </summary>
        public int DraftsVersion { get; private set; }

        internal void TypingChanged() => DraftsVersion++;

        /// <summary>
        /// The text typed into each written module and not applied, by module -- on screen or kept from before, the editor
        /// following any undo or edit of the drawing that changed the module under it first: what the workbench keeps in the
        /// save beside the document, and gives back to the session it opens next (Ahmad, 2026-11-03). Made afresh each ask.
        /// </summary>
        public IReadOnlyDictionary<string, string> Drafts
        {
            get
            {
                var drafts = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, CodeDocument> each in _codes)
                    if (Typed(each.Value) is CodeDocument code)
                        drafts[code.Module] = code.Text;
                return drafts;
            }
        }

        /// <summary>
        /// <paramref name="code"/> if its module is still there and it has text typed and not applied -- a written module's, or
        /// a drawn one's typed as code (5.1) -- the document followed first; else null.
        /// </summary>
        private CodeDocument Typed(CodeDocument code)
        {
            if (code == null || Project.Find(code.Module) == null)
                return null;
            code.Follow();
            return code.Pending ? code : null;
        }

        /// <summary>
        /// Every written module's text typed and not applied -- on screen, or kept while its drawing is up or since it was
        /// stepped out of -- applied now, as the pause would apply it: what EXPORT, the hand-in, the lock and CHECK do first,
        /// so that what they take is what the student typed. Done when nothing typed is left; refused at the first text that
        /// does not apply, with what is wrong with it, <paramref name="module"/> saying whose it is.
        /// </summary>
        public EditResult ApplyTyping(out string module)
        {
            module = null;
            if (_codes.Count == 0)
                return EditResult.Ok();

            // The code on screen first, then the rest as they were shown.
            var typed = new List<CodeDocument>(_codes.Count);
            if (_codes.TryGetValue(Module, out CodeDocument shown))
                typed.Add(shown);
            foreach (CodeDocument code in _codes.Values)
                if (!ReferenceEquals(code, shown))
                    typed.Add(code);

            foreach (CodeDocument code in typed)
            {
                if (Typed(code) == null)
                    continue;
                EditResult applied = code.Apply();
                if (!applied.Done)
                {
                    module = code.Module;
                    return applied;
                }
            }
            return EditResult.Ok();
        }

        /// <summary>
        /// <see cref="ApplyTyping"/> for what takes the document as it is -- EXPORT, the hand-in, the lock, CHECK -- in the chip's
        /// words: null once nothing typed is left; else why <paramref name="outcome"/> ("exported", "handed in", "locked",
        /// "checked") did not happen, naming the module whose text does not apply, and, where that text is not on screen --
        /// kept since its module was stepped out of, or while its drawing is up -- how to reach it.
        /// </summary>
        public string WhyTypingStops(string outcome)
        {
            EditResult applied = ApplyTyping(out string module);
            if (applied.Done)
                return null;
            return module == Module && ShowsCode
                ? module + "'s code on screen does not apply, so it is not " + outcome + ": " + applied.Refusal
                : module + "'s code, typed and not applied, does not apply, so it is not " + outcome + " -- open its code to mend it or REVERT it: "
                  + applied.Refusal;
        }

        /// <summary>
        /// Whether the module shown is shown as code: a written one, CODE chosen for it or no drawing of it could be made; or,
        /// since 5.1, a drawn one CODE was chosen for (<see cref="DrawnAsCode"/>), typed into as it prints.
        /// </summary>
        public bool ShowsCode => ShowsWritten ? !ShowsDrawingOfCode : DrawnAsCode;

        /// <summary>
        /// Whether the module shown is drawn and shown as its code (5.1): CODE pressed over a drawn circuit. Nothing changes
        /// until what is typed applies, which makes it a written module -- one step, which Ctrl+Z takes back -- and DRAWING
        /// before then goes back to the drawing as it was. Its circuit takes no edit meanwhile (<see cref="CodeShownRefusal"/>).
        /// </summary>
        public bool DrawnAsCode => !ShowsWritten && _codeChosen.Contains(Module) && CanShowCode;

        /// <summary>
        /// Whether the module shown can be shown as code -- the CODE / DRAWING switch's to show (5.1): any module, written or
        /// drawn, but a drawn one where code is not allowed (<see cref="CodeAllowed"/>).
        /// </summary>
        public bool CanShowCode => Project.Find(Module) is Module shown && (shown.IsWritten || CodeAllowed);

        /// <summary>
        /// Whether a drawn module may be typed as code (5.1): true but in an exercise that may not be answered in code, where
        /// the workbench sets it false and its drawn modules show no CODE.
        /// </summary>
        public bool CodeAllowed { get; set; } = true;

        /// <summary>What an edit of a drawn circuit shown as its code is told (5.1).</summary>
        public const string CodeShownRefusal = "The circuit is shown as its code: type there, or press DRAWING to edit the drawing.";

        /// <summary>How a drawn module reads as code where that is not as it prints, or null: an exercise's answer, under its header.</summary>
        private readonly Func<Project, string, string> _writtenAs;

        // A drawn module's text as code, worked out once for each document (TextOf).
        private Project _textsOf;
        private readonly Dictionary<string, string> _texts = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// The text <paramref name="module"/> is typed into as: a written module's own; a drawn one's (5.1) as the session's
        /// written-as function gives it -- an exercise's answer under its header -- or as it prints, the text the CODE tab shows,
        /// without the comment that says it was drawn, or a new written module's template where nothing is drawn in it yet.
        /// Worked out once for each document, so asking it every frame costs nothing between edits. Null for no such module.
        /// </summary>
        public string TextOf(string module)
        {
            Module found = module != null ? Project.Find(module) : null;
            if (found == null)
                return null;
            if (found.IsWritten)
                return found.Source;
            if (!ReferenceEquals(_textsOf, Project))
            {
                _textsOf = Project;
                _texts.Clear();
            }
            if (_texts.TryGetValue(module, out string kept))
                return kept;

            string text = _writtenAs?.Invoke(Project, module);
            if (text == null && found.Parts.Count == 0)
                text = WrittenModules.Template(module);
            if (text == null)
            {
                CodeListing listing = Listing;
                int file = listing.FileOf(module);
                text = file >= 0 ? BoardPrinter.ModuleText(listing.Files[file].Text, module) : null;
            }
            text ??= WrittenModules.Template(module);
            _texts[module] = text;
            return text;
        }

        /// <summary><paramref name="module"/> as the written module <paramref name="source"/> makes it: its name, comment and id count kept.</summary>
        internal static Module AsWritten(Module module, string source) =>
            new Module { Name = module.Name, Comment = module.Comment, Source = source, NextId = module.NextId };

        /// <summary>
        /// How many times a drawn module has become code since the session opened (5.1): text typed into it applied. The
        /// workbench says once, in an exercise, what a written answer is held to.
        /// </summary>
        public int DrawnWritten { get; private set; }

        /// <summary>Whether the module shown is written, as its code or as the drawing of its code (Part 15h-4).</summary>
        public bool ShowsWritten => Project.Find(Module)?.IsWritten == true;

        /// <summary>
        /// Whether the written module shown is shown as the drawing of its code (Part 15h-4): what it builds, as the circuit's
        /// window draws any circuit, its values the run's. **A written module opens as its drawing** -- a double-click on its
        /// block showed its code, and Ahmad wanted the drawing first, CODE a click away (2026-10-29) -- unless CODE was chosen
        /// for it, which is remembered, or its code cannot be drawn: code that does not elaborate shows its text and faults.
        /// </summary>
        public bool ShowsDrawingOfCode => _shownDrawing != null && _shownDrawing.Module.Name == Module && !_codeChosen.Contains(Module)
            && ShowsWritten;

        // The modules CODE was chosen for: their text shown rather than their drawing -- a written module's, or a drawn one's
        // as it prints (5.1).
        private readonly HashSet<string> _codeChosen = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// The text typed into the written module shown and not yet applied, on screen or kept while its drawing is up -- what
        /// EXPORT has to apply or refuse, as it does with the code on screen (the review of #111: typed, then DRAWING, then
        /// EXPORT handed over the older code without a word). Followed to the document first: an edit of the drawing or an
        /// undo since sets aside what was typed against the code before (the 16d sweep). Null for none.
        /// </summary>
        public CodeDocument PendingCode => _codes.TryGetValue(Module, out CodeDocument code) ? Typed(code) : null;

        /// <summary>
        /// The written module <paramref name="module"/> shown as its code from now on -- what + CODE and an imported course
        /// template ask, since the student is about to type -- and drawn afresh if it is the one shown.
        /// </summary>
        public void ShowCodeOf(string module)
        {
            if (module == null || !_codeChosen.Add(module))
                return;
            if (module == Module)
                Stepped();
        }

        /// <summary>
        /// Whether the drawing of code shown draws its small operators and muxes as their gates (Part 15h-4, GATES): a sum of
        /// 4-bit numbers as the textbook's ripple of full adders. Remembered for each module, as the drawing is.
        /// </summary>
        public bool ShowsGatesOfCode => ShowsDrawingOfCode && _gatesOfCode.Contains(Module);

        private readonly HashSet<string> _gatesOfCode = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>How many operators and muxes the drawing of code shown draws as their gates: none while GATES is off, or none is small enough.</summary>
        public int GatesOpened => ShowsGatesOfCode ? ShownDrawing?.Opened ?? 0 : 0;

        /// <summary>
        /// Draws the drawing of code shown with its small operators and muxes as their gates, or as their boxes again -- the
        /// boxes kept, and why returned, where the gates would be more parts than <see cref="GatesCap"/>; null otherwise.
        /// </summary>
        public string DrawGates(bool gates)
        {
            if (!ShowsDrawingOfCode)
                return null;
            if (gates && GatesCap is int cap && !_gatesOfCode.Contains(Module) && ShownDrawing != null && _drawnNetlist != null)
            {
                int parts;
                try
                {
                    parts = RtlDrawing.PartsOf(Project, _drawnNetlist, gates: true);
                }
                catch (Exception)
                {
                    parts = 0;   // the drawing it would make throws as well, and is caught where it is made, the code shown
                }
                if (parts > cap)
                    return GatesCapRefusal(parts, cap);
            }
            if (gates ? !_gatesOfCode.Add(Module) : !_gatesOfCode.Remove(Module))
                return null;
            Stepped();   // drawn afresh and fitted, as DRAWING is
            return null;
        }

        /// <summary>
        /// The most parts GATES draws at once, or null for no limit: set by the view in a browser (Part 15h-6, Ahmad's choice,
        /// 2026-11-01), where a drawing of a thousand gates takes seconds to make and route. The desktop opens them all. Held
        /// wherever the drawing is made, not only as GATES is pressed (<see cref="TakeGatesRefusal"/>).
        /// </summary>
        public int? GatesCap { get; set; }

        private string _gatesRefusal;

        /// <summary>
        /// Why a drawing with GATES on was drawn as its boxes since this was last asked -- more parts than <see cref="GatesCap"/>
        /// once its code or its instance changed under GATES -- or null; forgotten as it is told.
        /// </summary>
        public string TakeGatesRefusal()
        {
            string said = _gatesRefusal;
            _gatesRefusal = null;
            return said;
        }

        /// <summary>
        /// The cap a browser sets: past the gates of the pipelined and single-cycle processors' controllers (451 and 470
        /// parts), short of the multicycle's (1,004), a third of a second to make and route on the desktop (Part 15h-6a's
        /// measure) and several times that in a browser.
        /// </summary>
        public const int BrowserGatesCap = 800;

        /// <summary>What GATES says where its gates would be more parts than <see cref="GatesCap"/>: the boxes stay, and the desktop version opens them.</summary>
        public static string GatesCapRefusal(int parts, int cap) =>
            $"GATES would draw {parts} parts, more than a browser draws at once ({cap}), so the boxes stay: the desktop version of BitSorter opens them all.";

        /// <summary>
        /// The controller the written module shown is, as the textbook draws one, read from its code (Part 15h-6e,
        /// <see cref="ControllerReader"/>): a state machine's states and arrows, a decoder's table. Null where the module is no
        /// controller, or is shown as its code.
        /// </summary>
        public ControllerReading Controller
        {
            get
            {
                if (!ShowsDrawingOfCode || _drawnTree == null)
                    return null;
                if (!ReferenceEquals(_controllerTree, _drawnTree) || _controllerModule != Module)
                {
                    _controllerTree = _drawnTree;
                    _controllerModule = Module;
                    _controller = null;
                    ModuleDeclaration declaration = _drawnTree.Modules.Find(m => m.Name == Module);
                    ControllerReading reading = declaration != null ? ControllerReader.Read(_drawnTree, declaration, out _) : null;

                    // Held to the run's own netlist of the instance before it is shown: a reading the engine does not bear out
                    // is never drawn, and the module is shown as its code builds instead (the review of 15h-6e). Kept only once
                    // it is borne out, so a check that throws leaves none to be shown unchecked on the next ask (the 16d sweep).
                    if (reading != null && _drawnDesign != null && _drawnNetlist != null
                        && ControllerCheck.Why(reading, _drawnDesign, _drawnNetlist, _drawnPath) != null)
                        reading = null;
                    _controller = reading;
                }
                return _controller;
            }
        }

        private ControllerReading _controller;
        private SyntaxTree _controllerTree;
        private string _controllerModule;
        private readonly Dictionary<string, bool> _controllerChosen = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>
        /// Whether the circuit's window shows the module as the controller it is rather than as its drawing: as DIAGRAM or
        /// DRAWING last chose for the module, kept as CODE is; and before any choice, as <see cref="OpensAsController"/> says.
        /// </summary>
        public bool ShowsController => Controller is ControllerReading reading
            && (_controllerChosen.TryGetValue(Module, out bool chosen) ? chosen : OpensAsController(reading));

        /// <summary>
        /// Whether a module opens as the controller it is: the reading is the whole of it, and it is a state machine or sets
        /// several signals a row -- a control table. A one-output case is a function, which its drawing and the LOGIC tab show
        /// better: the seven-segment sample stays a drawing (the review of 15h-6e). The traffic light, whose
        /// counter the diagram leaves out, opens on its drawing too; DIAGRAM shows it.
        /// </summary>
        public static bool OpensAsController(ControllerReading reading)
        {
            if (reading == null || !reading.Whole)
                return false;
            if (reading.Machine != null)
                return true;
            // Asked through ShowsController many times a frame: by index, never an enumerator on Mono's heap (Part 16e).
            for (int t = 0; t < reading.Tables.Count; t++)
                if (reading.Tables[t].Columns.Count >= 2)
                    return true;
            return false;
        }

        /// <summary>Shows the module as the controller it is (DIAGRAM), or as its drawing again (DRAWING); kept for the module.</summary>
        public void DrawController(bool shown)
        {
            if (Controller == null)
                return;
            _controllerChosen[Module] = shown;
        }

        /// <summary>What an edit of the circuit is told while it is shown as a controller.</summary>
        public const string ControllerRefusal = "This is the controller as the textbook draws it: press DRAWING to edit its drawing.";

        private int[] _rows = Array.Empty<int>();

        /// <summary>
        /// Where the controller shown is at the time shown: its state, the state it came from, and the row each table's subject
        /// picks -- -1 for none -- read off the run (<see cref="History.ValueBefore"/>). The rows' array is reused.
        /// </summary>
        public ControllerMoment ControllerNow()
        {
            ControllerReading reading = Controller;
            WorkbenchModel model = Run?.Model;
            if (reading == null || model == null || _drawnPath == null)
                return new ControllerMoment(-1, -1, Array.Empty<int>());
            Design design = model.Session.Design;
            History history = model.Session.History;
            long time = (long)Math.Floor(model.Time);
            LookUpWhatIsLit(reading, design);
            int state = -1, from = -1;
            if (reading.Machine is MachineReading machine && _litRegister is SignalId register)
            {
                state = machine.StateOf(history.ValueAt(register, time));
                from = machine.StateOf(history.ValueBefore(register, time));
            }
            if (_rows.Length != reading.Tables.Count)
                _rows = new int[reading.Tables.Count];
            for (int t = 0; t < reading.Tables.Count; t++)
                _rows[t] = _litSubjects[t] is SignalId subject ? reading.Tables[t].RowOf(history.ValueAt(subject, time)) : -1;
            return new ControllerMoment(state, from, _rows);
        }

        // The signals ControllerNow reads -- the state register and each table's subject, null for one the design has not --
        // and the reading, the design and the path they were looked up for. Asked every frame a controller is shown, it made
        // each one's full name again to look it up (Part 16e); a replay taking over is another design, a step another path.
        private SignalId? _litRegister;
        private SignalId?[] _litSubjects = Array.Empty<SignalId?>();
        private ControllerReading _litOf;
        private Design _litIn;
        private string _litAt;

        private void LookUpWhatIsLit(ControllerReading reading, Design design)
        {
            if (ReferenceEquals(reading, _litOf) && ReferenceEquals(design, _litIn) && _drawnPath == _litAt)
                return;
            _litOf = reading;
            _litIn = design;
            _litAt = _drawnPath;
            _litRegister = reading.Machine != null && design.TryFind(_drawnPath + "." + reading.Machine.Register, out SignalId register)
                ? register : (SignalId?)null;
            _litSubjects = new SignalId?[reading.Tables.Count];
            for (int t = 0; t < reading.Tables.Count; t++)
                _litSubjects[t] = design.TryFind(_drawnPath + "." + reading.Tables[t].Subject, out SignalId subject) ? subject : (SignalId?)null;
        }

        /// <summary>
        /// Shows the module shown as a drawing, or as its code: a written module as the drawing of its code or its text, and
        /// since 5.1 a drawn one as its drawing or as the code it prints as, to type into (<see cref="DrawnAsCode"/>) -- the
        /// CODE / DRAWING switch. No step: only what is shown changes.
        /// </summary>
        public void DrawCode(bool drawn)
        {
            if (!CanShowCode)
                return;
            if (drawn ? !_codeChosen.Remove(Module) : !_codeChosen.Add(Module))
                return;
            Stepped();   // as a step inside: drawn afresh and fitted, not kept in place (the review of #108)
        }

        /// <summary>What an edit the drawing of code takes no part in is told: it is the code's, and changes with it.</summary>
        public const string DrawingRefusal = "This is the drawing of the code: change the code to change it.";

        /// <summary>What reshaping or routing a wire of the drawing of code is told: it routes its own wires (Part 15h-4f).</summary>
        public const string ArrangeRefusal = "The drawing of code routes its own wires: move a part, and its wires are routed again.";

        /// <summary>What a move of the drawing of code with GATES on is told: the boxes are what is arranged (the review of #119).</summary>
        public const string GatesArrangeRefusal = "Press BOXES to move its parts: with GATES on, the gates opened are laid out by themselves.";

        /// <summary>What an edit of the drawing of code with GATES on is told: the code is written from the boxes.</summary>
        public const string GatesRefusal = "Press BOXES to edit the drawing: its code is written from the boxes, not from their gates.";

        /// <summary>What the first edit of a module's drawing of code is told, while the question is asked.</summary>
        public const string RewriteAsked = "First, a question: writing the code again from the drawing.";

        /// <summary>The question the first edit of a module's drawing of code asks (Part 15h-4g).</summary>
        public const string RewriteQuestion =
            "Edit the drawing? This module's code is written again from it: the comments inside it go, and its case statements, loops and expressions become the assigns, gates and instances drawn. Ctrl+Z brings the code back.";

        // Moving and turning on a drawing of code: refused, by the lock first.
        private EditResult? OnTheDrawing => Untouchable ?? (ShowsDrawingOfCode ? EditResult.Refused(ArrangeRefusal) : (EditResult?)null);

        /// <summary>
        /// An edit of the circuit shown (Part 15h-4g): on a drawn module, <paramref name="edit"/> made by the document's editor
        /// as it always was; on the drawing of a written module's code, unlocked, made on the drawing and written into the
        /// module's code (<see cref="DrawingPrinter"/>) -- one undo step, the drawing made again from it -- once the drawing is
        /// known to be its code (<see cref="WhyNotWrite"/>) and, the first time for the module, the question asked.
        /// </summary>
        private EditResult Edit(Func<BoardEditor, string, EditResult> edit, Func<EditResult, EditResult> after)
        {
            if (Untouchable is EditResult locked)
                return locked;
            if (!ShowsDrawingOfCode)
                return after(edit(Editor, Module));

            RtlDrawing drawing = ShownDrawing;
            if (ShowsGatesOfCode)
                return EditResult.Refused(GatesRefusal);
            if (WhyNotWrite(drawing) is string why)
                return EditResult.Refused(why);
            if (!_rewriting.Contains(Module))
            {
                _pendingRewrite = () => Edit(edit, after);
                _pendingProject = Project;
                _pendingStep = StepVersion;
                RewriteAsks++;
                return EditResult.Refused(RewriteAsked);
            }

            var onDrawing = new BoardEditor(drawing.Project);
            EditResult done = edit(onDrawing, drawing.Module.Name);
            if (!done.Done || ReferenceEquals(onDrawing.Project, drawing.Project))
                return done;   // refused, or nothing changed: the code as it is
            if (!OnlyTheModule(drawing.Project, onDrawing.Project, drawing.Module.Name))
                return EditResult.Refused(BeyondTheCodeRefusal);
            string source = DrawingPrinter.Print(Project, drawing, onDrawing.Project.Find(drawing.Module.Name), out why);
            if (source == null)
                return EditResult.Refused(why);
            EditResult written = Edited(Editor.SetSource(Module, source));
            return written.Done ? EditResult.Ok() : written;   // its ids were the drawing's, which is drawn again
        }

        /// <summary>What an edit of the drawing of code that would change more than the module's code is told.</summary>
        public const string BeyondTheCodeRefusal =
            "Only this module's code is written from its drawing: set a clock or a reset in INPUTS, and a library in TIMING.";

        /// <summary>
        /// Whether <paramref name="after"/> differs from <paramref name="before"/> in <paramref name="module"/> alone: an inspector
        /// field on a clock or a reset changes the stimulus, and a library the settings, which code written from the drawing
        /// does not carry, so such an edit is refused rather than lost (the review of #117).
        /// </summary>
        private static bool OnlyTheModule(Project before, Project after, string module)
        {
            if (!ReferenceEquals(before.Stimulus, after.Stimulus) || !ReferenceEquals(before.Settings, after.Settings)
                || before.Bench != after.Bench || before.Top != after.Top || before.Modules.Count != after.Modules.Count)
                return false;
            for (int i = 0; i < before.Modules.Count; i++)
                if (before.Modules[i].Name != module && !ReferenceEquals(before.Modules[i], after.Modules[i]))
                    return false;
            return true;
        }

        private readonly HashSet<string> _rewriting = new HashSet<string>(StringComparer.Ordinal);
        private Func<EditResult> _pendingRewrite;
        private Project _pendingProject;
        private int _pendingStep;

        /// <summary>
        /// What a part of the drawing of code shown does, in a sentence in its operands' names (<see cref="RtlDrawing.Describe"/>,
        /// Part 15h-4e) -- what the inspector says of an operator, a mux, a slice, a match the drawing makes up -- or null.
        /// </summary>
        public string DescribePart(int part) => ShownDrawing?.Describe(part);

        /// <summary>
        /// What the code's own comments say of <paramref name="part"/> (Ahmad, 2026-11-02: every part of the processors
        /// described): on the drawing of code, the comment for the line it comes from (<see cref="CodeComments.For"/>); for a
        /// block with none of its own, anywhere, the comment over its module -- a written one's, else a drawn one's comment.
        /// Null where the code says nothing.
        /// </summary>
        public string CommentOfPart(int part)
        {
            Module shown = Project.Find(Module);
            int line = LineOfPart(part);
            string said = line > 0 && shown != null && shown.IsWritten ? CodeComments.For(shown.Source, line) : null;
            if (said == null && DrawnModule?.FindPart(part) is BlockPart block && Project.Find(block.Module) is Module of)
                said = of.IsWritten ? CodeComments.OverModule(of.Source) : string.IsNullOrWhiteSpace(of.Comment) ? null : of.Comment.Trim();
            return said;
        }

        /// <summary>
        /// The line of its module's own code a part of the drawing of code shown comes from, as the code's editor numbers it
        /// (<see cref="RtlDrawing.LineOf"/>, Part 15h-5); 0 for none, and over anything but the drawing -- its code, a
        /// controller's diagram, a drawn module.
        /// </summary>
        public int LineOfPart(int part) => ShowsController ? 0 : ShownDrawing?.LineOf(part) ?? 0;

        /// <summary>The parts of the drawing of code shown that line <paramref name="line"/> of its module's code makes (<see cref="LineOfPart"/>); none over anything else.</summary>
        public IReadOnlyList<int> PartsOnLine(int line) =>
            ShowsController || ShownDrawing == null ? Array.Empty<int>() : ShownDrawing.PartsOn(line);

        /// <summary>
        /// Whether an edit of the drawing of code waits on <see cref="RewriteQuestion"/>: the workbench asks it. Only over the
        /// document and the drawing it was asked of -- a step anywhere, Alt+Up included, which closes no question, drops it:
        /// answered over the parent, the edit was made there with the drawing's ids (the 16d sweep).
        /// </summary>
        public bool AsksToRewrite => _pendingRewrite != null && ReferenceEquals(_pendingProject, Project) && _pendingStep == StepVersion;

        /// <summary>How many times an edit has asked <see cref="RewriteQuestion"/>: the workbench asks once for each.</summary>
        public int RewriteAsks { get; private set; }

        /// <summary>
        /// Whether the drawing of code shown takes an edit now (Part 15h-4g): unlocked, with GATES off -- what the canvas lets a
        /// wire be drawn on and PARTS offers parts for. The edit itself may still be refused, saying why.
        /// </summary>
        public bool EditsDrawingOfCode => ShowsDrawingOfCode && !ShowsGatesOfCode && !_locked;

        /// <summary>
        /// The question answered (Part 15h-4g): yes, and the edit that asked is made -- and no edit of the module's drawing asks
        /// again; no, and it is dropped.
        /// </summary>
        public EditResult AnswerRewrite(bool yes)
        {
            Func<EditResult> pending = AsksToRewrite ? _pendingRewrite : null;
            _pendingRewrite = null;
            _pendingProject = null;
            if (pending == null || !yes)
                return EditResult.Refused(DrawingRefusal);
            _rewriting.Add(Module);
            return pending();
        }

        /// <summary>
        /// Why the drawing of code shown cannot be written as its module's code, or null (Part 15h-4g): what the drawing does
        /// not show, a part no expression is, or -- written again unedited -- a difference from what the code does on random
        /// values (<see cref="DrawingPrinter.Differs"/>). Worked out once for each text of the module.
        /// </summary>
        private string WhyNotWrite(RtlDrawing drawing)
        {
            Module module = Project.Find(Module);
            if (module == null || drawing == null)
                return DrawingRefusal;
            if (_written.TryGetValue(Module, out (string Source, string Why) known) && known.Source == module.Source)
                return known.Why;
            string why = _drawnNetlist == null || _drawnDesign == null
                ? DrawingRefusal
                : DrawingPrinter.Differs(Project, _drawnNetlist, _drawnDesign, drawing);
            _written[Module] = (module.Source, why);
            return why;
        }

        private readonly Dictionary<string, (string Source, string Why)> _written = new Dictionary<string, (string, string)>(StringComparer.Ordinal);

        /// <summary>
        /// The document locked against change (Part 15h-4d, asked 2026-10-29; an imported project opens locked): every edit
        /// of its circuit and its code is refused, saying how to unlock it -- placing, wiring, moving, turning, deleting,
        /// pasting, routing, the inspector, MAKE BLOCK, the code, a module added, replaced or deleted, a testbench converted,
        /// its gate library, which retimes its gates -- and so is an undo or a redo that would change them. Nothing else is:
        /// its inputs and a test of them and its unit are tried as before, and a copy is taken. Not an edit itself: no undo step, the run not made
        /// again; the workbench keeps it in the save beside the document.
        /// </summary>
        public bool Locked
        {
            get => _locked;
            set
            {
                _locked = value;
            }
        }

        private bool _locked;

        /// <summary>What an edit of a locked document is told.</summary>
        public const string LockedRefusal = "Locked: press the lock at the circuit's corner to change it.";

        private EditResult? Unchangeable => _locked ? EditResult.Refused(LockedRefusal) : (EditResult?)null;

        /// <summary>Why the circuit shown takes no edit on the canvas: locked, or shown as the controller it is (Part 15h-6e); null where it does.</summary>
        private EditResult? Untouchable => Unchangeable ?? (ShowsController ? EditResult.Refused(ControllerRefusal)
            : DrawnAsCode ? EditResult.Refused(CodeShownRefusal) : (EditResult?)null);

        /// <summary>
        /// Why the circuit shown takes no edit -- the drawing of code's or the lock's reason -- or null: asked before a name
        /// is asked for, so MAKE BLOCK refuses at once rather than after the name (the review of the lock).
        /// </summary>
        public string WhyNotChange => Unchangeable?.Refusal ?? (ShowsDrawingOfCode ? DrawingRefusal : DrawnAsCode ? CodeShownRefusal : null);

        /// <summary>Why no code can be added or changed -- the lock -- or null: asked before + CODE asks a name.</summary>
        public string WhyNotChangeCode => Unchangeable?.Refusal;

        /// <summary>
        /// Whether two projects' modules are the same, one by one: a library chosen builds its list afresh and keeps every
        /// module it retimes nothing in (the review of the lock: compared as lists, its step never went back while locked).
        /// </summary>
        private static bool SameModules(IReadOnlyList<Module> a, IReadOnlyList<Module> b)
        {
            if (ReferenceEquals(a, b))
                return true;
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
                if (!ReferenceEquals(a[i], b[i]))
                    return false;
            return true;
        }

        /// <summary>
        /// Why the last edit cannot be taken back now -- the document is locked and the step would change its circuit or its
        /// code -- or null. A step of its inputs, its library or its unit leaves the modules as they were, and goes back.
        /// </summary>
        public string WhyNotUndo => _locked && Editor.UndoTarget is Project before && !SameModules(before.Modules, Project.Modules) ? LockedRefusal : null;

        /// <summary>As <see cref="WhyNotUndo"/>, for making the edit last taken back again.</summary>
        public string WhyNotRedo => _locked && Editor.RedoTarget is Project after && !SameModules(after.Modules, Project.Modules) ? LockedRefusal : null;

        private IReadOnlyList<Module> _drawnModules;
        private string _drawnPath;
        private bool _drawnGates;
        private RtlDrawing _drawing;

        /// <summary>The drawing of code the circuit's window shows now; null for none (the review of #109: a stale one was stepped through).</summary>
        private RtlDrawing ShownDrawing => ShowsDrawingOfCode ? _shownDrawing : null;

        private RtlDrawing _shownDrawing;

        /// <summary>
        /// The drawing of the written module at <paramref name="path"/>, made once for the document's modules and the instance
        /// stepped into: its code elaborated as the run elaborates it, its netlist drawn -- with <paramref name="gates"/>, its
        /// small operators and muxes as their gates, from the same netlist.
        /// </summary>
        private RtlDrawing DrawingOf(Project project, CompiledProject compiled, string path, string module, bool gates)
        {
            // The program chosen is the design's too (Part 15h-6c; the review: the drawing kept the last one's elaboration).
            bool same = ReferenceEquals(_drawnModules, project.Modules) && ReferenceEquals(_drawnParameters, project.Settings?.BenchParameters)
                && _drawnPath == path && _drawing?.Module.Name == module;
            if (same && _drawnGates == gates)
                return _drawing;
            if (!same)
            {
                _drawing = null;
                _drawnModules = null;
                Design design = DesignOf(project, compiled);
                if (design == null)
                    return null;
                RtlNetlist netlist = RtlExtractor.Of(design, path);
                if (netlist == null)
                    return null;
                _drawnNetlist = netlist;
                _drawnDesign = design;
                _drawnTree = compiled.Tree;
            }
            _drawing = RtlDrawing.Of(project, _drawnNetlist, module, gates, gates ? null : project.Find(module));   // the boxes' arrangement, never the gates'
            if (gates && GatesCap is int cap && _drawing.Module.Parts.Count > cap)
            {
                // Past the cap however GATES came to be on -- the code made bigger with it on, an import of the same name,
                // another instance's parameters: the boxes, and why told (the review of #123). Before the routing, which
                // is most of what the cap saves.
                _gatesOfCode.Remove(module);
                _gatesRefusal = GatesCapRefusal(_drawing.Module.Parts.Count, cap);
                gates = false;
                _drawing = RtlDrawing.Of(project, _drawnNetlist, module, false, project.Find(module));
            }
            _drawnGates = gates;
            _drawnModules = project.Modules;
            _drawnParameters = project.Settings?.BenchParameters;
            _drawnPath = path;
            return _drawing;
        }

        private RtlNetlist _drawnNetlist;
        private Design _drawnDesign;
        private SyntaxTree _drawnTree;

        /// <summary>The drawing of code laid out, its wires no signal holds valued from the netlist.</summary>
        private SchematicLayout DrawingLayout(Project project, CompiledProject compiled, string path, string module)
        {
            RtlDrawing drawing = DrawingOf(project, compiled, path, module, _gatesOfCode.Contains(module));
            if (drawing == null)
                return null;
            Netlist nets = Netlist.Of(drawing.Project, drawing.Module);
            SchematicLayout layout = DocumentSchematic.Build(drawing.Project, drawing.Module, nets, path, compiled.DesignPath, compiled.Cells,
                m => RoutesOf(drawing.Project, m), drawing.ExpressionOf);
            var rtlNetOf = new int[layout.Nets.Count];
            for (int i = 0; i < rtlNetOf.Length; i++)
            {
                Net net = nets.Named(layout.Nets[i].Name);
                int wire = net != null && net.Wires.Count > 0 ? net.Wires[0] : -1;
                int inner = wire >= 0 ? drawing.InnerOfWire(wire) : -1;
                rtlNetOf[i] = wire < 0 ? -1 : inner >= 0 ? -2 - inner : drawing.NetOfWire(wire);
            }
            layout.Drawn = new DrawnValues(_drawnNetlist, rtlNetOf, _drawnDesign, drawing);
            _shownDrawing = drawing;
            return layout;
        }

        /// <summary>
        /// The text of the written module shown, as its editor has it; null while the module shown is drawn, or is the drawing
        /// of its code. The same document each time its code is shown again (<see cref="_codes"/>), what was typed in it kept.
        /// </summary>
        public CodeDocument Code
        {
            get
            {
                if (!ShowsCode)
                    return null;
                string module = Module;
                if (!_codes.TryGetValue(module, out CodeDocument code))
                    _codes[module] = code = new CodeDocument(this, module);
                else
                    code.Follow();   // shown again after an undo of it: its editor is given the document's text, not the old
                return code;
            }
        }

        private CodeListing _listing = CodeListing.Empty;

        /// <summary>
        /// The SystemVerilog the document prints as (Part 12e), for the dock's CODE tab: printed again only once the document
        /// has changed, so asking every frame costs nothing between edits.
        /// </summary>
        public CodeListing Listing
        {
            get
            {
                if (!ReferenceEquals(_listing.Project, Project))
                    _listing = CodeListing.Of(Project);
                return _listing;
            }
        }

        private TimingView _timing = TimingView.Empty;

        private IReadOnlyList<BoardDiagnostic> _diagnostics = Array.Empty<BoardDiagnostic>(), _diagnosticsFrom;
        private string _overBudgetFrom;

        /// <summary>
        /// What the TRANSCRIPT lists of the document (Part 14g): its diagnostics, and while its library has a gate budget the
        /// design is over, one warning more saying so, from the TIMING tab's own count (<see cref="TimingView.OverBudget"/>).
        /// The same list until either changes, so the transcript is made again only then; and the timing is worked out for it
        /// only while there is a budget.
        /// </summary>
        public IReadOnlyList<BoardDiagnostic> Diagnostics
        {
            get
            {
                IReadOnlyList<BoardDiagnostic> document = Editor.Diagnostics;
                string over = OverBudget;
                if (over == null)
                    return document;
                if (!ReferenceEquals(document, _diagnosticsFrom) || over != _overBudgetFrom)
                {
                    _diagnostics = new List<BoardDiagnostic>(document) { new BoardDiagnostic(BitSorter.SystemVerilog.Syntax.DiagnosticSeverity.Warning, null, over) };
                    _diagnosticsFrom = document;
                    _overBudgetFrom = over;
                }

                return _diagnostics;
            }
        }

        /// <summary>The warning that the design is over its library's gate budget, or null (<see cref="TimingView.OverBudget"/>).</summary>
        public string OverBudget => (Project.Settings?.Library?.GateBudget ?? -1) < 0 ? null : Timing.OverBudget;

        /// <summary>
        /// The document's timing (Part 14b), for the dock's TIMING tab: worked out again only once the document has changed,
        /// as <see cref="Listing"/> is printed, so asking every frame costs nothing between edits.
        /// </summary>
        public TimingView Timing
        {
            get
            {
                // A part moved or a stimulus edited times as before, and costs nothing: the design is worked out again only
                // once it has changed (the 14b review timed a processor at 200 ms a time).
                if (!ReferenceEquals(_timing.Project, Project))
                {
                    if (TimingView.SameDesign(_timing.Project, Project))
                        _timing = _timing.For(Project);
                    else
                    {
                        double started = _now();
                        _timing = TimingView.Of(Project);
                        _slowest = Math.Max(_slowest, _now() - started);
                    }
                }
                return _timing;
            }
        }

        /// <summary>The written module shown given <paramref name="source"/> (<see cref="BoardEditor.SetSource"/>): one step, drawn now, and replayed.</summary>
        public EditResult SetSource(string source) => SetSourceOf(Module, source);

        /// <summary>The written module <paramref name="module"/>, shown or not, given <paramref name="source"/>: its editor's text applied.</summary>
        internal EditResult SetSourceOf(string module, string source)
        {
            if (Unchangeable is EditResult locked)
                return locked;
            Module found = Project.Find(module);
            if (found == null || found.IsWritten)
                return Edited(Editor.SetSource(module, source));

            // A drawn module typed as code (5.1): the text applied makes it written, one step that Ctrl+Z takes back.
            if (!CodeAllowed)
                return EditResult.Refused($"{module} is drawn, and this exercise is answered by drawing it.");
            EditResult written = Edited(Editor.ReplaceModule(AsWritten(found, source)));
            if (written.Done)
                DrawnWritten++;
            return written;
        }

        /// <summary>
        /// A new written module called <paramref name="name"/>, from the template (<see cref="BoardEditor.AddWrittenModule"/>):
        /// one step. Nothing uses it yet, so the run is as it was; PARTS offers a block of it.
        /// </summary>
        public EditResult AddWrittenModule(string name) => Unchangeable ?? Editor.AddWrittenModule(name);

        /// <summary>
        /// The whole project put back as it was imported (FILE, BACK TO AS IMPORTED, Part 15h-4d): one step, drawn and
        /// replayed, then locked as an import is when <paramref name="locked"/>. Not refused by the lock: it puts the circuit
        /// back rather than changing it by hand, and the workbench asks first; unlocked, Ctrl+Z brings the changes back.
        /// </summary>
        public EditResult PutBack(Project imported, bool locked)
        {
            EditResult result = Edited(Editor.ReplaceProject(imported));
            if (result.Done)
            {
                _codes.Clear();   // text typed and not applied goes too: the code as it came in, never broken text left read only (the review)
                TypingChanged();
                Locked = locked;
            }
            return result;
        }

        /// <summary>A module put in whole in place of the one of its name (<see cref="BoardEditor.ReplaceModule"/>, Part 15e), and replayed.</summary>
        public EditResult ReplaceModule(Module module) => Unchangeable ?? Edited(Editor.ReplaceModule(module));

        /// <summary>
        /// The module <paramref name="name"/> taken out of the project, its code or its drawing with it
        /// (<see cref="BoardEditor.RemoveModule"/>): one step. Nothing the run makes uses it, or it could not go, so the run
        /// is made again only for the written testbench, whose going hands the inputs back to the stimulus.
        /// </summary>
        public EditResult RemoveModule(string name)
        {
            if (Unchangeable is EditResult locked)
                return locked;
            bool bench = name == Project.Bench;
            EditResult result = Editor.RemoveModule(name);
            return bench ? Edited(result) : Laid(result);
        }

        /// <summary>Why <paramref name="name"/> cannot be taken out -- something uses it -- or null when it can (<see cref="BoardEditor.WhyNotRemoveModule"/>).</summary>
        public string WhyNotRemoveModule(string name) => Unchangeable?.Refusal ?? Editor.WhyNotRemoveModule(name);

        /// <summary>Places what <paramref name="entry"/> offers at <paramref name="at"/> (<see cref="PartsCatalog.Place"/>): drawn now, and replayed.</summary>
        public EditResult Place(CatalogEntry entry, Placement at) => Edit((editor, module) => PartsCatalog.Place(editor, module, entry, at), r => Edited(r));

        /// <summary>
        /// The parts of the module shown made into a block called <paramref name="name"/> (<see cref="BlockMaker.Make"/>, Part
        /// 12b): drawn now, and replayed -- the circuit doing exactly what it did. The result's id is the new instance's.
        /// </summary>
        public EditResult MakeBlock(IReadOnlyCollection<int> parts, string name) =>
            Untouchable ?? (ShowsDrawingOfCode ? EditResult.Refused(DrawingRefusal) : Edited(BlockMaker.Make(Editor, Module, parts, name)));

        /// <summary>Takes parts and wires away (<see cref="BoardEditor.RemoveParts"/>): drawn now, and replayed.</summary>
        public EditResult Remove(IEnumerable<int> parts, IEnumerable<int> wires = null) =>
            Edit((editor, module) => editor.RemoveParts(module, ExerciseKeeps(parts), wires), r => Edited(r));

        /// <summary>
        /// <paramref name="parts"/> less an exercise's ports, at its top (Part 15d): they are its test's, so a select-all and
        /// DEL, or a cut, takes everything round them and leaves them where they were (the #88 review: it was refused whole).
        /// </summary>
        private IEnumerable<int> ExerciseKeeps(IEnumerable<int> parts)
        {
            if (parts == null || !AtAnExercisesTop)
                return parts;
            Module top = ShowsDrawingOfCode ? DrawnModule : Project.TopModule;   // its drawing's ports, on the drawing of its code
            var kept = new List<int>();
            foreach (int id in parts)
                if (!(top?.FindPart(id) is PortPart))
                    kept.Add(id);
            return kept;
        }

        /// <summary>Draws a wire between two ends, a pin or a tap each, through <paramref name="route"/>'s bends (<see cref="BoardEditor.Connect"/>; Part 10b): drawn now, and replayed.</summary>
        public EditResult Connect(Endpoint from, Endpoint to, Route route = null) => Edit((editor, module) => editor.Connect(module, from, to, route), r => Edited(r));

        /// <summary>What the inspector's fields were changed to (<see cref="Inspector.Apply"/>; Part 10c), as one step: drawn now, and replayed.</summary>
        public EditResult Inspect(Inspection inspection, IReadOnlyDictionary<string, string> typed)
        {
            Project before = Project;
            return Edit((editor, module) => Inspector.Apply(editor, module, inspection, typed), r => ReferenceEquals(before, Project) ? r : Edited(r));
        }

        /// <summary>
        /// <paramref name="clip"/> pasted (<see cref="Clipboard.Paste"/>; Part 10d), one step: drawn now, and replayed. At an
        /// exercise's top its ports are the exercise's own, so a cut of everything, which left them, pastes back onto them.
        /// </summary>
        public EditResult Paste(Clip clip, List<int> parts, List<int> wires)
        {
            bool onDrawing = ShowsDrawingOfCode;
            List<string> named = null;
            EditResult result = Edit((editor, module) =>
            {
                EditResult pasted = Clipboard.Paste(editor, module, clip, parts, wires, ownPorts: AtAnExercisesTop);
                if (onDrawing && pasted.Done && parts != null)
                {
                    named = new List<string>(parts.Count);
                    Module on = editor.Project.Find(module);
                    foreach (int part in parts)
                        if (on?.FindPart(part)?.Name is string name)
                            named.Add(name);
                }
                return pasted;
            }, r => Edited(r));

            // On the drawing of code, what was pasted is written into the code and the drawing made again from it, every part
            // numbered afresh: the ids handed back were the drawing's before, naming other parts in the new one (the 16d
            // sweep). What was pasted is found again by its name, which the code keeps; its wires have none to keep.
            if (onDrawing && result.Done)
            {
                parts?.Clear();
                wires?.Clear();
                if (named != null && ShownDrawing is RtlDrawing drawing)
                    foreach (string name in named)
                        if (drawing.Module.FindPart(name) is Part part)
                            parts?.Add(part.Id);
            }
            return result;
        }

        /// <summary>Whether the module shown is an exercise's top, whose ports are its test's (Part 15d).</summary>
        private bool AtAnExercisesTop => Project.Settings?.Exercise != null && Module == Project.Top;

        /// <summary>
        /// <paramref name="wires"/> put back on the automatic route, their bends forgotten and a tap's place along its wire
        /// kept (Part 10d), as one step: drawn again, and nothing replayed.
        /// </summary>
        public EditResult AutoRoute(IReadOnlyCollection<int> wires)
        {
            if (OnTheDrawing is EditResult refused)
                return refused;
            Module module = Project.Find(Module);
            if (module == null || wires == null || wires.Count == 0)
                return EditResult.Refused("There is no wire selected to route again.");

            return Laid(Editor.Group(() =>
            {
                foreach (int wire in wires)
                {
                    double tapAt = module.Layout.Routes.TryGetValue(wire, out Route kept) ? kept.TapAt : 0.5;
                    EditResult done = Editor.Reroute(Module, wire, new Route { TapAt = tapAt });
                    if (!done.Done)
                        return done;
                }

                return EditResult.Ok();
            }));
        }

        /// <summary>Changes how a wire runs, its bends (<see cref="BoardEditor.Reroute"/>; Part 10b-2): drawn again, and nothing replayed.</summary>
        public EditResult Reroute(int wire, Route route) => OnTheDrawing ?? Laid(Editor.Reroute(Module, wire, route));

        /// <summary>Moves, turns or mirrors parts (<see cref="BoardEditor.MoveParts"/>): drawn again, and nothing replayed.</summary>
        public EditResult Move(IReadOnlyDictionary<int, Placement> to, bool continuing = false)
        {
            if (Untouchable is EditResult locked)
                return locked;
            if (!ShowsDrawingOfCode)
                return Laid(Editor.MoveParts(Module, to, continuing));

            // On the drawing of code, the parts put by hand, kept with the module by their keys, the code untouched (Part 15h-4f).
            if (ShowsGatesOfCode)
                return EditResult.Refused(GatesArrangeRefusal);
            RtlDrawing drawing = ShownDrawing;
            var keyed = new Dictionary<string, Placement>(StringComparer.Ordinal);
            if (to != null && drawing != null)
                foreach (KeyValuePair<int, Placement> part in to)
                    if (drawing.KeyOf(part.Key) is string key)
                        keyed[key] = part.Value;
            if (keyed.Count == 0)
                return EditResult.Refused("There is nothing to move.");
            return Laid(Editor.Arrange(Module, keyed, continuing));
        }

        /// <summary>
        /// TIDY (Part 15h-4f): on the drawing of code, what was put by hand forgotten and the drawing laid out by itself again;
        /// on a drawn circuit, its parts laid out as the drawing of code is and its wires' bends dropped
        /// (<see cref="BoardEditor.Tidy"/>). One step either way; refused locked, over code, and with nothing to tidy.
        /// </summary>
        public EditResult Tidy() => Untouchable ?? (ShowsDrawingOfCode ? Laid(Editor.Arrange(Module, null))
            : ShowsCode ? EditResult.Refused("TIDY lays out a drawing: press DRAWING to see one.")
            : Laid(Editor.Tidy(Module)));

        /// <summary>
        /// Whether TIDY would do something: on the drawing of code, boxes shown, with a part of it standing where it was put
        /// by hand; or on a drawn circuit not laid out as TIDY would lay it -- worked out once for each document. Whatever the
        /// lock, so the padlock never moves for it (the review of #119); pressed locked, TIDY says so.
        /// </summary>
        public bool CanTidy
        {
            get
            {
                if (ShowsDrawingOfCode)
                    return !ShowsGatesOfCode && ArrangedByHand(ShownDrawing);
                if (ShowsWritten || DrawnAsCode)
                    return false;
                if (!ReferenceEquals(_tidyAskedOf, Project) || _tidyAskedFor != Module)
                {
                    _tidyAskedOf = Project;
                    _tidyAskedFor = Module;
                    Module module = Project.Find(Module);
                    _untidy = module != null && module.Parts.Count > 0 && !Tidying.Is(Project, module);
                }
                return _untidy;
            }
        }

        private Project _tidyAskedOf;
        private string _tidyAskedFor;
        private bool _untidy;

        /// <summary>
        /// Whether a part of <paramref name="drawing"/> stands where it was put by hand: a key of the arrangement it is drawn
        /// with, a numbered one only while the code is the code it was put against. A place forgotten, or a signal gone, kept
        /// TIDY up with nothing to tidy (the review of #119).
        /// </summary>
        private bool ArrangedByHand(RtlDrawing drawing)
        {
            Module module = Project.Find(Module);
            if (drawing == null || module == null || module.Arrangement.Count == 0)
                return false;
            if (ReferenceEquals(_arrangedAskedOf, drawing) && ReferenceEquals(_arrangedFor, module))
                return _arranged;
            _arrangedAskedOf = drawing;
            _arrangedFor = module;
            _arranged = false;
            bool sameCode = module.ArrangedFor == module.Source;
            foreach (Part part in drawing.Module.Parts)
                if (drawing.KeyOf(part.Id) is string key && module.Arrangement.ContainsKey(key) &&
                    (sameCode || !key.StartsWith("cell:", StringComparison.Ordinal)))
                {
                    _arranged = true;
                    break;
                }
            return _arranged;
        }

        private RtlDrawing _arrangedAskedOf;
        private Module _arrangedFor;
        private bool _arranged;

        /// <summary>
        /// Turns the parts <paramref name="parts"/> by <paramref name="quarterTurns"/>, counter-clockwise, about their
        /// middle -- or, <paramref name="mirror"/>, mirrors them left to right about it -- as one: each part turned
        /// on its own place, and the places turned round the middle, which is kept on the grid so that every
        /// place on it stays there. Drawn again; nothing replayed.
        /// </summary>
        public EditResult Turn(IReadOnlyCollection<int> parts, int quarterTurns, bool mirror = false)
        {
            if (Untouchable is EditResult locked)
                return locked;
            Module module = DrawnModule;   // the drawing's parts, turned by hand (15h-4f)
            if (module == null || parts == null || parts.Count == 0)
                return EditResult.Refused("There is nothing selected to turn.");

            double left = double.MaxValue, right = double.MinValue, bottom = double.MaxValue, top = double.MinValue;
            foreach (int part in parts)
            {
                Board.Point p = module.Layout.PlacementOf(part).Position;
                left = Math.Min(left, p.X);
                right = Math.Max(right, p.X);
                bottom = Math.Min(bottom, p.Y);
                top = Math.Max(top, p.Y);
            }

            double cx = CanvasSnap.Snap((left + right) / 2), cy = CanvasSnap.Snap((bottom + top) / 2);
            var to = new Dictionary<int, Placement>();
            foreach (int part in parts)
            {
                Placement was = module.Layout.PlacementOf(part);
                double x = was.Position.X - cx, y = was.Position.Y - cy;
                if (mirror)
                {
                    // Mirrored on screen, however it was turned: the document mirrors before it turns.
                    to[part] = was.Turned(new Board.Point(cx - x, cy + y), 4 - was.QuarterTurns, !was.Flipped);
                    continue;
                }

                int turns = ((quarterTurns % 4) + 4) % 4;
                for (int i = 0; i < turns; i++)
                {
                    double turned = -y;
                    y = x;
                    x = turned;
                }

                to[part] = was.Turned(new Board.Point(cx + x, cy + y), was.QuarterTurns + quarterTurns, was.Flipped);
            }

            return Move(to);
        }

        /// <summary>What RESET SIZE says with no resized block among the parts it was given (Part 16).</summary>
        public const string NothingResized = "No block selected has a size of its own: drag a selected block's handles to resize it.";

        /// <summary>
        /// RESET SIZE (Part 16): every block of <paramref name="parts"/> that was resized back to its natural size, where it
        /// stands -- one step, on a drawn circuit or the drawing of code alike, through <see cref="Move"/>. Refused when none
        /// of them has a size of its own.
        /// </summary>
        public EditResult ResetSize(IReadOnlyCollection<int> parts)
        {
            if (Untouchable is EditResult locked)
                return locked;
            Module module = DrawnModule;
            var to = new Dictionary<int, Placement>();
            if (module != null && parts != null)
                foreach (int part in parts)
                    if (Resized(module, part))
                        to[part] = module.Layout.PlacementOf(part).WithSize(0, 0);
            return to.Count == 0 ? EditResult.Refused(NothingResized) : Move(to);
        }

        /// <summary>Whether RESET SIZE would do something: a part of <paramref name="parts"/> was resized.</summary>
        public bool AnyResized(IReadOnlyCollection<int> parts)
        {
            Module module = DrawnModule;
            if (module == null || parts == null)
                return false;
            foreach (int part in parts)
                if (Resized(module, part))
                    return true;
            return false;
        }

        /// <summary>
        /// Whether <paramref name="part"/> of <paramref name="module"/> has a size of its own: one kept under a key whose part
        /// now takes none is no size on screen (the review of #140).
        /// </summary>
        private static bool Resized(Module module, int part) =>
            module.Layout.PlacementOf(part).HasSize && PartGeometry.Resizable(module.FindPart(part));

        /// <summary>
        /// A circuit edit made: drawn over the run there is, and replayed from <paramref name="from"/>. **One whose whole design
        /// no run can be made of is refused and taken back** (<see cref="BoardEditor.TakeBack"/>), in the elaborator's words:
        /// the rules check each module alone, so blocks of a big memory, or arrays of arrays, could pass them and be past what
        /// BitSorter simulates -- and the replay threw out of the edit, which stayed, was saved, and threw again on every
        /// launch (the 16d sweep).
        /// </summary>
        private EditResult Edited(EditResult result, long from = 0)
        {
            if (!result.Done)
                return result;
            KeepSteps();
            Relayout();
            return StartReplay(from) is string refused ? TakenBack(refused) : result;
        }

        /// <summary>
        /// The edit just made taken back for <paramref name="refused"/> as if it had never been made (<see cref="BoardEditor.TakeBack"/>),
        /// the canvas where it was and the drawing made again as it was, and refused.
        /// </summary>
        private EditResult TakenBack(string refused)
        {
            Editor.TakeBack();
            StepBack();
            Relayout();
            return EditResult.Refused(refused);
        }

        // The steps as an edit, an undo or a redo found them, for one taken back: drawn round a design that elaborates to
        // nothing, Relayout steps out of every instance reached through written code, which the document taken back still has
        // (the review of the 16d sweep's fixes). Filled again each time, not made.
        private readonly List<string> _pathKept = new List<string>(), _codeStepsKept = new List<string>();

        private void KeepSteps()
        {
            _pathKept.Clear();
            _pathKept.AddRange(_path);
            _codeStepsKept.Clear();
            _codeStepsKept.AddRange(_codeSteps);
        }

        /// <summary>The steps put back as <see cref="KeepSteps"/> kept them, where they changed since.</summary>
        private void StepBack()
        {
            if (Same(_path, _pathKept) && Same(_codeSteps, _codeStepsKept))
                return;
            _path.Clear();
            _path.AddRange(_pathKept);
            _codeSteps.Clear();
            _codeSteps.AddRange(_codeStepsKept);
            _pathVersion++;
            StepVersion++;
        }

        private static bool Same(List<string> a, List<string> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal))
                    return false;
            return true;
        }

        /// <summary>An edit to where things are drawn made: drawn again, the run and any replay going on.</summary>
        private EditResult Laid(EditResult result)
        {
            if (result.Done)
                Relayout();
            return result;
        }

        /// <summary>
        /// The run shown, and any replay, drawn again round the document as it is now. An instance stepped through that
        /// the edit took away -- or an undo did -- is stepped out of, to the last one still there.
        /// </summary>
        private void Relayout()
        {
            CompiledProject compiled = BoardCompiler.Compile(Project);
            int valid = ValidSteps(compiled);
            if (valid < _path.Count)
            {
                _path.RemoveRange(valid, _path.Count - valid);
                _codeSteps.RemoveRange(valid, _codeSteps.Count - valid);
                _pathVersion++;
                StepVersion++;
            }

            if (!compiled.Succeeded)
                return;   // a document the rules let through compiles; this is only never-throw

            SchematicLayout layout = LayoutOf(Project, compiled);
            Run.Relayout(layout);
            Replay?.Relayout(layout);
            LayoutVersion++;
        }

        // -----------------------------------------------------------------
        // Edits, each replayed
        // -----------------------------------------------------------------

        /// <summary>An input given <paramref name="value"/> from <paramref name="from"/> until <paramref name="until"/> (<see cref="BoardEditor.SetInput"/>), and replayed.</summary>
        public EditResult SetInput(string port, long from, long until, LogicVec value) =>
            Replayed(Editor.SetInput(port, from, until, value), from);

        /// <summary>An input given <paramref name="value"/> over the stretch <paramref name="setting"/> found it in, and replayed; nothing, and no step, for the value it has.</summary>
        public EditResult SetInput(InputSetting setting, LogicVec value) =>
            setting.Value.HasValue && setting.Value.Value.Equals(value) ? EditResult.Ok() : SetInput(setting.Port, setting.From, setting.Until, value);

        /// <summary>A one-bit input flipped over the stretch <paramref name="at"/> is in (<see cref="BoardEditor.InvertInput(string, long, out long)"/>), and replayed.</summary>
        public EditResult InvertInput(string port, long at)
        {
            EditResult result = Editor.InvertInput(port, at, out long from);
            return Replayed(result, from);
        }

        /// <summary>
        /// The stimulus made <paramref name="stimulus"/> -- an edit from the INPUTS table (Part 15g, <see cref="InputTable"/>) --
        /// one step, replayed from <paramref name="from"/>, as SET's is. Refused with a written testbench, which drives the
        /// inputs itself, and in an exercise, whose own test does (<see cref="BoardEditor.ExerciseDrivesTheInputs"/>).
        /// </summary>
        public EditResult SetStimulus(BitSorter.Board.Stimulus stimulus, long from)
        {
            if (Project.Bench != null)
                return EditResult.Refused(BoardRules.BenchDrivesTheInputs(Project));
            return Replayed(Editor.SetStimulus(stimulus), from);
        }

        /// <summary>
        /// The written testbench turned into the stimulus (<see cref="BoardEditor.ConvertBench"/>, Part 13c), drawn at once and
        /// run again: the design's signals move from under the testbench to under the one the stimulus makes.
        /// </summary>
        public EditResult ConvertBench()
        {
            if (Unchangeable is EditResult locked)
                return locked;   // it takes the written testbench, code, out of the project
            EditResult result = Editor.ConvertBench();
            if (result.Done)
            {
                KeepSteps();
                Relayout();
                if (StartReplay(0) is string refused)
                    return TakenBack(refused);
            }

            return result;
        }

        /// <summary>
        /// The stimulus made a step test (Part 14c, <see cref="StepTests.Readable"/>): every input bit in turn rises, settles,
        /// falls and settles, each left longer than the slowest path the timing found -- one step, and run again. Refused for
        /// a design a written testbench drives, which a stimulus does not.
        /// </summary>
        public EditResult StepTest()
        {
            if (Project.Bench != null)
                return EditResult.Refused("A written testbench drives this circuit, not a stimulus: convert it first, and then step its inputs.");
            StepPlan plan = StepTests.Readable(Project, StepTests.SettleFor(Timing.Slowest));
            if (plan.Inputs.Count == 0)
                return EditResult.Refused("There is no input to step: give the circuit an input first.");
            return Replayed(Editor.SetStimulus(plan.Stimulus), 0);
        }

        /// <summary>
        /// The design held to <paramref name="library"/>, or to none for null (Part 14d, <see cref="BoardEditor.SetLibrary"/>):
        /// every gate of a cell given the cell's delays, one step, drawn at once and run again.
        /// </summary>
        public EditResult SetLibrary(GateLibrary library) => Unchangeable ?? Edited(Editor.SetLibrary(library));   // it retimes the gates

        /// <summary>
        /// What the testbench lets the run choose (Part 15h-6c) -- a processor's PROGRAM: its enum's members and the one chosen
        /// -- for the workbench's chips; none when its top has no parameter of an enum type. Read once for each document.
        /// </summary>
        public IReadOnlyList<BenchChoice> Choices
        {
            get
            {
                if (!ReferenceEquals(_choicesFor, Project))
                {
                    _choicesFor = Project;
                    _choices = BitSorter.Board.BenchChoices.Of(BoardCompiler.Compile(Project), Project.Settings);
                }
                return _choices;
            }
        }

        private Project _choicesFor;
        private IReadOnlyList<BenchChoice> _choices = Array.Empty<BenchChoice>();

        /// <summary>
        /// <paramref name="member"/> chosen for the testbench's <paramref name="name"/> -- PROGRAM, FIBONACCI -- one undo step,
        /// and the run made again with it (<see cref="BoardEditor.SetBenchParameter"/>). Not refused while the circuit is
        /// locked: it changes what is run, never the circuit or its code.
        /// </summary>
        public EditResult Choose(string name, string member)
        {
            BenchChoice choice = null;
            foreach (BenchChoice each in Choices)
                if (each.Name == name)
                    choice = each;
            if (choice == null)
                return EditResult.Refused("The testbench has no parameter called " + name + " to choose.");
            bool known = false;
            foreach (string each in choice.Members)
                known |= each == member;
            if (!known)
                return EditResult.Refused(name + " has no " + member + ": it is one of " + string.Join(", ", choice.Members) + ".");
            if (choice.Chosen == member)
                return EditResult.Ok();   // the program running: no step, and no run made again (the review)
            return Edited(Editor.SetBenchParameter(name, member));
        }

        /// <summary>
        /// The student's own program as the testbench has it (<see cref="WorkbenchProcessors.OwnFile"/>), or null for a testbench
        /// that takes none: one with no YOURS to choose, or no such file.
        /// </summary>
        public string OwnProgram
        {
            get
            {
                foreach (BenchChoice choice in Choices)
                    foreach (string member in choice.Members)
                        if (member == WorkbenchProcessors.OwnMember)
                            foreach (ProjectFile file in Project.Files)
                                if (file.Name == WorkbenchProcessors.OwnFile)
                                    return file.Text;
                return null;
            }
        }

        /// <summary>
        /// <paramref name="text"/> put in as the student's own program and run, one undo step (<see cref="MachineCode"/>); refused,
        /// in its own words, when it is not machine code. Not refused while the circuit is locked, as <see cref="Choose"/> is not.
        /// </summary>
        public EditResult LoadProgram(string text)
        {
            if (OwnProgram == null)
                return EditResult.Refused("This testbench takes no program of your own.");
            MachineCode code = MachineCode.Read(text);
            if (code.Error != null)
                return EditResult.Refused(code.Error);
            foreach (BenchChoice choice in Choices)
                foreach (string member in choice.Members)
                    if (member == WorkbenchProcessors.OwnMember)
                    {
                        Project was = Project;
                        EditResult result = Editor.SetBenchParameter(choice.Name, member, new ProjectFile { Name = WorkbenchProcessors.OwnFile, Text = code.Image });
                        return result.Done && ReferenceEquals(Project, was) ? result : Edited(result);   // the program running: no step
                    }
            return EditResult.Refused("This testbench takes no program of your own.");
        }

        /// <summary>The document counted in <paramref name="unit"/> (<see cref="BoardEditor.SetSettings"/>), and replayed: nothing is rescaled, everything is relabelled.</summary>
        public EditResult SetUnit(string unit) =>
            unit == Unit ? EditResult.Ok() : Replayed(Editor.SetSettings(Project.Settings with { TimeUnit = unit }), 0);

        /// <summary>The last edit taken back, drawn at once, and replayed. False when there is none.</summary>
        public bool Undo()
        {
            if (WhyNotUndo != null || !Editor.Undo())
                return false;
            KeepSteps();
            Relayout();
            if (StartReplay(0) == null)
                return true;
            Editor.Redo();   // a step back to a document no run can be made of -- one saved before the edits were held to it -- is not taken
            StepBack();
            Relayout();
            return false;
        }

        /// <summary>The last edit taken back, made again, drawn at once, and replayed. False when there is none.</summary>
        public bool Redo()
        {
            if (WhyNotRedo != null || !Editor.Redo())
                return false;
            KeepSteps();
            Relayout();
            if (StartReplay(0) == null)
                return true;
            Editor.Undo();
            StepBack();
            Relayout();
            return false;
        }

        private EditResult Replayed(EditResult result, long from)
        {
            if (!result.Done)
                return result;
            KeepSteps();
            return StartReplay(from) is string refused ? TakenBack(refused) : result;
        }

        /// <summary>The replay of the document as it is now started, from <paramref name="from"/>; why no run can be made of it, or null.</summary>
        private string StartReplay(long from)
        {
            RunSession replay;
            try
            {
                replay = RunSession.Open(Project, _now, _chunkEvents, _budgetMilliseconds, LayoutOf);
            }
            catch (DoesNotRunException doesNotRun)
            {
                return doesNotRun.Reason;
            }
            ChangedFrom = Math.Max(0, from);
            Replay = replay;
            _replayRanOn = false;
            return null;
        }

        // -----------------------------------------------------------------
        // Frames
        // -----------------------------------------------------------------

        /// <summary>
        /// One frame's share of the work with the moment <paramref name="shown"/> on screen: a slice of
        /// the replay, which takes over once it has reached that moment, or, with none, a slice of the
        /// run shown.
        /// </summary>
        public SessionFrame Frame(double shown)
        {
            if (Replay == null)
                return Run.Frame() ? SessionFrame.Grew : SessionFrame.Nothing;

            Replay.Frame();

            // The shown run may have been run on past its end at a $stop; the replay goes as far, once. A shown run that was
            // not is its own length, and so is the replay: another program's, an undo's (Part 15h-6c; the review).
            if (!_replayRanOn && Run.RanOn && Replay.Done && Replay.Model.End < Run.Model.End)
            {
                _replayRanOn = true;
                Replay.RunOn(Run.Model.End);
            }

            double target = Math.Min(Math.Max(0.0, shown), Run.Model.End);
            bool caughtUp = Made(Replay) >= target - Epsilon && (Replay.Model.End >= Run.Model.End || Replay.Done);
            bool cannotGoOn = Replay.Done && (_replayRanOn || !Run.RanOn || Replay.Model.End >= Run.Model.End);

            if (caughtUp || cannotGoOn)
            {
                TakeOver();
                return SessionFrame.Switched;
            }

            return SessionFrame.Nothing;
        }

        /// <summary>The replay takes over now, made as far as it is: RESTART's, since 0 is made already. False when there is none.</summary>
        public bool TakeReplay()
        {
            if (Replay == null)
                return false;
            TakeOver();
            return true;
        }

        /// <summary>Makes the whole of what is being made, and lets a replay take over: what a capture or a test that needs all of it does.</summary>
        public void Finish()
        {
            if (Replay != null)
            {
                Replay.Finish();
                if (Run.RanOn && Replay.Model.End < Run.Model.End && Replay.RunOn(Run.Model.End))
                    Replay.Finish();
                TakeOver();
            }

            Run.Finish();
        }

        private void TakeOver()
        {
            Run = Replay;
            Replay = null;
            Version++;
        }

        /// <summary>How far a run is made: what it can show.</summary>
        private static double Made(RunSession run) =>
            run.Model.Complete ? run.Model.End : Math.Min(run.Model.End, run.Model.Reached);
    }
}
