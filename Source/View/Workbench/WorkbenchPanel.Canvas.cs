using System.Collections.Generic;
using BitSorter.Sim;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.InputSystem;
using BoardPoint = BitSorter.Board.Point;
using EditResult = BitSorter.Board.EditResult;
using Project = BitSorter.Board.Project;

namespace BitSorter.View
{
    /// <summary>
    /// The workbench's canvas, edited (Part 10a): the canvas's mouse as gestures -- wires drawn and
    /// reshaped with them since Part 10b -- the editing overlay, the drawing made again round an edit, and MY CIRCUIT
    /// kept in the save. Everything it decides is
    /// the view-model's (<see cref="CanvasEditor"/>, <see cref="CanvasPointer"/>, <see cref="PartsCatalog"/>); this
    /// turns the mouse into its gestures and draws what it says.
    /// </summary>
    /// <remarks>
    /// - **A part is taken from the parts panel** (Part 11b, the strip of Part 10a until then): a click takes it in hand;
    ///   a click on the circuit places it; Escape, or the right button, puts it down.
    /// - **The circuit's window is the docked layout's**, and an edit never resizes it: the drawing grows inside it
    ///   and the view keeps everything where it was on screen (<see cref="SchematicView.Relayout"/>).
    /// - **The circuit open is written half a second after an edit**, by real time as the 4.x board was, with the code
    ///   typed into it and not applied (<see cref="KeepMyCircuit"/>), and at once when another circuit, an exercise or a
    ///   sample is opened, or BitSorter quits. The samples are never written.
    /// </remarks>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>A parts panel button's name, for the entry of this key (<see cref="CatalogEntry.Key"/>).</summary>
        public static string PartButtonName(string key) => "Workbench part " + key;

        /// <summary>How long after its first edit not yet written the circuit open is written, in seconds of real time.</summary>
        private const double KeepDelay = 0.5;

        /// <summary>How long after a keep that failed it is tried again, in seconds of real time, unless the focus goes first.</summary>
        private const double KeepAgainDelay = 5.0;

        /// <summary>
        /// How long after code is typed into it, and nothing else changed, the circuit open is written with what was typed
        /// (Ahmad, 2026-11-03: kept as a draft): every keystroke changes it, and the whole save is written each time.
        /// </summary>
        private const double DraftDelay = 2.0;

        private CanvasEditor _editor;
        private readonly CanvasPointer _canvasPointer = new CanvasPointer();
        private readonly List<CanvasCommand> _canvasCommands = new List<CanvasCommand>(4);
        private readonly CanvasOverlay _overlayData = new CanvasOverlay();
        private WorkbenchGraphic _overlay;
        private int _overlayVersion = -1;
        private int _drawnLayout = -1;

        /// <summary>
        /// Whether the circuit was chosen last, rather than the waveform: what Delete takes away and Enter inspects. Clicked, or a
        /// selection made on it from elsewhere -- Ctrl+A, a CODE line, a TRANSCRIPT line -- which Delete missed for the
        /// waveform's rows (the 16d sweep).
        /// </summary>
        private bool _canvasFocused;

        /// <summary>Whether Space has been used to pan since it went down: then its release plays nothing.</summary>
        private bool _spacePanned;

        private Vector2 _canvasLast;

        /// <summary>The ports' keys the waveform's rows were last made to follow.</summary>
        private List<string> _portKeys = new List<string>();

        /// <summary>
        /// The circuit open as last written, the session and the version of what was typed into it then
        /// (<see cref="WorkbenchSession.DraftsVersion"/>), and when it is next to be written; -1 for nothing waiting.
        /// </summary>
        private Project _keptProject;
        private WorkbenchSession _keptDraftsOf;
        private int _keptDrafts = -1;
        private double _keepAt = -1;

        /// <summary>What is open now counted as written -- its document and what is typed into it -- and nothing waiting.</summary>
        private void MarkKept()
        {
            if (_session != null)
            {
                _keptProject = _session.Project;
                _keptDraftsOf = _session;
                _keptDrafts = _session.DraftsVersion;
            }
            _keepAt = -1;
        }

        /// <summary>Whether what is typed into the circuit open has changed since it was last written.</summary>
        private bool DraftsChanged => !ReferenceEquals(_session, _keptDraftsOf) || _session.DraftsVersion != _keptDrafts;

        /// <summary>The canvas's right-click menu, what Ctrl+C took, and the minimap with whether a press on it is held (Part 10d).</summary>
        private CanvasMenu _canvasMenu;

        /// <summary>The keyboard map, which ? opens (Part 11d).</summary>
        private WorkbenchKeyMap _keyMap;
        private Clip _clip;
        private WorkbenchGraphic _minimap, _minimapWindow;

        /// <summary>What the minimap's drawing was last drawn from: while it stays the same, a zoom or a pan moves only the window on it.</summary>
        private (SchematicLayout Layout, SchematicPalette Palette, float Scale, Vec2 Size, float Pixel) _minimapDrawn;
        private bool _minimapHeld;


        // -----------------------------------------------------------------
        // What the tests ask
        // -----------------------------------------------------------------

        /// <summary>The canvas being edited: its selection, the part in hand, a drag; null until the panel has first opened.</summary>
        public CanvasEditor Editor => _editor;

        /// <summary>What the editing overlay draws now.</summary>
        public CanvasOverlay Overlay => _overlayData;

        /// <summary>Where a point of the board is on the screen now.</summary>
        public Vector2 ScreenPointOf(BoardPoint board) =>
            _model.Layout.Board == null ? Vector2.zero : ScreenPointOf(_model.Layout.Board.ToStage(board));

        /// <summary>The canvas's right-click menu (Part 10d); open or shut.</summary>
        public CanvasMenu CanvasMenu => _canvasMenu;

        /// <summary>The keyboard map (Part 11d); open or shut.</summary>
        public WorkbenchKeyMap KeyMapPopup => _keyMap;

        /// <summary>The minimap as it is drawn now; null while the view is the fit and it is not shown (Part 10d).</summary>
        public Minimap Map => _minimap != null && _minimap.gameObject.activeSelf ? _minimap.Map : null;

        /// <summary>The circuit zoomed about the window's middle by <paramref name="notches"/>, as + and - do: for a capture to set the view.</summary>
        public void ZoomAboutTheMiddleForTests(int notches) => ZoomAboutTheMiddle(notches);

        /// <summary>Where a point of the minimap is on the screen, the map's own units from its top-left corner.</summary>
        public Vector2 ScreenPointOfMap(Vec2 onMap)
        {
            var rect = (RectTransform)_minimap.transform;
            Vector3 world = rect.TransformPoint(new Vector3(onMap.x + WorkbenchDrawing.MinimapPad, -(onMap.y + WorkbenchDrawing.MinimapPad), 0f) + new Vector3(rect.rect.xMin, rect.rect.yMax, 0f));
            return RectTransformUtility.WorldToScreenPoint(null, world);
        }

        /// <summary>Takes the parts panel's entry of this key in hand, as its button does; false for none.</summary>
        public bool TakeFromStrip(string key)
        {
            CatalogEntry entry = PartsCatalog.Find(_session.Project, _session.Module, key);
            if (entry == null)
                return false;
            _editor.Take(entry);
            return true;
        }

        // -----------------------------------------------------------------
        // Opening a document
        // -----------------------------------------------------------------

        /// <summary>A document opened (<c>OpenRun</c>): its canvas, and nothing selected.</summary>
        private void OpenCanvas()
        {
            _editor = new CanvasEditor(_session);
            _canvasPointer.Abandon();
            _drawnLayout = _session.LayoutVersion;
            _drawnStep = _session.StepVersion;
            ShowBreadcrumb();
            _overlayVersion = -1;
            _portKeys = PortKeys(_model);
            MarkKept();
        }

        /// <summary>Whether a drawing has nothing in it yet: it then starts at the window's top-left corner (<see cref="SchematicView.Blank"/>).</summary>
        private static bool Blank(SchematicLayout layout) => layout.Parts.Count + layout.Ports.Count == 0;

        /// <summary>The save the game keeps, through the progress tracker; null in a scene without one.</summary>
        private static ProgressStore Store()
        {
            ProgressTracker tracker = FindFirstObjectByType<ProgressTracker>();
            return tracker != null ? tracker.Store : null;
        }

        /// <summary>The circuit open as the save keeps it, or a blank one the first time (Part 15a: MY CIRCUIT, or another).</summary>
        private Project MyCircuit() => _exercise != null ? ExerciseDocument(_exercise) : Document(_documentKey);

        /// <summary>Whether the circuit open has anything in it: what the workbench opens on, where the reference circuit is otherwise.</summary>
        private bool MyCircuitHasAnything()
        {
            Project kept = MyCircuit();
            return kept.TopModule != null && (kept.TopModule.Parts.Count > 0 || kept.TopModule.IsWritten || kept.Modules.Count > 1);
        }

        /// <summary>
        /// Writes the circuit open, under its own key (Part 15a), when it has changed: <paramref name="now"/>, or half a
        /// second after an edit. **With it, the code typed into its written modules and not applied** (Ahmad, 2026-11-03:
        /// kept as a draft, <see cref="WorkbenchSession.Drafts"/>), which the next session opened on it is given back, so
        /// opening another circuit or a sample, and quitting the desktop build -- each of which keeps the circuit open at once --
        /// never lose it; typing alone is written <see cref="DraftDelay"/> after it changed. In a browser the page says the focus is lost
        /// as its tab closes or goes behind another (App/page/main.js), which keeps it at once. The samples are never written.
        /// </summary>
        private void KeepMyCircuit(bool now)
        {
            bool edited = _session != null && !ReferenceEquals(_session.Project, _keptProject);
            if (_session == null || _sample != 0 || !edited && !DraftsChanged)
            {
                _keepAt = -1;
                return;
            }

            double time = UnityEngine.Time.unscaledTimeAsDouble;
            if (!now && (_keepAt < 0 || edited && _keepAt > time + KeepDelay))   // an edit after typing is not kept waiting for the typing's delay
            {
                _keepAt = time + (edited ? KeepDelay : DraftDelay);
                return;
            }

            if (!now && time < _keepAt)
                return;

            ProgressStore store = Store();
            if (store != null)
            {
                if (edited)
                    store.SetProject(_documentKey, _session.Project);
                store.SetDrafts(_documentKey, _session.Drafts);
                store.Save();

                // Said until a keep succeeds, over whatever is opened next: it failed in silence for a whole session (the
                // 16c pilot), and a notice alone went with the next circuit opened. A save held says why itself.
                string said = _saveTrouble;
                _saveTrouble = store.LastError != null && store.Held == SaveHold.None ? CouldNotSave + store.LastError : null;
                if (!now && said != _saveTrouble)
                    Redraw();   // the chip says it at once, with nothing moving to draw it again

                // Not kept, so tried again -- a while on, and at once as the focus goes or BitSorter quits: it counted as kept,
                // and a failure that passed left every edit since in the window alone (save-5).
                if (store.LastError != null)
                {
                    _keepAt = time + KeepAgainDelay;
                    return;
                }
            }

            MarkKept();
        }

        /// <summary>The code typed into the circuit under <paramref name="key"/> and not applied, as the save keeps it; null with no save.</summary>
        private static IReadOnlyDictionary<string, string> DraftsOf(string key) => Store() is ProgressStore store ? store.Drafts(key) : null;

        /// <summary>Why the last keep failed, for the chip, until one succeeds; null while the save is written.</summary>
        private string _saveTrouble;

        /// <summary>What the chip says when the circuit could not be written, before the system's own words.</summary>
        public const string CouldNotSave = "BitSorter could not save, so what is open is held only in this window -- FILE, EXPORT keeps a copy. ";

        /// <summary>
        /// The circuit kept at once as BitSorter loses the focus (the 16c pilot): half a second after the last edit was too late
        /// for a window closed straight after it, and a browser tab put behind another draws no frame to write it in.
        /// </summary>
        private void OnApplicationFocus(bool focus)
        {
            if (focus)
                return;
            UnmarkTheLaunch();
            if (CodeDocument.AppliedAsTheFocusGoes(Application.isEditor, Application.platform == RuntimePlatform.WebGLPlayer))
                KeepTheTypedCode();
            KeepMyCircuit(now: true);
        }

        /// <summary>
        /// Code typed inside the editor's pause applied, so the keep that follows writes it (Part 16d's sweep): as BitSorter
        /// closes, or as a desktop build is put behind another window (<see cref="CodeDocument.AppliedAsTheFocusGoes"/>), where
        /// no frame may come to end the pause. Code that cannot apply is kept as its module's draft (Ahmad's decision,
        /// 2026-11-03), so nothing is said; a sample keeps nothing. A browser hears the focus go as its tab closes.
        /// </summary>
        private void KeepTheTypedCode() => LeaveTheTypedCode();

        // -----------------------------------------------------------------
        // The mouse on the canvas
        // -----------------------------------------------------------------

        /// <summary>
        /// The mouse on the circuit as gestures (<see cref="CanvasPointer"/>): a press on its window -- any button --
        /// starts one, and a press held goes on being the canvas's wherever the pointer goes until it is let go.
        /// </summary>
        private void TakeCanvas(Mouse mouse, Vector2 pointer, Keyboard keyboard, bool overControl)
        {
            bool shift = keyboard != null && keyboard.shiftKey.isPressed;
            bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
            bool alt = keyboard != null && keyboard.altKey.isPressed;
            bool space = keyboard != null && keyboard.spaceKey.isPressed;
            bool left = mouse.leftButton.wasPressedThisFrame, right = mouse.rightButton.wasPressedThisFrame, middle = mouse.middleButton.wasPressedThisFrame;

            // The minimap's own: a press on it, and a drag held from it, move the view (Part 10d).
            if (left && !overControl && OverMinimap(pointer, out Vec2 onMap))
            {
                _minimapHeld = true;
                _canvasFocused = true;
                CentreOnMap(onMap);
            }
            else if (_minimapHeld)
            {
                if (!mouse.leftButton.isPressed)
                    _minimapHeld = false;
                else if (MapPoint(pointer, out Vec2 heldOn))
                    CentreOnMap(heldOn);
            }
            else if ((left || right || middle) && !overControl && !OverFit(pointer) && InView(pointer, out Vector2 inView))
            {
                _canvasFocused = true;

                Vec2 stage = StagePoint(pointer);
                CanvasTarget target = _editor.TargetAt(stage, _viewState.Zoom);
                var press = new CanvasPress
                {
                    Button = left ? 0 : right ? 1 : 2,
                    Window = inView.ToStage(),
                    Board = _editor.ToBoard(stage),
                    Target = target,
                    OnSelected = _editor.Selection.Has(target),
                    InHand = _editor.InHand != null,
                    Drafting = _editor.Drafting,
                    Time = UnityEngine.Time.timeAsDouble,   // the game's clock, as the waveform's double-click is counted on
                    Shift = shift,
                    Ctrl = ctrl,
                    Alt = alt,
                    Space = space,
                    Down = (mouse.leftButton.isPressed ? 1 : 0) | (mouse.rightButton.isPressed ? 2 : 0) | (mouse.middleButton.isPressed ? 4 : 0),
                };

                _canvasPointer.Press(press, _canvasCommands);
                _canvasLast = pointer;
            }
            else if (_canvasPointer.Held)
            {
                Vec2 stage = StagePoint(pointer);
                if (pointer != _canvasLast)
                {
                    _canvasPointer.Move(ViewPoint(pointer).ToStage(), _editor.ToBoard(stage), alt, _canvasCommands);
                    _canvasLast = pointer;
                }

                if (!mouse.leftButton.isPressed && !mouse.rightButton.isPressed && !mouse.middleButton.isPressed)
                    _canvasPointer.Release(_editor.ToBoard(stage), _editor.TargetAt(stage, _viewState.Zoom), alt, _canvasCommands);
            }

            for (int i = 0; i < _canvasCommands.Count; i++)
                DoCanvas(_canvasCommands[i], space);
            _canvasCommands.Clear();

            // The part in hand, and the wire being drawn, follow the pointer while it is on the circuit.
            // A pin is lit only where a press would wire from it: not under FIT or the minimap, nor while a drag pans.
            bool pins = !OverFit(pointer) && !OverMinimap(pointer, out _) && !_canvasPointer.Held;
            _editor.Point(InView(pointer, out _) && !overControl ? StagePoint(pointer) : (Vec2?)null, alt, _viewState.Zoom, pins);
            ShowInHand();
        }

        /// <summary>What a gesture on the canvas asks for: the view's own -- a pan, a wire's signal -- or the editor's.</summary>
        private void DoCanvas(CanvasCommand command, bool space)
        {
            switch (command.Gesture)
            {
                case CanvasGesture.Pan:
                    if (space)
                        _spacePanned = true;
                    if (_viewState.Pan(command.Pan))
                        ApplyView();
                    return;

                case CanvasGesture.AddWireSignal:
                    AddWire();
                    return;

                case CanvasGesture.Menu:
                    _editor.Do(command);
                    if (Mouse.current != null)
                        _canvasMenu.Open(Mouse.current.position.ReadValue(), _editor.Selection.Parts.Count, _editor.Selection.Wires.Count,
                            _clip != null && !_clip.IsEmpty, _session.CanTidy, _session.AnyResized(_editor.Selection.Parts));
                    return;

                case CanvasGesture.Inspect:
                    // A double-click on a block steps inside it (Part 12a); on anything else it inspects.
                    if (command.Target.Kind == CanvasTargetKind.Part && IsBlock(command.Target.Part) && StepInto(command.Target.Part))
                        return;
                    _editor.Do(command);
                    FocusInspector();
                    return;

                default:
                    EditResult? result = _editor.Do(command);
                    if (result.HasValue)
                        Said(result.Value);
                    return;
            }
        }

        // -----------------------------------------------------------------
        // The inspector (Part 10c; docked in the shell since 11b-2, WorkbenchPanel.Inspector.cs)
        // -----------------------------------------------------------------

        /// <summary>Enter: the keyboard in the inspector's first field, for the one part or wire selected on the circuit; nothing with none, or more.</summary>
        private void InspectSelected()
        {
            if (_editor == null || UiEscape.AnyHolds || !_canvasFocused)
                return;
            if (_editor.Single.Kind != CanvasTargetKind.Nothing)
                FocusInspector(afterTheKey: true);
        }

        /// <summary>
        /// What the inspector's fields say, made as one step and replayed: null when it was made, or the words it was
        /// refused with. A net or a port renamed keeps its row in the waveform, under its new name.
        /// </summary>
        private string ApplyInspector(Inspection inspection, Dictionary<string, string> typed)
        {
            Project before = _session.Project;
            EditResult result = _session.Inspect(inspection, typed);
            if (!result.Done)
                return result.Refusal;

            foreach ((string from, string to) in BitSorter.ViewModel.Inspector.NetsRenamed(before, _session.Project, _session.Module))
            {
                _list.Rekey(from, to);
                for (int i = 0; i < _portKeys.Count; i++)
                    if (_portKeys[i] == from)
                        _portKeys[i] = to;
            }

            return null;
        }

        // -----------------------------------------------------------------
        // Copy, paste, the canvas's menu and the minimap (Part 10d)
        // -----------------------------------------------------------------

        /// <summary>Ctrl+C: the parts selected and the wires between them, kept for a paste -- into this circuit or another sample's.</summary>
        private void CopySelected()
        {
            Clip clip = _editor.Copy();
            if (clip != null)
                _clip = clip;
            else
                Said(EditResult.Refused(_editor.Refusal));
        }

        /// <summary>Ctrl+X: copied, and taken away.</summary>
        private void CutSelected()
        {
            Clip clip = _editor.Cut();
            if (clip != null)
                _clip = clip;
            else
                Said(EditResult.Refused(_editor.Refusal ?? "Select a part to cut."));
        }

        /// <summary>What an item of the canvas's menu does.</summary>
        private void CanvasMenuDo(CanvasMenuAction action)
        {
            switch (action)
            {
                case CanvasMenuAction.AlignLeft: CanvasEdit(_editor.Arrange(ArrangeBy.Left)); break;
                case CanvasMenuAction.AlignRight: CanvasEdit(_editor.Arrange(ArrangeBy.Right)); break;
                case CanvasMenuAction.AlignTop: CanvasEdit(_editor.Arrange(ArrangeBy.Top)); break;
                case CanvasMenuAction.AlignBottom: CanvasEdit(_editor.Arrange(ArrangeBy.Bottom)); break;
                case CanvasMenuAction.CentresAcross: CanvasEdit(_editor.Arrange(ArrangeBy.CentresAcross)); break;
                case CanvasMenuAction.CentresDown: CanvasEdit(_editor.Arrange(ArrangeBy.CentresDown)); break;
                case CanvasMenuAction.SpreadAcross: CanvasEdit(_editor.Arrange(ArrangeBy.SpreadAcross)); break;
                case CanvasMenuAction.SpreadDown: CanvasEdit(_editor.Arrange(ArrangeBy.SpreadDown)); break;
                case CanvasMenuAction.Turn: CanvasEdit(_editor.Turn(1)); break;
                case CanvasMenuAction.Mirror: CanvasEdit(_editor.Mirror()); break;
                case CanvasMenuAction.RouteAgain: CanvasEdit(_editor.AutoRoute()); break;
                case CanvasMenuAction.ResetSize: CanvasEdit(_session.ResetSize(_editor.Selection.Parts)); break;
                case CanvasMenuAction.Tidy: Said(_session.Tidy()); break;
                case CanvasMenuAction.Copy: CopySelected(); break;
                case CanvasMenuAction.Cut: CutSelected(); break;
                case CanvasMenuAction.Paste: CanvasEdit(_editor.Paste(_clip)); break;
                case CanvasMenuAction.MakeBlock: AskBlockName(); break;
                case CanvasMenuAction.Delete: DeleteSelected(); break;
            }
        }

        /// <summary>How much of the side panel's foot the minimap takes; 0 while it is not up.</summary>
        private float _minimapTall;

        private void BuildMinimap()
        {
            _minimap = Layer("minimap", _stage, WorkbenchGraphic.Layer.Minimap, Vector2.zero, Vector2.one);
            // Inside it, so it is shown, hidden and placed with it.
            _minimapWindow = Layer("minimap window", (RectTransform)_minimap.transform, WorkbenchGraphic.Layer.MinimapWindow, Vector2.zero, Vector2.one);
            _minimapDrawn = default;
            _minimap.gameObject.SetActive(false);
            PlaceMinimap();
        }

        /// <summary>
        /// The minimap drawn for the view as it is now, sized to it, and shown only while some of the drawing is out of the
        /// window. **It stands beside the window, never on it** (Part 10e): at the side panel's foot (Part 11b), level with
        /// the window's. In the window's corner it covered the circuit there, and zoomed in that was whatever the student
        /// was looking for (the Part 10 browser smoke test lost an output under it).
        /// </summary>
        private void PlaceMinimap()
        {
            if (_minimap == null || _viewState == null)
                return;
            float pad = WorkbenchDrawing.MinimapPad;
            Rect2 side = _regions.Side;
            Minimap map = BitSorter.ViewModel.Minimap.Of(_viewState, side.width - 2f * PanelPad - 2f * pad);
            _minimap.Map = _minimapWindow.Map = map;
            // A map of a drawing out of sight, while a controller's diagram is up, or of the side panel folded away (Part 16d).
            bool shown = map != null && !ControllerShown && !_folds.Side;
            _minimap.gameObject.SetActive(shown);
            float tall = shown ? map.Size.y + 2f * pad + PanelPad : 0f;
            if (!Mathf.Approximately(tall, _minimapTall))
            {
                _minimapTall = tall;
                PlaceInspector();   // it ends over the map
            }
            if (!shown)
                return;

            var size = new Vector2(map.Size.x + 2f * pad, map.Size.y + 2f * pad);
            TopLeft((RectTransform)_minimap.transform, new Vector2(side.x + (side.width - size.x) * 0.5f, side.yMax - PanelPad - size.y), size);
            TopLeft((RectTransform)_minimapWindow.transform, Vector2.zero, size);
            _minimapWindow.SetVerticesDirty();
            var drawn = (_minimap.Model?.Layout, SchematicPalette.Current, map.Scale, map.Size, _minimap.transform.lossyScale.x);
            if (drawn.Equals(_minimapDrawn))
                return;
            _minimapDrawn = drawn;
            _minimap.SetVerticesDirty();
        }

        /// <summary>Whether <paramref name="screenPoint"/> is on the minimap, and where on it, in the map's units.</summary>
        private bool OverMinimap(Vector2 screenPoint, out Vec2 onMap)
        {
            onMap = default;
            return _minimap != null && _minimap.gameObject.activeSelf && _minimap.Map != null &&
                   RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_minimap.transform, screenPoint, null) &&
                   MapPoint(screenPoint, out onMap);
        }

        /// <summary>A point of the screen in the minimap's units, inside it or not.</summary>
        private bool MapPoint(Vector2 screenPoint, out Vec2 onMap)
        {
            onMap = default;
            if (_minimap == null || _minimap.Map == null)
                return false;
            var rect = (RectTransform)_minimap.transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint, null, out Vector2 local))
                return false;
            onMap = new Vec2(local.x - rect.rect.xMin - WorkbenchDrawing.MinimapPad, rect.rect.yMax - local.y - WorkbenchDrawing.MinimapPad);
            return true;
        }

        /// <summary>The view moved so that the window's middle is where the minimap was pressed.</summary>
        private void CentreOnMap(Vec2 onMap)
        {
            Minimap map = _minimap?.Map;
            if (map != null && map.CentreOn(_viewState, onMap))
                ApplyView();
        }

        /// <summary>An edit of the selection made from a key: its refusal said, if it was one.</summary>
        private void CanvasEdit(EditResult result) => Said(result);

        /// <summary>The selection deleted: why not, or what it left that the player may not expect -- a module whose last block went.</summary>
        private void DeleteSelected()
        {
            EditResult result = _editor.Delete();
            if (result.Done && _editor.Note != null)
                Notice(_editor.Note);
            else
                CanvasEdit(result);
        }

        /// <summary>Delete: the circuit's selection when the circuit was clicked last and something on it is selected, else the waveform's rows.</summary>
        private void RemoveSelected()
        {
            if (_canvasFocused && !_editor.Selection.IsEmpty)
                DeleteSelected();
            else
                RemoveRows();
        }

        /// <summary>Escape on the canvas: a part in hand put down, a wire being drawn let go, or a drag. False when there was none, and Escape is the workbench's.</summary>
        private bool LetGoOnCanvas()
        {
            if (_editor == null)
                return false;
            if (_editor.InHand != null)
            {
                _editor.PutDown();
                return true;
            }

            if (_editor.Drafting)
            {
                _canvasPointer.Abandon();
                _editor.AbandonWire();
                return true;
            }

            if (_canvasPointer.Held && (_canvasPointer.Moving || _canvasPointer.Dragging))
            {
                _canvasPointer.Abandon();
                _editor.Abandon();
                return true;
            }

            return false;
        }

        /// <summary>A point of the screen on the schematic's drawing, in its own units, y down -- inside the window or not.</summary>
        private Vec2 StagePoint(Vector2 screenPoint)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_schematic, screenPoint, null, out Vector2 local);
            return new Vec2(local.x, -local.y);
        }

        /// <summary>A point of the screen in the circuit's window, y down -- inside it or not: what a drag is measured in.</summary>
        private Vector2 ViewPoint(Vector2 screenPoint)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_view, screenPoint, null, out Vector2 local);
            return new Vector2(local.x, -local.y);
        }

        // -----------------------------------------------------------------
        // The overlay, and the drawing made again
        // -----------------------------------------------------------------

        /// <summary>The editing layer, over everything drawn in the circuit's window.</summary>
        private void BuildOverlay(SchematicLayout layout)
        {
            _overlay = Layer("edit", _schematic, WorkbenchGraphic.Layer.Edit, Vector2.zero, layout.Size.ToUnity());
            _overlay.Overlay = _overlayData;
            _overlayVersion = -1;
        }

        /// <summary>The overlay drawn again, when what it shows has changed.</summary>
        private void DrawOverlay()
        {
            if (_overlay == null || _editor == null || _editor.Version == _overlayVersion)
                return;
            _overlayVersion = _editor.Version;
            _editor.Overlay(_overlayData);
            _overlay.SetVerticesDirty();
        }

        /// <summary>
        /// An edit drew the run again (<see cref="WorkbenchSession.LayoutVersion"/>): the panel follows the run's new
        /// model, keeps everything where it was on screen, and builds the stage round it.
        /// </summary>
        private void Relaid()
        {
            _drawnLayout = _session.LayoutVersion;
            SchematicLayout.Frame before = _model.Layout.Board;
            _model = _run.Model;
            _playback.Refresh();
            KeepInPlace(before);
            FollowPorts();
            _appliedSignals = new int[0];
            ApplyRows();
            RebuildStage(keepViews: true);
        }

        /// <summary>The view told the drawing changed under it, and by how much its board moved: nothing moves on screen.</summary>
        private void KeepInPlace(SchematicLayout.Frame before)
        {
            _drawnLayout = _session.LayoutVersion;
            SchematicLayout.Frame after = _model.Layout.Board;
            _viewState?.Relayout(_model.Layout.Size, before != null && after != null ? after.ShiftFrom(before) : default);
            if (_viewState != null)
                _viewState.Blank = Blank(_model.Layout);
            _editor?.Relaid();
        }

        /// <summary>
        /// The waveform's rows following the ports through an edit, once a run that has them has taken over, or a move
        /// has laid them out again -- in the layout's order (<see cref="WaveList.FollowPorts"/>).
        /// </summary>
        private void FollowPorts()
        {
            List<string> now = PortKeys(_model);
            _list.FollowPorts(_portKeys, now);
            _portKeys = now;
        }

        /// <summary>The keys of the ports a model's run has, in the order the layout lists them.</summary>
        private static List<string> PortKeys(WorkbenchModel model)
        {
            var keys = new List<string>();
            if (model.Signals == null)
                return keys;
            foreach (WaveRow row in model.Layout.Rows)
                if (model.Session.Design.TryFind(row.Signal, out SignalId id))
                    keys.Add(model.Signals.KeyOf(id.Index));
            return keys;
        }
    }
}
