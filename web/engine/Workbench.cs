using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using BitSorter.Board;
using BitSorter.ViewModel;
using BoardPoint = BitSorter.Board.Point;

namespace BitSorter.Web
{
    /// <summary>
    /// The workbench as the page drives it: one exercise open at a time, the pointer and the keys sent in, and what to
    /// draw sent back as JSON. Every rule -- snapping, routing, what a drag means, how CHECK grades -- is the layers' own;
    /// this only passes calls through, so the page and the Unity version cannot come to differ.
    /// </summary>
    [SupportedOSPlatform("browser")]
    public static partial class Workbench
    {
        // Which parts of the page an answer says are out of date.
        private const int SceneChanged = 1, RunChanged = 2, OverlayChanged = 4;

        private static Exercise _exercise;
        private static WorkbenchSession _session;
        private static CanvasEditor _editor;
        private static CanvasPointer _pointer;
        private static readonly List<CanvasCommand> Commands = new List<CanvasCommand>();
        private static readonly CanvasOverlay Drawn = new CanvasOverlay();

        private static int _layoutSeen, _overlaySeen, _runSeen;
        private static WorkbenchModel _modelSeen;
        private static string _says;

        private static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

        private static WorkbenchModel Model => _session.Run.Model;

        // -----------------------------------------------------------------
        // Opening and saving
        // -----------------------------------------------------------------

        /// <summary>
        /// Opens an exercise from its file, on the answer saved for it when there is one that still fits. Null, or why it
        /// cannot be opened.
        /// </summary>
        [JSExport]
        internal static string Open(string exerciseJson, string savedJson)
        {
            var problems = new List<string>();
            Exercise exercise = Exercise.From(JsonSerializer.Deserialize(exerciseJson, Records.Default.ExerciseRecord), problems);
            if (exercise == null)
                return Said(problems);

            Project project = Saved(exercise, savedJson) ?? exercise.ToProject(problems);
            if (project == null)
                return Said(problems);

            WorkbenchSession session = WorkbenchSession.TryOpen(project, Now, out string why);
            if (session == null)
                return why;

            session.Finish();
            _exercise = exercise;
            _session = session;
            _editor = new CanvasEditor(session);
            _pointer = new CanvasPointer();
            _layoutSeen = _overlaySeen = _runSeen = -1;
            _modelSeen = null;
            _says = null;
            return null;
        }

        /// <summary>The answer kept in the browser, or null when there is none, it cannot be read, or it is no answer to this.</summary>
        private static Project Saved(Exercise exercise, string json)
        {
            if (string.IsNullOrEmpty(json))
                return null;
            try
            {
                ProjectRecord record = JsonSerializer.Deserialize(json, Records.Default.ProjectRecord);
                var problems = new List<string>();
                Project saved = record?.ToProject(problems);
                return saved == null ? null : exercise.Adopt(saved, problems);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string Said(List<string> problems) =>
            problems.Count > 0 ? string.Join("\n", problems) : "The exercise could not be opened.";

        /// <summary>The circuit as the save format holds it, for the page to keep.</summary>
        [JSExport]
        internal static string Save() => JsonSerializer.Serialize(ProjectRecord.From(_session.Project), Records.Default.ProjectRecord);

        // -----------------------------------------------------------------
        // The pointer and the keys
        // -----------------------------------------------------------------

        /// <summary>
        /// A pointer event: <paramref name="kind"/> is 0 down, 1 move, 2 up, 3 gone from the circuit. <paramref name="x"/>
        /// and <paramref name="y"/> are on the board, in cells; the window's are in pixels, which drags are measured in.
        /// </summary>
        [JSExport]
        internal static string Pointer(int kind, double x, double y, double windowX, double windowY, int button, int buttons,
            bool shift, bool ctrl, bool alt, double zoom, double seconds)
        {
            Follow();
            var board = new BoardPoint(x, y);
            var window = new Vec2((float)windowX, (float)windowY);
            Vec2 stage = Model.Layout.Board.ToStage(board);
            float scale = (float)zoom;

            if (kind == 0)
            {
                CanvasTarget target = _editor.TargetAt(stage, scale);
                _pointer.Press(new CanvasPress
                {
                    Button = button,
                    Window = window,
                    Board = board,
                    Target = target,
                    OnSelected = _editor.Selection.Has(target),
                    InHand = _editor.InHand != null,
                    Drafting = _editor.Drafting,
                    Time = seconds,
                    Shift = shift,
                    Ctrl = ctrl,
                    Alt = alt,
                    Down = buttons,
                }, Commands);
            }
            else if (_pointer.Held)
            {
                _pointer.Move(window, board, alt, Commands);
                if (kind == 2)
                    _pointer.Release(board, _editor.TargetAt(stage, scale), alt, Commands);
            }

            foreach (CanvasCommand command in Commands)
            {
                EditResult? result = _editor.Do(command);
                if (result.HasValue && !result.Value.Done)
                    _says = result.Value.Refusal;
            }
            Commands.Clear();

            Follow();
            _editor.Point(kind == 3 ? (Vec2?)null : Model.Layout.Board.ToStage(board), alt, scale, !_pointer.Held);
            return Changed();
        }

        /// <summary>Takes the part <paramref name="key"/> names in hand, for the next press to place; none puts it down.</summary>
        [JSExport]
        internal static string Take(string key)
        {
            _editor.AbandonWire();
            CatalogEntry entry = string.IsNullOrEmpty(key) ? null : PartsCatalog.Find(_session.Project, _session.Module, key);
            if (entry == null)
                _editor.PutDown();
            else if (PartsCatalog.Left(_session.Project, entry) == 0)
                _says = "This exercise gives no more of that part. Delete one to use it again.";
            else
                _editor.Take(entry);
            return Changed();
        }

        /// <summary>A key or a button that acts on the circuit: undo, redo, delete, turn, escape, tidy or all.</summary>
        [JSExport]
        internal static string Do(string action)
        {
            EditResult? result = null;
            switch (action)
            {
                case "undo": _session.Undo(); break;
                case "redo": _session.Redo(); break;
                case "delete": result = _editor.Selection.IsEmpty ? (EditResult?)null : _editor.Delete(); break;
                case "turn": result = _editor.Selection.IsEmpty ? (EditResult?)null : _editor.Turn(1); break;
                case "tidy": result = _session.Tidy(); break;
                case "all": _editor.SelectAll(); break;
                case "escape":
                    if (_editor.InHand != null)
                        _editor.PutDown();
                    else if (_editor.Drafting)
                    {
                        _pointer.Abandon();
                        _editor.AbandonWire();
                    }
                    else if (_pointer.Held)
                    {
                        _pointer.Abandon();
                        _editor.Abandon();
                    }
                    else
                        _editor.Selection.Clear();
                    break;
            }
            if (result.HasValue && !result.Value.Done)
                _says = result.Value.Refusal;
            return Changed();
        }

        /// <summary>A frame's share of a run still being made: small circuits need none. The answer is as an event's.</summary>
        [JSExport]
        internal static string Tick(double time)
        {
            if (_session.Replaying || !Model.Complete)
                _session.Frame(time);
            return Changed();
        }

        /// <summary>The editor told that the drawing was laid out again, as an edit does.</summary>
        private static void Follow()
        {
            if (_session.LayoutVersion == _layoutSeen)
                return;
            _editor.Relaid();
        }

        /// <summary>What has changed since the last answer: a bit each for the scene, the run and the overlay, and what to say.</summary>
        private static string Changed()
        {
            Follow();
            int changed = 0;
            if (_session.LayoutVersion != _layoutSeen)
            {
                _layoutSeen = _session.LayoutVersion;
                changed |= SceneChanged | RunChanged | OverlayChanged;
            }
            if (!ReferenceEquals(Model, _modelSeen) || Model.RunVersion != _runSeen)
            {
                _modelSeen = Model;
                _runSeen = Model.RunVersion;
                changed |= RunChanged;
            }
            if (_editor.Version != _overlaySeen)
            {
                _overlaySeen = _editor.Version;
                changed |= OverlayChanged;
            }

            string says = _says;
            _says = null;
            return Written(json =>
            {
                json.WriteNumber("changed", changed);
                json.WriteBoolean("busy", _session.Replaying || !Model.Complete);
                json.WriteString("says", says);
            });
        }

        // -----------------------------------------------------------------
        // What to draw
        // -----------------------------------------------------------------

        /// <summary>The circuit: its parts, ports and wires where they lie, the parts there are to place, and what the buttons may do.</summary>
        [JSExport]
        internal static string Scene() => Written(json =>
        {
            SchematicLayout layout = Model.Layout;
            Vec2 origin = layout.Board.ToStage(new BoardPoint(0, 0));
            json.WriteNumber("cell", layout.Board.Cell);
            Pair(json, "origin", origin);
            Pair(json, "size", layout.Size);
            json.WriteBoolean("canUndo", _session.WhyNotUndo == null && _session.Editor.CanUndo);
            json.WriteBoolean("canRedo", _session.WhyNotRedo == null && _session.Editor.CanRedo);

            json.WriteStartArray("parts");
            foreach (PartLayout part in layout.Parts)
            {
                json.WriteStartObject();
                json.WriteString("symbol", part.Symbol.ToString());
                json.WriteString("name", part.Name);
                json.WriteString("delay", part.Delay);
                json.WriteStartArray("matrix");
                Vec2 at = part.ToStage(0, 0), right = part.ToStage(1, 0) - at, up = part.ToStage(0, 1) - at;
                foreach (float n in new[] { right.x, right.y, up.x, up.y, at.x, at.y })
                    json.WriteNumberValue(n);
                json.WriteEndArray();
                json.WriteStartArray("box");
                foreach (double n in new[] { part.Local.Left, part.Local.Bottom, part.Local.Right, part.Local.Top })
                    json.WriteNumberValue(n);
                json.WriteEndArray();
                json.WriteStartArray("pins");
                foreach (PinSpot pin in part.Local.Pins)
                {
                    (double x, double y) = SymbolGeometry.LeadEnd(part, pin);
                    json.WriteStartObject();
                    json.WriteString("name", pin.Pin);
                    json.WriteNumber("x", pin.At.X);
                    json.WriteNumber("y", pin.At.Y);
                    json.WriteNumber("leadX", x);
                    json.WriteNumber("leadY", y);
                    json.WriteBoolean("wired", part.IsWired(pin.Pin));
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("ports");
            foreach (PortLayout port in layout.Ports)
            {
                json.WriteStartObject();
                json.WriteString("name", port.Name);
                json.WriteBoolean("output", port.Output);
                json.WriteBoolean("wired", port.IsWired);
                Box(json, "box", port.Box);
                Pair(json, "pin", port.Pin);
                Pair(json, "lead", port.LeadEnd);
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("nets");
            foreach (NetLayout net in layout.Nets)
            {
                json.WriteStartObject();
                json.WriteString("name", net.Name);
                json.WriteNumber("width", net.Width);
                json.WriteStartArray("branches");
                foreach (StageRoute branch in net.Branches)
                {
                    json.WriteStartArray();
                    for (int i = 0; i < branch.PointCount; i++)
                        Pair(json, branch.Point(i));
                    json.WriteEndArray();
                }
                json.WriteEndArray();
                json.WriteStartArray("junctions");
                foreach (Vec2 junction in net.Junctions)
                    Pair(json, junction);
                json.WriteEndArray();
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("catalog");
            foreach (CatalogEntry entry in PartsCatalog.For(_session.Project, _session.Module))
            {
                json.WriteStartObject();
                json.WriteString("key", entry.Key);
                json.WriteString("label", entry.Label);
                json.WriteString("kind", entry.Kind.ToString());
                if (PartsCatalog.Left(_session.Project, entry) is int left)
                    json.WriteNumber("left", left);
                json.WriteEndObject();
            }
            json.WriteEndArray();
        });

        /// <summary>What the editor draws over the circuit: the selection, a part in hand, a wire being drawn.</summary>
        [JSExport]
        internal static string Overlay() => Written(json =>
        {
            _editor.Overlay(Drawn);
            json.WriteString("hand", _editor.InHand?.Key);
            json.WriteBoolean("selected", !_editor.Selection.IsEmpty);
            json.WriteBoolean("drafting", _editor.Drafting);
            json.WriteBoolean("refused", Drawn.DraftRefused);
            Boxes(json, "boxes", Drawn.Selected);
            Boxes(json, "ghosts", Drawn.Ghosts);
            Lines(json, "wires", Drawn.SelectedWires);
            Lines(json, "ghostWires", Drawn.GhostWires);
            Points(json, "ends", Drawn.PinEnds);
            Points(json, "handles", Drawn.Handles);
            if (Drawn.Box is Rect2 box)
                Box(json, "marquee", box);
            if (Drawn.Hand is Rect2 hand)
                Box(json, "inHand", hand);
            if (Drawn.Draft != null)
                Points(json, "draft", Drawn.Draft);
            if (Drawn.DraftEnd is Vec2 end)
                Pair(json, "draftEnd", end);
            if (Drawn.PinLit is Vec2 lit)
                Pair(json, "pinLit", lit);
            json.WriteStartArray("guides");
            foreach ((Vec2 from, Vec2 to) in Drawn.Guides)
            {
                json.WriteStartArray();
                Pair(json, from);
                Pair(json, to);
                json.WriteEndArray();
            }
            json.WriteEndArray();
        });

        /// <summary>The whole run as the waves draw it, a row a signal, each value from when until when.</summary>
        [JSExport]
        internal static string Waves() => Written(json =>
        {
            WorkbenchModel model = Model;
            var segments = new List<WaveSegment>();
            json.WriteNumber("end", model.End);
            json.WriteString("unit", model.Unit);
            json.WriteStartArray("rows");
            for (int row = 0; row < model.RowCount; row++)
            {
                json.WriteStartObject();
                json.WriteString("label", row < model.Layout.Rows.Count ? model.Layout.Rows[row].Label : "");
                json.WriteNumber("bits", model.RowBits(row));
                json.WriteStartArray("values");
                model.RowSegments(row, segments, model.End);
                foreach (WaveSegment segment in segments)
                {
                    json.WriteStartArray();
                    json.WriteNumberValue(segment.From);
                    json.WriteNumberValue(segment.To);
                    json.WriteStringValue(segment.Text);
                    json.WriteEndArray();
                }
                json.WriteEndArray();
                json.WriteEndObject();
            }
            json.WriteEndArray();
        });

        /// <summary>
        /// The circuit at a moment: each net's value and the changes on their way along the wires, played at
        /// <paramref name="speed"/> time units a second.
        /// </summary>
        [JSExport]
        internal static string At(double time, double speed)
        {
            WorkbenchModel model = Model;
            model.UnitsPerSecond = speed;
            model.Seek(time);
            return Written(json =>
            {
                json.WriteNumber("time", model.Time);
                json.WriteStartArray("nets");
                for (int net = 0; net < model.Layout.Nets.Count; net++)
                    json.WriteStringValue(WorkbenchModel.TextOf(model.NetValue(net)));
                json.WriteEndArray();
                json.WriteStartArray("rows");
                for (int row = 0; row < model.RowCount; row++)
                {
                    model.RowValue(row, out string text);
                    json.WriteStringValue(text);
                }
                json.WriteEndArray();
                json.WriteStartArray("markers");
                foreach (ChangeMarker marker in model.Markers)
                {
                    json.WriteStartObject();
                    Pair(json, "at", marker.Point);
                    json.WriteString("text", marker.Text);
                    json.WriteNumber("alpha", marker.Alpha);
                    json.WriteBoolean("swallowed", marker.Swallowed);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
            });
        }

        // -----------------------------------------------------------------
        // The exercise
        // -----------------------------------------------------------------

        /// <summary>The exercise's brief and its test, a row a step: what goes in, what should come out, and when it is looked at.</summary>
        [JSExport]
        internal static string Brief() => Written(json =>
        {
            json.WriteString("title", _exercise.Title);
            json.WriteString("chapter", ExerciseRun.ChapterName(_exercise.Chapter));
            json.WriteString("goal", _exercise.Goal);
            json.WriteString("hint", _exercise.Hint);
            Names(json, "inputs", _exercise.Inputs);
            Names(json, "outputs", _exercise.Outputs);
            json.WriteStartArray("steps");
            for (int step = 0; step < _exercise.Vectors; step++)
            {
                json.WriteStartObject();
                json.WriteNumber("from", step * _exercise.Cycle);
                json.WriteNumber("at", _exercise.SampleTime(step));
                json.WriteStartArray("in");
                foreach (ExerciseSignal signal in _exercise.Inputs)
                    json.WriteStringValue(WorkbenchModel.TextOf(signal.Values[step]));
                json.WriteEndArray();
                json.WriteStartArray("out");
                foreach (ExerciseSignal signal in _exercise.Outputs)
                    json.WriteStringValue(WorkbenchModel.TextOf(signal.Values[step]));
                json.WriteEndArray();
                json.WriteEndObject();
            }
            json.WriteEndArray();
        });

        /// <summary>CHECK: the circuit graded as the Unity version grades it.</summary>
        [JSExport]
        internal static string Check()
        {
            Grade grade = ExerciseRun.Check(_session, _exercise, out string refused);
            return Written(json =>
            {
                json.WriteBoolean("solved", grade != null && grade.Solved);
                json.WriteNumber("checks", grade?.Checks ?? 0);
                json.WriteNumber("gates", grade?.Gates ?? 0);
                if (grade?.Settle is long settle)
                    json.WriteNumber("settle", settle);
                json.WriteString("unit", Model.Unit);
                json.WriteStartArray("problems");
                if (refused != null)
                    json.WriteStringValue(refused);
                if (grade != null)
                {
                    foreach (string problem in grade.Problems)
                        json.WriteStringValue(problem);
                    foreach (string fault in grade.Faults)
                        json.WriteStringValue(fault);
                    if (grade.Failures.Count == 0 && !grade.SettleMet)
                        json.WriteStringValue($"Every value is right, but the outputs settle in {grade.Settle} {Model.Unit}. They must settle within {_exercise.SettleBy}.");
                    if (grade.Failures.Count == 0 && !grade.PeriodMet)
                        json.WriteStringValue($"Every value is right, but the clock needs a period of {grade.MinimumPeriod} {Model.Unit}. It must run at {_exercise.Period}.");
                }
                json.WriteEndArray();
                json.WriteStartArray("failures");
                if (grade != null)
                    foreach (CheckFailure failure in grade.Failures)
                    {
                        json.WriteStartObject();
                        json.WriteString("port", failure.Port);
                        json.WriteNumber("time", failure.Time);
                        json.WriteString("got", failure.Got);
                        json.WriteString("wanted", failure.Wanted);
                        json.WriteEndObject();
                    }
                json.WriteEndArray();
            });
        }

        // -----------------------------------------------------------------
        // JSON
        // -----------------------------------------------------------------

        private static string Written(Action<Utf8JsonWriter> body)
        {
            var into = new ArrayBufferWriter<byte>();
            using (var json = new Utf8JsonWriter(into))
            {
                json.WriteStartObject();
                body(json);
                json.WriteEndObject();
            }
            return Encoding.UTF8.GetString(into.WrittenSpan);
        }

        private static void Pair(Utf8JsonWriter json, string name, Vec2 at)
        {
            json.WritePropertyName(name);
            Pair(json, at);
        }

        private static void Pair(Utf8JsonWriter json, Vec2 at)
        {
            json.WriteStartArray();
            json.WriteNumberValue(at.x);
            json.WriteNumberValue(at.y);
            json.WriteEndArray();
        }

        private static void Box(Utf8JsonWriter json, string name, Rect2 box)
        {
            json.WritePropertyName(name);
            Box(json, box);
        }

        private static void Box(Utf8JsonWriter json, Rect2 box)
        {
            json.WriteStartArray();
            json.WriteNumberValue(box.xMin);
            json.WriteNumberValue(box.yMin);
            json.WriteNumberValue(box.width);
            json.WriteNumberValue(box.height);
            json.WriteEndArray();
        }

        private static void Boxes(Utf8JsonWriter json, string name, List<Rect2> boxes)
        {
            json.WriteStartArray(name);
            foreach (Rect2 box in boxes)
                Box(json, box);
            json.WriteEndArray();
        }

        private static void Points(Utf8JsonWriter json, string name, IReadOnlyList<Vec2> points)
        {
            json.WriteStartArray(name);
            foreach (Vec2 point in points)
                Pair(json, point);
            json.WriteEndArray();
        }

        private static void Lines(Utf8JsonWriter json, string name, List<Vec2[]> lines)
        {
            json.WriteStartArray(name);
            foreach (Vec2[] line in lines)
            {
                json.WriteStartArray();
                foreach (Vec2 point in line)
                    Pair(json, point);
                json.WriteEndArray();
            }
            json.WriteEndArray();
        }

        private static void Names(Utf8JsonWriter json, string name, IReadOnlyList<ExerciseSignal> signals)
        {
            json.WriteStartArray(name);
            foreach (ExerciseSignal signal in signals)
                json.WriteStringValue(signal.Name);
            json.WriteEndArray();
        }
    }
}
