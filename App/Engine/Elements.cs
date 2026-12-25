using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine.EventSystems;

namespace UnityEngine
{
    public enum KeyCode { None = 0, Backspace = 8, Tab = 9, Return = 13, Escape = 27, Space = 32, Delete = 127, KeypadEnter = 271, UpArrow = 273, DownArrow, RightArrow, LeftArrow }
    [Flags] public enum EventModifiers { None = 0, Shift = 1, Control = 2, Alt = 4, Command = 8 }
}

namespace UnityEngine.UIElements
{
    public enum PickingMode { Position, Ignore }
    public enum TrickleDown { NoTrickleDown, TrickleDown }
    public enum PanelScaleMode { ConstantPixelSize, ConstantPhysicalSize, ScaleWithScreenSize }
    public enum PanelScreenMatchMode { MatchWidthOrHeight, Shrink, Expand }
    public enum ScrollViewMode { Vertical, Horizontal, VerticalAndHorizontal }
    public enum ScrollerVisibility { Auto, AlwaysVisible, Hidden }
    public enum LineCap { Butt, Round }
    public enum LineJoin { Miter, Bevel, Round }
    public enum FillRule { NonZero, OddEven }
    public enum ArcDirection { Clockwise, CounterClockwise }

    // -----------------------------------------------------------------
    // Events
    // -----------------------------------------------------------------

    public interface IEventHandler { }

    public abstract class EventBase : IDisposable
    {
        internal bool Stopped, StoppedNow;
        public IEventHandler target { get; set; }
        public IEventHandler currentTarget { get; internal set; }
        internal virtual bool Bubbles => true;
        internal virtual bool Trickles => true;
        public void StopPropagation() => Stopped = true;
        public void StopImmediatePropagation() => Stopped = StoppedNow = true;
        public void PreventDefault() { }
        public void Dispose() { }
        internal virtual void At(VisualElement here) { }
    }

    public sealed class FocusInEvent : EventBase { }
    public sealed class FocusOutEvent : EventBase { }
    public sealed class NavigationMoveEvent : EventBase { }
    public sealed class NavigationSubmitEvent : EventBase { public static NavigationSubmitEvent GetPooled() => new NavigationSubmitEvent(); }
    public sealed class DetachFromPanelEvent : EventBase { internal override bool Bubbles => false; }
    public sealed class AttachToPanelEvent : EventBase { internal override bool Bubbles => false; }

    public sealed class GeometryChangedEvent : EventBase
    {
        internal override bool Bubbles => false;
        internal override bool Trickles => false;
        public Rect oldRect { get; internal set; }
        public Rect newRect { get; internal set; }
    }

    public sealed class ChangeEvent<T> : EventBase
    {
        public T previousValue { get; internal set; }
        public T newValue { get; internal set; }
    }

    public sealed class KeyDownEvent : EventBase
    {
        public char character { get; private set; }
        public KeyCode keyCode { get; private set; }
        public EventModifiers modifiers { get; private set; }
        public bool shiftKey => (modifiers & EventModifiers.Shift) != 0;
        public bool ctrlKey => (modifiers & EventModifiers.Control) != 0;
        public bool altKey => (modifiers & EventModifiers.Alt) != 0;
        public static KeyDownEvent GetPooled(char character, KeyCode key, EventModifiers modifiers) =>
            new KeyDownEvent { character = character, keyCode = key, modifiers = modifiers };
    }

    public abstract class PointerEventBase : EventBase
    {
        public int pointerId { get; internal set; }
        public int button { get; internal set; }
        public int clickCount { get; internal set; }
        public Vector3 position { get; internal set; }
        public Vector3 localPosition { get; private set; }
        public Vector3 deltaPosition { get; internal set; }
        public bool shiftKey { get; internal set; }
        public bool ctrlKey { get; internal set; }
        public bool altKey { get; internal set; }
        internal override void At(VisualElement here) => localPosition = position - (Vector3)here.worldBound.position;
    }

    public sealed class PointerDownEvent : PointerEventBase { }
    public sealed class PointerMoveEvent : PointerEventBase { }
    public sealed class PointerUpEvent : PointerEventBase { }
    public sealed class PointerCancelEvent : PointerEventBase { }
    public sealed class PointerCaptureOutEvent : PointerEventBase { internal override bool Bubbles => false; }
    public sealed class PointerEnterEvent : PointerEventBase { internal override bool Bubbles => false; }
    public sealed class PointerLeaveEvent : PointerEventBase { internal override bool Bubbles => false; }
    public sealed class WheelEvent : PointerEventBase { public Vector3 delta { get; internal set; } public Vector2 localMousePosition => localPosition; public Vector2 mousePosition => position; }

    // -----------------------------------------------------------------
    // The panel
    // -----------------------------------------------------------------

    public sealed class ThemeStyleSheet : ScriptableObject { }

    public sealed class PanelSettings : ScriptableObject
    {
        public PanelScaleMode scaleMode { get; set; }
        public Vector2Int referenceResolution { get; set; }
        public PanelScreenMatchMode screenMatchMode { get; set; }
        public float match { get; set; }
        public float sortingOrder { get; set; }
        public ThemeStyleSheet themeStyleSheet { get; set; }
        public bool clearColor { get; set; }
    }

    public sealed class UIDocument : Behaviour
    {
        private Panel _panel;
        public PanelSettings panelSettings { get; set; }
        public VisualElement rootVisualElement { get; private set; }

        internal override void DoEnable()
        {
            _panel ??= new Panel();
            _panel.Open();
            if (rootVisualElement == null)
            {
                rootVisualElement = new VisualElement();
                _panel.visualTree.Add(rootVisualElement);
            }
        }

        internal override void DoDisable() => _panel?.Close();
    }

    public interface IPanel
    {
        VisualElement visualTree { get; }
        FocusController focusController { get; }
        float scaledPixelsPerPoint { get; }
        VisualElement Pick(Vector2 point);
    }

    public static class RuntimePanelUtils
    {
        /// <summary>A point of the window, in pixels from its top left, in the panel's units.</summary>
        public static Vector2 ScreenToPanel(IPanel panel, Vector2 point) => point / panel.scaledPixelsPerPoint;
    }

    public sealed class FocusController
    {
        private readonly Panel _panel;
        internal FocusController(Panel panel) => _panel = panel;
        public VisualElement focusedElement { get; private set; }
        public void IgnoreEvent(EventBase e) { }

        internal void To(VisualElement element)
        {
            if (element == focusedElement)
                return;
            VisualElement was = focusedElement;
            focusedElement = element;
            _panel.Say('F', element is TextField field ? field.Words.Id : 0);
            if (was != null)
                Panel.Send(new FocusOutEvent(), was);
            if (element != null && focusedElement == element)
                Panel.Send(new FocusInEvent(), element);
        }
    }

    /// <summary>
    /// The shell: a tree of elements the page keeps a copy of. Each frame's changes are written out as lines and handed over at
    /// once, and what the page laid out is read back at once, only for the elements something asks the place of.
    /// </summary>
    public sealed class Panel : IPanel
    {
        private const int Pointer = 0;
        private static readonly List<Panel> Open_ = new List<Panel>();
        internal static readonly Dictionary<int, VisualElement> ById = new Dictionary<int, VisualElement>();
        private static readonly StringBuilder Out = new StringBuilder();
        private static readonly List<VisualElement> Dirty = new List<VisualElement>();
        private static readonly HashSet<VisualElement> Watched = new HashSet<VisualElement>();
        internal static readonly List<Scheduled> Timers = new List<Scheduled>();
        private static bool _laid = true;
        private static Vector2 _laidFor;

        private static VisualElement _captured;
        private static Button _pressing;
        private static readonly List<VisualElement> Over = new List<VisualElement>();

        // The last pick, good until the shell changes or a frame goes by.
        private static Vector2 _pickedAt;
        private static int _pickedFrame = -1;
        private static VisualElement _picked;

        public VisualElement visualTree { get; }
        public FocusController focusController { get; }
        public float scaledPixelsPerPoint => Screen.UnitScale;

        internal Panel()
        {
            focusController = new FocusController(this);
            visualTree = new VisualElement { pickingMode = PickingMode.Ignore };
        }

        internal void Open()
        {
            Open_.Add(this);
            Say('R', visualTree.Id);
            visualTree.Join(this);
        }

        internal void Close()
        {
            focusController.To(null);
            Open_.Remove(this);
            visualTree.Leave();
            Say('D', visualTree.Id);
        }

        // ---- telling the page ----

        /// <summary>One change: a letter for what it is, the element's number, and the rest between bars no text has.</summary>
        internal void Say(char what, int id, string rest = null)
        {
            Out.Append(what).Append(id);
            if (rest != null)
                Out.Append('\u001f').Append(rest.Replace('\u001e', '\ufffd'));   // a file's own words may have one, which would end this change and begin another
            Out.Append('\u001e');
            _laid = false;
            _pickedFrame = -1;
        }

        internal static void Mark(VisualElement element)
        {
            Dirty.Add(element);
            _pickedFrame = -1;
        }

        internal static void Watch(VisualElement element)
        {
            if (Watched.Add(element))
                _laid = false;
        }

        internal static void Forget(VisualElement element) => Watched.Remove(element);

        internal static void Flush()
        {
            if (VisualElement.Gone.Count > 0)
                lock (VisualElement.Gone)
                {
                    foreach (int id in VisualElement.Gone)
                        Out.Append('X').Append(id).Append('\u001e');
                    VisualElement.Gone.Clear();
                }
            for (int i = 0; i < Dirty.Count; i++)
                Dirty[i].Tell();
            Dirty.Clear();
            if (Out.Length == 0)
                return;
            string changes = Out.ToString();
            Out.Clear();
            Engine.Host.Shell(changes);
        }

        /// <summary>Numbers a place is read back as: in the panel, left and top, its width and height, its place in its parent, and its insides' four edges.</summary>
        public const int PlaceStride = 10;
        private static int[] _ids = new int[64];
        private static double[] _places = new double[64 * PlaceStride];
        private static readonly List<VisualElement> Asked = new List<VisualElement>();

        private static void Measure()
        {
            var window = new Vector2(Screen.width, Screen.height);
            if (_laid && _laidFor == window)
                return;
            _laid = true;
            _laidFor = window;
            Asked.Clear();
            Asked.AddRange(Watched);
            Read(Asked);
        }

        private static void Read(List<VisualElement> asked)
        {
            if (asked.Count == 0)
                return;
            if (_ids.Length < asked.Count)
            {
                _ids = new int[asked.Count * 2];
                _places = new double[asked.Count * 2 * PlaceStride];
            }
            Array.Clear(_ids, 0, _ids.Length);
            for (int i = 0; i < asked.Count; i++)
                _ids[i] = asked[i].Id;
            Engine.Host.Measure(_ids, _places);
            for (int i = 0; i < asked.Count; i++)
                asked[i].Placed(_places.AsSpan(i * PlaceStride, PlaceStride));
        }

        /// <summary>An element's place asked for the first time: worked out now, and kept up from now on.</summary>
        internal static void ReadNow(VisualElement element)
        {
            Watched.Add(element);
            Flush();
            Read(new List<VisualElement> { element });
        }

        internal static void UpdateAll()
        {
            for (int i = 0; i < Timers.Count; i++)
                Timers[i].Run();
            // A change of place may itself change the shell, as a page fitting its rows does: a few rounds settle it.
            for (int round = 0; round < 5; round++)
            {
                Flush();
                Measure();
                bool more = false;
                foreach (VisualElement element in Watched.ToArray())
                    more |= element.TellPlace();
                if (!more)
                    break;
            }
            Flush();
        }

        // ---- the pointer ----

        public VisualElement Pick(Vector2 point)
        {
            Vector2 pixels = point * scaledPixelsPerPoint;
            VisualElement under = PickTop(pixels);
            return under != null && under.panel == this ? under : null;
        }

        /// <summary>The element under a point of the window, in pixels from its top left.</summary>
        private static VisualElement PickTop(Vector2 pixels)
        {
            if (_pickedFrame == Time.frameCount && _pickedAt.x == pixels.x && _pickedAt.y == pixels.y)
                return _picked;
            Flush();
            ById.TryGetValue(Engine.Host.Pick(pixels.x, pixels.y), out _picked);
            _pickedAt = pixels;
            _pickedFrame = Time.frameCount;
            return _picked;
        }

        internal static VisualElement PickAny(Vector2 screen) => PickTop(new Vector2(screen.x, Screen.height - screen.y));

        private static T Of<T>(in InputState.Told told, T e) where T : PointerEventBase
        {
            e.pointerId = Pointer;
            e.button = told.Button;
            e.clickCount = told.Clicks;
            e.position = new Vector2(told.X, told.Y) / Screen.UnitScale;
            e.shiftKey = told.Shift;
            e.ctrlKey = told.Ctrl;
            e.altKey = told.Alt;
            return e;
        }

        /// <summary>Gives the shell what the pointer did; true where one of its elements was under it.</summary>
        internal static bool Take(InputState.Told told)
        {
            if (told.What == InputState.What.Cancel)
            {
                if (_captured != null)
                    Send(new PointerCancelEvent(), _captured);
                _captured = null;
                _pressing = null;
                return false;
            }
            if (float.IsNaN(told.X))
                return false;

            VisualElement under = PickTop(new Vector2(told.X, told.Y));
            Pass(told, under);
            VisualElement to = _captured ?? under;
            switch (told.What)
            {
                case InputState.What.Down:
                {
                    Panel panel = under?.OwnPanel;
                    VisualElement takes = under;
                    while (takes != null && !takes.focusable)
                        takes = takes.parent;
                    if (panel != null)
                        panel.focusController.To(takes);
                    else
                        foreach (Panel p in Open_.ToArray())
                            p.focusController.To(null);
                    if (under != null)
                    {
                        _pressing = null;
                        for (VisualElement e = under; e != null && told.Button == 0; e = e.parent)
                            if (e is Button b)
                            {
                                _pressing = b.enabledInHierarchy ? b : null;
                                break;
                            }
                        Send(Of(told, new PointerDownEvent()), under);
                    }
                    break;
                }

                case InputState.What.Move:
                    if (to != null)
                        Send(Of(told, new PointerMoveEvent()), to);
                    break;

                case InputState.What.Up:
                {
                    Button pressed = told.Button == 0 ? _pressing : null;
                    if (told.Button == 0)
                        _pressing = null;
                    if (to != null)
                        Send(Of(told, new PointerUpEvent()), to);
                    if (pressed != null && pressed.panel != null && (under == pressed || pressed.Contains(under)))
                        pressed.Click();
                    break;
                }

                case InputState.What.Wheel:
                    // Its turn is away from the hand up, and the shell's is down the page.
                    if (under != null)
                    {
                        WheelEvent wheel = Of(told, new WheelEvent());
                        wheel.delta = new Vector3(told.DX * 3f, -told.DY * 3f);
                        Send(wheel, under);
                    }
                    break;
            }
            return under != null || _captured != null;
        }

        private static readonly List<VisualElement> Path = new List<VisualElement>();

        /// <summary>Tells each element the pointer came over, or went from, that it did.</summary>
        private static void Pass(in InputState.Told told, VisualElement under)
        {
            if (Over.Count > 0 ? Over[0] == under : under == null)
                return;
            Path.Clear();
            for (VisualElement e = under; e != null; e = e.parent)
                Path.Add(e);
            VisualElement[] was = Over.ToArray(), now = Path.ToArray();
            Over.Clear();
            Over.AddRange(now);
            foreach (VisualElement e in was)
                if (Array.IndexOf(now, e) < 0)
                    Send(Of(told, new PointerLeaveEvent()), e);
            for (int i = now.Length - 1; i >= 0; i--)
                if (Array.IndexOf(was, now[i]) < 0)
                    Send(Of(told, new PointerEnterEvent()), now[i]);
        }

        internal static void Capture(VisualElement element)
        {
            VisualElement was = _captured;
            _captured = element;
            if (was != null && was != element)
                Send(new PointerCaptureOutEvent(), was);
        }

        internal static bool Captured(VisualElement element) => _captured == element;

        // ---- the keyboard ----

        /// <summary>A key given to the field that has the keyboard, if one does.</summary>
        internal static void TakeKey(InputState.Told told)
        {
            foreach (Panel panel in Open_)
            {
                VisualElement focused = panel.focusController.focusedElement;
                if (focused == null)
                    continue;
                KeyCode code = told.Key switch
                {
                    InputSystem.Key.Enter => KeyCode.Return, InputSystem.Key.NumpadEnter => KeyCode.KeypadEnter, InputSystem.Key.Escape => KeyCode.Escape,
                    InputSystem.Key.Tab => KeyCode.Tab, InputSystem.Key.Space => KeyCode.Space, InputSystem.Key.Backspace => KeyCode.Backspace,
                    InputSystem.Key.Delete => KeyCode.Delete, InputSystem.Key.UpArrow => KeyCode.UpArrow, InputSystem.Key.DownArrow => KeyCode.DownArrow,
                    InputSystem.Key.LeftArrow => KeyCode.LeftArrow, InputSystem.Key.RightArrow => KeyCode.RightArrow, _ => KeyCode.None,
                };
                EventModifiers modifiers = (told.Shift ? EventModifiers.Shift : 0) | (told.Ctrl ? EventModifiers.Control : 0) | (told.Alt ? EventModifiers.Alt : 0);
                Send(KeyDownEvent.GetPooled('\0', code, modifiers), focused);
                return;
            }
        }

        private static readonly List<(int Id, string Text, int From, int To, bool Changed)> Typing = new List<(int, string, int, int, bool)>();

        /// <summary>The page's field with this number was typed in, or its choice of letters moved: kept until the next frame.</summary>
        public static void Typed(int id, string text, int anchor, int focus, bool changed) => Typing.Add((id, text, anchor, focus, changed));

        internal static void TakeTyping()
        {
            if (Typing.Count == 0)
                return;
            foreach (var (id, text, from, to, changed) in Typing.ToArray())
                if (ById.TryGetValue(id, out VisualElement e) && e.parent?.parent is TextField field)
                    field.TakeTyped(text, from, to, changed);
            Typing.Clear();
        }

        // ---- sending an event ----

        internal static void Send(EventBase e, VisualElement target)
        {
            e.target ??= target;
            var path = new List<VisualElement>();
            for (VisualElement at = target; at != null; at = at.parent)
                path.Add(at);
            if (e.Trickles)
                for (int i = path.Count - 1; i >= 0 && !e.Stopped; i--)
                    path[i].Hear(e, true);
            for (int i = 0; i < path.Count && !e.Stopped; i++)
            {
                path[i].Hear(e, false);
                if (!e.Bubbles)
                    break;
            }
        }
    }

    // -----------------------------------------------------------------
    // Elements
    // -----------------------------------------------------------------

    public interface IResolvedStyle
    {
        DisplayStyle display { get; }
        float left { get; }
        float top { get; }
        float bottom { get; }
        float right { get; }
        float width { get; }
        float height { get; }
    }

    public class VisualElement : IEventHandler, IResolvedStyle
    {
        public enum MeasureMode { Undefined, Exactly, AtMost }

        private static int _ids;
        internal readonly int Id = ++_ids;
        private readonly List<VisualElement> _children = new List<VisualElement>();
        private HashSet<string> _classes;
        private List<(Type Type, bool Trickle, Delegate Call, Action<EventBase> Send)> _calls;
        private Style _style;
        private Panel _panel;
        private bool _made, _dirty, _restyled = true, _watched, _paint = true;
        private bool _enabled = true, _focusable;
        private PickingMode _picking;
        private Rect _world, _layout, _inside, _told = new Rect(float.NaN, 0f, 0f, 0f);
        private Action<MeshGenerationContext> _draws;

        public string name { get; set; } = "";
        public object userData { get; set; }
        public string tooltip { get; set; }
        public VisualElement parent { get; private set; }
        public Style style => _style ??= new Style(this);
        public IResolvedStyle resolvedStyle => this;
        public IPanel panel => _panel;
        internal Panel OwnPanel => _panel;
        public FocusController focusController => _panel?.focusController;
        public virtual VisualElement contentContainer => this;
        public int childCount => contentContainer._children.Count;
        public VisualElement this[int i] => contentContainer._children[i];
        public VisualElement ElementAt(int i) => this[i];
        public IEnumerable<VisualElement> Children() => contentContainer._children;
        public bool focusable { get => _focusable; set => _focusable = value; }
        public PickingMode pickingMode { get => _picking; set { if (_picking == value) return; _picking = value; Restyled(); } }
        public bool enabledSelf => _enabled;
        public bool enabledInHierarchy => _enabled && (parent == null || parent.enabledInHierarchy);
        public bool visible { get => style.visibility.value != Visibility.Hidden; set => style.visibility = value ? Visibility.Visible : Visibility.Hidden; }
        public IVisualElementScheduler schedule => new Scheduler(this);
        public void SetEnabled(bool enabled) => _enabled = enabled;

        /// <summary>What the page makes for it: a plain box, a box with words, a field's typing or a page that scrolls.</summary>
        internal virtual char Sort => 'v';

        // ---- the tree ----

        public void Add(VisualElement child) => Insert(childCount, child);

        public void Insert(int index, VisualElement child) => contentContainer.Put(index, child);

        internal void Put(int index, VisualElement child)
        {
            child.RemoveFromHierarchy();
            index = Math.Min(index, _children.Count);
            _children.Insert(index, child);
            child.parent = this;
            if (_panel != null)
                child.Join(_panel);
        }

        public void Remove(VisualElement child)
        {
            if (child.parent == contentContainer)
                child.RemoveFromHierarchy();
        }

        public void RemoveAt(int index) => this[index].RemoveFromHierarchy();

        public void Clear()
        {
            VisualElement inside = contentContainer;
            for (int i = inside._children.Count - 1; i >= 0; i--)
                inside._children[i].RemoveFromHierarchy();
        }

        public void RemoveFromHierarchy()
        {
            if (parent == null)
                return;
            Panel was = _panel;
            if (was != null)
            {
                if (was.focusController.focusedElement is VisualElement f && (f == this || Contains(f)))
                    was.focusController.To(null);
                Leave();
                was.Say('D', Id);
            }
            parent._children.Remove(this);
            parent = null;
        }

        public int IndexOf(VisualElement child) => contentContainer._children.IndexOf(child);

        public void BringToFront()
        {
            if (parent == null || parent._children[parent._children.Count - 1] == this)
                return;
            parent._children.Remove(this);
            parent._children.Add(this);
            _panel?.Say('A', Id, Placed(parent.Id, parent._children.Count - 1));
        }

        public void SendToBack()
        {
            if (parent == null || parent._children[0] == this)
                return;
            parent._children.Remove(this);
            parent._children.Insert(0, this);
            _panel?.Say('A', Id, Placed(parent.Id, 0));
        }

        private static string Placed(int parent, int index) => parent.ToString(CultureInfo.InvariantCulture) + "\u001f" + index.ToString(CultureInfo.InvariantCulture);

        public bool Contains(VisualElement other)
        {
            for (VisualElement e = other?.parent; e != null; e = e.parent)
                if (e == this)
                    return true;
            return false;
        }

        /// <summary>Put on a panel with everything in it: the page makes each the first time, and keeps it for the next.</summary>
        internal void Join(Panel to)
        {
            _panel = to;
            Panel.ById[Id] = this;
            if (!_made)
            {
                _made = true;
                to.Say('N', Id, Sort + "\u001f" + name);
            }
            if (parent != null)
                to.Say('A', Id, Placed(parent.Id, parent._children.IndexOf(this)));
            Changed();
            if (_watched)
                Panel.Watch(this);
            for (int i = 0; i < _children.Count; i++)
                _children[i].Join(to);
        }

        internal void Leave()
        {
            if (Panel.Captured(this))
                Panel.Capture(null);
            _panel = null;
            Panel.ById.Remove(Id);
            Panel.Forget(this);
            _told = new Rect(float.NaN, 0f, 0f, 0f);
            for (int i = 0; i < _children.Count; i++)
                _children[i].Leave();
        }

        /// <summary>
        /// The page drops an element no one here holds any more. Off the panel, an element may be put back, so it is kept until
        /// it is collected.
        /// </summary>
        ~VisualElement()
        {
            if (_made)
                lock (Gone)
                    Gone.Add(Id);
        }

        internal static readonly List<int> Gone = new List<int>();

        // ---- telling the page ----

        internal void Restyled()
        {
            _restyled = true;
            Changed();
        }

        internal void Changed()
        {
            if (_dirty || _panel == null)
                return;
            _dirty = true;
            Panel.Mark(this);
        }

        private static readonly StringBuilder Css = new StringBuilder();

        internal void Tell()
        {
            _dirty = false;
            if (_panel == null)
                return;
            if (_restyled)
            {
                _restyled = false;
                Css.Clear();
                Css.Append(_picking == PickingMode.Ignore ? "pointer-events:none;" : "pointer-events:auto;");
                _style?.Write(Css, this is TextElement);
                _panel.Say('S', Id, Css.ToString());
            }
            TellWords(_panel);
        }

        internal virtual void TellWords(Panel to) { }

        // ---- where it is ----

        /// <summary>From the page: its place, in the panel's units.</summary>
        internal void Placed(Span<double> at)
        {
            _world = new Rect((float)at[0], (float)at[1], (float)at[2], (float)at[3]);
            _layout = new Rect((float)at[4], (float)at[5], (float)at[2], (float)at[3]);
            _inside = new Rect((float)at[6], (float)at[7], (float)Math.Max(0.0, at[2] - at[6] - at[8]), (float)Math.Max(0.0, at[3] - at[7] - at[9]));
        }

        private void Watch()
        {
            if (_watched)
                return;
            _watched = true;
            if (_panel != null)
                Panel.ReadNow(this);
        }

        public Rect worldBound { get { Watch(); return _world; } }
        public Rect layout { get { Watch(); return _layout; } }
        public Rect contentRect { get { Watch(); return _inside; } }

        /// <summary>Says its place changed to whatever asked, and draws it again where its size has; true where anything was told.</summary>
        internal bool TellPlace()
        {
            if (_panel == null)
                return false;
            bool moved = !(Near(_told.x, _layout.x) && Near(_told.y, _layout.y) && Near(_told.width, _layout.width) && Near(_told.height, _layout.height));
            bool told = false;
            if (moved)
            {
                Rect was = float.IsNaN(_told.x) ? default : _told;
                _paint |= _told.width != _layout.width || _told.height != _layout.height;
                _told = _layout;
                if (Hears(typeof(GeometryChangedEvent)))
                {
                    Panel.Send(new GeometryChangedEvent { oldRect = was, newRect = _layout }, this);
                    told = true;
                }
            }
            if (_paint && _draws != null && _panel != null)
            {
                _paint = false;
                var context = new MeshGenerationContext(this);
                if (_layout.width > 0f && _layout.height > 0f)
                    _draws(context);
                _panel.Say('P', Id, context.painter2D.Written);
            }
            return told;
        }

        private static bool Near(float a, float b) => Math.Abs(a - b) < 0.02f;

        DisplayStyle IResolvedStyle.display => _style == null ? DisplayStyle.Flex : _style.display.value;
        float IResolvedStyle.left => layout.x;
        float IResolvedStyle.top => layout.y;
        float IResolvedStyle.width => layout.width;
        float IResolvedStyle.height => layout.height;
        float IResolvedStyle.bottom => parent == null ? 0f : parent.layout.height - layout.yMax;
        float IResolvedStyle.right => parent == null ? 0f : parent.layout.width - layout.xMax;

        // ---- drawing ----

        public Action<MeshGenerationContext> generateVisualContent
        {
            get => _draws;
            set
            {
                _draws = value;
                Watch();
                MarkDirtyRepaint();
            }
        }

        public void MarkDirtyRepaint() => _paint = true;

        // ---- classes and asking for elements ----

        public void AddToClassList(string of) => (_classes ??= new HashSet<string>()).Add(of);
        public void RemoveFromClassList(string of) => _classes?.Remove(of);
        public bool ClassListContains(string of) => _classes != null && _classes.Contains(of);

        internal IEnumerable<VisualElement> Below()
        {
            for (int i = 0; i < _children.Count; i++)
            {
                yield return _children[i];
                foreach (VisualElement e in _children[i].Below())
                    yield return e;
            }
        }

        // ---- events ----

        private bool Hears(Type type)
        {
            if (_calls != null)
                for (int i = 0; i < _calls.Count; i++)
                    if (_calls[i].Type == type)
                        return true;
            return false;
        }

        public void RegisterCallback<T>(Action<T> call, TrickleDown trickle = TrickleDown.NoTrickleDown) where T : EventBase
        {
            _calls ??= new List<(Type, bool, Delegate, Action<EventBase>)>();
            _calls.Add((typeof(T), trickle == TrickleDown.TrickleDown, call, e => call((T)e)));
            if (typeof(T) == typeof(GeometryChangedEvent) && !_watched)
            {
                _watched = true;
                if (_panel != null)
                    Panel.Watch(this);
            }
        }

        public void UnregisterCallback<T>(Action<T> call, TrickleDown trickle = TrickleDown.NoTrickleDown) where T : EventBase =>
            _calls?.RemoveAll(c => c.Type == typeof(T) && c.Call.Equals(call) && c.Trickle == (trickle == TrickleDown.TrickleDown));

        internal void Hear(EventBase e, bool trickling)
        {
            if (_calls == null)
                return;
            if (e is PointerEventBase && !(e is PointerLeaveEvent || e is PointerCaptureOutEvent) && !enabledInHierarchy)
                return;
            Type type = e.GetType();
            for (int i = 0; i < _calls.Count && !e.StoppedNow; i++)
            {
                if (_calls[i].Type != type || _calls[i].Trickle != trickling)
                    continue;
                e.currentTarget = this;
                e.At(this);
                try
                {
                    _calls[i].Send(e);
                }
                catch (Exception x)
                {
                    Engine.Report(x);
                }
            }
        }

        public void SendEvent(EventBase e)
        {
            Panel.Send(e, (VisualElement)e.target ?? this);
            if (e is NavigationSubmitEvent && !e.Stopped && this is Button b && b.enabledInHierarchy)
                b.Click();
        }

        public void Focus()
        {
            if (_panel != null && focusable && enabledInHierarchy)
                _panel.focusController.To(this);
        }

        public void Blur()
        {
            if (_panel != null && (_panel.focusController.focusedElement == this || Contains(_panel.focusController.focusedElement)))
                _panel.focusController.To(null);
        }
    }

    public static class PointerCaptureHelper
    {
        public static void CapturePointer(this VisualElement element, int pointer) => Panel.Capture(element);
        public static bool HasPointerCapture(this VisualElement element, int pointer) => Panel.Captured(element);
        public static void ReleasePointer(this VisualElement element, int pointer) { if (Panel.Captured(element)) Panel.Capture(null); }
    }

    public readonly struct UQueryBuilder<T> where T : VisualElement
    {
        private readonly VisualElement _in;
        private readonly string _name, _class;
        internal UQueryBuilder(VisualElement within, string name, string of) { _in = within; _name = name; _class = of; }

        private IEnumerable<T> All()
        {
            foreach (VisualElement e in new[] { _in }.Concat(_in.Below()))
                if (e is T found && (_name == null || e.name == _name) && (_class == null || e.ClassListContains(_class)))
                    yield return found;
        }

        public List<T> ToList() => All().ToList();
        public void ForEach(Action<T> call) => ToList().ForEach(call);
        public T First() => All().FirstOrDefault();
    }

    public static class UQueryExtensions
    {
        public static T Q<T>(this VisualElement e, string name = null, string className = null) where T : VisualElement => new UQueryBuilder<T>(e, name, className).First();
        public static VisualElement Q(this VisualElement e, string name = null, string className = null) => e.Q<VisualElement>(name, className);
        public static UQueryBuilder<T> Query<T>(this VisualElement e, string name = null, string className = null) where T : VisualElement => new UQueryBuilder<T>(e, name, className);
        public static UQueryBuilder<VisualElement> Query(this VisualElement e, string name = null, string className = null) => e.Query<VisualElement>(name, className);
    }

    // ---- something done again and again while an element is up ----

    public interface IVisualElementScheduler { IVisualElementScheduledItem Execute(Action call); }

    public interface IVisualElementScheduledItem
    {
        IVisualElementScheduledItem Every(long milliseconds);
        void Pause();
        void Resume();
    }

    internal sealed class Scheduler : IVisualElementScheduler
    {
        private readonly VisualElement _on;
        internal Scheduler(VisualElement on) => _on = on;
        public IVisualElementScheduledItem Execute(Action call) => new Scheduled(_on, call);
    }

    internal sealed class Scheduled : IVisualElementScheduledItem
    {
        private readonly VisualElement _on;
        private readonly Action _call;
        private double _every = -1.0, _next;

        internal Scheduled(VisualElement on, Action call)
        {
            _on = on;
            _call = call;
            Resume();
        }

        public IVisualElementScheduledItem Every(long milliseconds) { _every = milliseconds / 1000.0; return this; }
        public void Pause() => Panel.Timers.Remove(this);
        public void Resume()
        {
            if (!Panel.Timers.Contains(this))
                Panel.Timers.Add(this);
        }

        internal void Run()
        {
            if (_on.panel == null || Time.unscaledTimeAsDouble < _next)
                return;
            _next = Time.unscaledTimeAsDouble + Math.Max(0.0, _every);
            if (_every < 0.0)
                Pause();
            Engine.Guard(_call);
        }
    }

    // ---- words ----

    public class TextElement : VisualElement
    {
        private string _text = "";
        private bool _said;

        internal override char Sort => 't';
        public virtual string text { get => _text; set { value ??= ""; if (_text == value) return; _text = value; _said = false; Changed(); } }
        public bool enableRichText { get; set; } = true;

        internal override void TellWords(Panel to)
        {
            if (_said)
                return;
            _said = true;
            to.Say('T', Id, _text);
        }

        /// <summary>How large words would be drawn as this draws its own.</summary>
        public Vector2 MeasureTextSize(string words, float width, MeasureMode widthMode, float height, MeasureMode heightMode)
        {
            Font face = null;
            float size = 0f;
            for (VisualElement e = this; e != null && (face == null || size == 0f); e = e.parent)
            {
                face ??= e.style.Face;
                if (size == 0f)
                    size = e.style.fontSize.value.value;
            }
            if (face == null)
                return Vector2.zero;
            size = Style.Drawn(size);
            float wide = 0f, line = 0f, word = 0f;
            int lines = 1;
            bool wraps = widthMode != MeasureMode.Undefined && width > 0f;
            foreach (char c in words ?? "")
            {
                if (c == '\n')
                {
                    wide = Math.Max(wide, line);
                    line = word = 0f;
                    lines++;
                    continue;
                }
                float step = face.Advance(c) * size;
                word = c == ' ' ? 0f : word + step;
                if (wraps && c != ' ' && line + step > width && line + step > word)
                {
                    wide = Math.Max(wide, line - (word - step));
                    line = word - step;
                    lines++;
                }
                line += step;
            }
            return new Vector2(Math.Max(wide, line), lines * face.LineHeight * size);
        }
    }

    public class Label : TextElement
    {
        public Label() { }
        public Label(string text) => this.text = text;
    }

    public class Button : TextElement
    {
        public event Action clicked;
        internal override char Sort => 'b';
        public Button() : this(null) { }
        public Button(Action clicked) { this.clicked = clicked; focusable = true; }

        internal void Click()
        {
            if (clicked != null)
                Engine.Guard(clicked);
        }
    }

    public interface ITextSelection
    {
        Color cursorColor { get; set; }
        Color selectionColor { get; set; }
        Vector2 cursorPosition { get; }
        int cursorIndex { get; }
        int selectIndex { get; }
    }

    /// <summary>A line to type in. The page's own field does the typing; this holds what it holds.</summary>
    public class TextField : VisualElement, ITextSelection
    {
        /// <summary>The part of a field its words stand in, which the page makes a real field of.</summary>
        internal sealed class Typed : TextElement
        {
            internal bool Many;
            internal override char Sort => Many ? 'm' : 'i';
            internal override void TellWords(Panel to) { }
        }

        public const string inputUssClassName = "unity-base-text-field__input";
        internal readonly Typed Words = new Typed();
        private string _value = "";
        private int _anchor, _focus;
        private Color _selection;

        public TextField()
        {
            focusable = true;
            style.flexDirection = FlexDirection.Row;
            var input = new VisualElement();
            input.AddToClassList(inputUssClassName);
            Add(input);
            input.Add(Words);
        }

        public string text => _value;
        public ITextSelection textSelection => this;
        public bool hideSoftKeyboard { get; set; }
        public bool isDelayed { get; set; }
        /// <summary>Whether it takes many lines, which the page needs to know as it makes the field: set as the field is made.</summary>
        public bool multiline { get => Words.Many; set => Words.Many = value; }
        public int maxLength { get; set; } = -1;
        public bool isReadOnly { get; set; }
        public int cursorIndex => _focus;
        public int selectIndex => _anchor;
        Color ITextSelection.cursorColor { get; set; }
        Color ITextSelection.selectionColor { get => _selection; set { _selection = value; Changed(); } }

        public string value
        {
            get => _value;
            set
            {
                string was = _value;
                if (was == (value ?? ""))
                    return;
                SetValueWithoutNotify(value);
                Panel.Send(new ChangeEvent<string> { previousValue = was, newValue = _value }, this);
            }
        }

        public void SetValueWithoutNotify(string to)
        {
            to ??= "";
            if (_value == to)
                return;
            _value = to;
            _anchor = _focus = Math.Min(_focus, to.Length);
            Changed();
        }

        internal override void TellWords(Panel to)
        {
            Color32 c = _selection;
            to.Say('V', Words.Id, _value);
            to.Say('G', Words.Id, $"rgba({c.r},{c.g},{c.b},{(c.a / 255f).ToString(CultureInfo.InvariantCulture)})");
        }

        internal void TakeTyped(string to, int anchor, int focus, bool changed)
        {
            string was = _value;
            if (changed)
                _value = to;
            _anchor = Math.Min(anchor, _value.Length);
            _focus = Math.Min(focus, _value.Length);
            if (changed && was != _value)
                Panel.Send(new ChangeEvent<string> { previousValue = was, newValue = _value }, this);
        }

        public void SelectAll() => SelectRange(_value.Length, 0);

        /// <summary>Chooses the letters between two places, the caret at the first.</summary>
        public void SelectRange(int cursor, int select)
        {
            _focus = Mathf.Clamp(cursor, 0, _value.Length);
            _anchor = Mathf.Clamp(select, 0, _value.Length);
            Panel.Flush();
            OwnPanel?.Say('C', Words.Id, _anchor.ToString(CultureInfo.InvariantCulture) + "\u001f" + _focus.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Where the caret is along the words, which are drawn without kerning so that this is where the page has it.</summary>
        public Vector2 cursorPosition
        {
            get
            {
                Font face = Words.style.Face ?? parentFace();
                float size = Style.Drawn(style.fontSize.value.value);
                return new Vector2(face == null ? 0f : face.Width(_value.Substring(0, Math.Min(_focus, _value.Length)), size) - Engine.Host.FieldScroll(Words.Id), 0f);
                Font parentFace() => style.Face;
            }
        }
    }

    public static class ValueChanged
    {
        public static bool RegisterValueChangedCallback(this TextField field, Action<ChangeEvent<string>> call)
        {
            field.RegisterCallback(call);
            return true;
        }
    }

    /// <summary>A page taller than its window, which the page itself scrolls.</summary>
    public class ScrollView : VisualElement
    {
        private sealed class Window : VisualElement { internal override char Sort => 's'; }
        private readonly VisualElement _inside = new VisualElement();
        public VisualElement contentViewport { get; } = new Window();
        public override VisualElement contentContainer => _inside ?? this;
        public ScrollViewMode mode { get; set; }
        public ScrollerVisibility horizontalScrollerVisibility { get; set; }
        public ScrollerVisibility verticalScrollerVisibility { get; set; }

        public ScrollView() : this(ScrollViewMode.Vertical) { }

        public ScrollView(ScrollViewMode mode)
        {
            this.mode = mode;
            _inside.style.flexShrink = 0f;
            contentViewport.style.flexGrow = 1f;
            Put(0, contentViewport);
            contentViewport.Add(_inside);
        }
    }

    // ---- drawing by hand ----

    public sealed class MeshGenerationContext
    {
        public VisualElement visualElement { get; }
        public Painter2D painter2D { get; } = new Painter2D();
        internal MeshGenerationContext(VisualElement e) => visualElement = e;
    }

    /// <summary>Lines and shapes in an element's own units, written down for the page to draw.</summary>
    public sealed class Painter2D
    {
        private readonly StringBuilder _out = new StringBuilder();
        internal string Written => _out.ToString();

        private void Put(char what, params float[] with)
        {
            _out.Append(what);
            for (int i = 0; i < with.Length; i++)
                _out.Append(i > 0 ? "," : "").Append(with[i].ToString("0.###", CultureInfo.InvariantCulture));
            _out.Append(' ');
        }

        private static string Css(Color colour)
        {
            Color32 c = colour;
            return $"#{c.r:x2}{c.g:x2}{c.b:x2}{c.a:x2} ";
        }

        private Color _fill, _stroke;
        private float _width = 1f;
        private LineCap _cap;
        private LineJoin _join;
        public Color fillColor { get => _fill; set { _fill = value; _out.Append('f').Append(Css(value)); } }
        public Color strokeColor { get => _stroke; set { _stroke = value; _out.Append('s').Append(Css(value)); } }
        public float lineWidth { get => _width; set { _width = value; Put('w', value); } }
        public LineCap lineCap { get => _cap; set { _cap = value; Put('c', (int)value); } }
        public LineJoin lineJoin { get => _join; set { _join = value; Put('j', (int)value); } }
        public void BeginPath() => Put('B');
        public void ClosePath() => Put('Z');
        public void MoveTo(Vector2 p) => Put('M', p.x, p.y);
        public void LineTo(Vector2 p) => Put('L', p.x, p.y);
        public void BezierCurveTo(Vector2 a, Vector2 b, Vector2 p) => Put('C', a.x, a.y, b.x, b.y, p.x, p.y);
        public void QuadraticCurveTo(Vector2 a, Vector2 p) => Put('Q', a.x, a.y, p.x, p.y);
        public void ArcTo(Vector2 a, Vector2 b, float radius) => Put('T', a.x, a.y, b.x, b.y, radius);
        public void Arc(Vector2 centre, float radius, Angle from, Angle to, ArcDirection way = ArcDirection.Clockwise) =>
            Put('A', centre.x, centre.y, radius, from.Degrees * Mathf.Deg2Rad, to.Degrees * Mathf.Deg2Rad, (int)way);
        public void Fill(FillRule rule = FillRule.NonZero) => Put('F', (int)rule);
        public void Stroke() => Put('S');
    }

    public struct Angle
    {
        internal float Degrees;
        public static implicit operator Angle(float degrees) => new Angle { Degrees = degrees };
    }
}
