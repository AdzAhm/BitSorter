using System;
using System.Collections.Generic;
using UnityEngine.EventSystems;

namespace UnityEngine.InputSystem
{
    /// <summary>A key by where it is on the keyboard, not by what it types: the page's own name for it is beside each.</summary>
    public enum Key
    {
        None, Space, Enter, Tab, Backquote, Quote, Semicolon, Comma, Period, Slash, Backslash, LeftBracket, RightBracket, Minus, Equals,
        A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
        Digit1, Digit2, Digit3, Digit4, Digit5, Digit6, Digit7, Digit8, Digit9, Digit0,
        LeftShift, RightShift, LeftAlt, RightAlt, LeftCtrl, RightCtrl, LeftMeta, RightMeta, ContextMenu, Escape,
        LeftArrow, RightArrow, UpArrow, DownArrow, Backspace, PageDown, PageUp, Home, End, Insert, Delete,
        CapsLock, NumLock, PrintScreen, ScrollLock, Pause,
        NumpadEnter, NumpadDivide, NumpadMultiply, NumpadPlus, NumpadMinus, NumpadPeriod, NumpadEquals,
        Numpad0, Numpad1, Numpad2, Numpad3, Numpad4, Numpad5, Numpad6, Numpad7, Numpad8, Numpad9,
        F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    }

    public sealed class Vector2Control
    {
        internal Vector2 Value;
        public Vector2 ReadValue() => Value;
    }

    public class ButtonControl
    {
        internal bool Down;
        internal int PressedAt = -1, ReleasedAt = -1;
        public virtual bool isPressed => Down || PressedAt == Time.frameCount;
        public virtual bool wasPressedThisFrame => PressedAt == Time.frameCount;
        public virtual bool wasReleasedThisFrame => ReleasedAt == Time.frameCount;

        internal void Set(bool down)
        {
            if (down == Down)
                return;
            Down = down;
            if (down)
                PressedAt = Time.frameCount;
            else
                ReleasedAt = Time.frameCount;
        }
    }

    public sealed class KeyControl : ButtonControl { }

    /// <summary>Either of two keys, or any of many: down while one is.</summary>
    public sealed class EitherControl : ButtonControl
    {
        private readonly ButtonControl[] _of;
        internal EitherControl(params ButtonControl[] of) => _of = of;
        public override bool isPressed { get { foreach (ButtonControl b in _of) if (b.isPressed) return true; return false; } }
        public override bool wasPressedThisFrame { get { foreach (ButtonControl b in _of) if (b.wasPressedThisFrame) return true; return false; } }
        public override bool wasReleasedThisFrame { get { foreach (ButtonControl b in _of) if (b.wasReleasedThisFrame) return true; return false; } }
    }

    public sealed class Mouse
    {
        public static Mouse current { get; } = new Mouse();
        public Vector2Control position { get; } = new Vector2Control();
        public Vector2Control delta { get; } = new Vector2Control();
        public Vector2Control scroll { get; } = new Vector2Control();
        public ButtonControl leftButton { get; } = new ButtonControl();
        public ButtonControl rightButton { get; } = new ButtonControl();
        public ButtonControl middleButton { get; } = new ButtonControl();
        internal ButtonControl Of(int button) => button == 0 ? leftButton : button == 1 ? rightButton : middleButton;
    }

    public sealed class Keyboard
    {
        public static Keyboard current { get; } = new Keyboard();
        private readonly KeyControl[] _keys = new KeyControl[Enum.GetValues(typeof(Key)).Length];

        private Keyboard()
        {
            for (int i = 0; i < _keys.Length; i++)
                _keys[i] = new KeyControl();
            shiftKey = new EitherControl(this[Key.LeftShift], this[Key.RightShift]);
            ctrlKey = new EitherControl(this[Key.LeftCtrl], this[Key.RightCtrl]);
            altKey = new EitherControl(this[Key.LeftAlt], this[Key.RightAlt]);
            anyKey = new EitherControl(_keys);
        }

        public KeyControl this[Key key] => _keys[(int)key];
        public ButtonControl shiftKey { get; }
        public ButtonControl ctrlKey { get; }
        public ButtonControl altKey { get; }
        public ButtonControl anyKey { get; }
        public KeyControl escapeKey => this[Key.Escape];
        public KeyControl enterKey => this[Key.Enter];
        public KeyControl numpadEnterKey => this[Key.NumpadEnter];
        public KeyControl spaceKey => this[Key.Space];
        public KeyControl tabKey => this[Key.Tab];
        public KeyControl slashKey => this[Key.Slash];
        public KeyControl sKey => this[Key.S];
        public KeyControl yKey => this[Key.Y];
        public KeyControl zKey => this[Key.Z];
        public KeyControl leftBracketKey => this[Key.LeftBracket];
        public KeyControl rightBracketKey => this[Key.RightBracket];
        public KeyControl leftMetaKey => this[Key.LeftMeta];
        public KeyControl rightMetaKey => this[Key.RightMeta];

        internal void ReleaseAll()
        {
            foreach (KeyControl key in _keys)
                key.Set(false);
        }
    }
}

namespace UnityEngine.InputSystem.UI { public sealed class InputSystemUIInputModule : Behaviour { } }

namespace UnityEngine.EventSystems
{
    using UnityEngine.InputSystem;

    /// <summary>
    /// What the page tells of the pointer and the keyboard, kept until the next frame reads it, so that a press and its release
    /// between two frames are both seen.
    /// </summary>
    public static class InputState
    {
        internal enum What { Move, Down, Up, Wheel, KeyDown, KeyUp, Lost, Cancel }

        internal struct Told
        {
            public What What;
            public float X, Y, DX, DY;
            public int Button, Clicks;
            public Key Key;
            public bool Shift, Ctrl, Alt, Meta;
        }

        private static readonly List<Told> Waiting = new List<Told>();

        /// <summary>What was told since the last frame, for the shell and the drawings to be given in the order it came.</summary>
        internal static readonly List<Told> Now = new List<Told>();

        internal static bool Shift, Ctrl, Alt, Meta;

        /// <summary>Whether anything has been told that no frame has read yet.</summary>
        public static bool Any => Waiting.Count > 0;

        /// <summary>The pointer moved: pixels from the window's top left.</summary>
        public static void Moved(float x, float y, int modifiers)
        {
            var told = Of(What.Move, x, y, modifiers);
            if (Waiting.Count > 0 && Waiting[Waiting.Count - 1].What == What.Move)
                Waiting[Waiting.Count - 1] = told;   // only where it got to matters between two presses
            else
                Waiting.Add(told);
        }

        public static void Pressed(float x, float y, int button, int clicks, int modifiers)
        {
            Told told = Of(What.Down, x, y, modifiers);
            told.Button = button;
            told.Clicks = clicks;
            Waiting.Add(told);
        }

        public static void Released(float x, float y, int button, int modifiers)
        {
            Told told = Of(What.Up, x, y, modifiers);
            told.Button = button;
            Waiting.Add(told);
        }

        /// <summary>The wheel, in notches, y up away from the hand.</summary>
        public static void Wheeled(float x, float y, float across, float up, int modifiers)
        {
            Told told = Of(What.Wheel, x, y, modifiers);
            told.DX = across;
            told.DY = up;
            Waiting.Add(told);
        }

        public static void KeyPressed(Key key, bool down, int modifiers)
        {
            Told told = Of(down ? What.KeyDown : What.KeyUp, float.NaN, 0f, modifiers);
            told.Key = key;
            Waiting.Add(told);
        }

        /// <summary>The window lost the keyboard: a key let go elsewhere is never told of, so all are let go now.</summary>
        public static void Lost() => Waiting.Add(new Told { What = What.Lost, X = float.NaN });

        public static void Cancelled() => Waiting.Add(new Told { What = What.Cancel, X = float.NaN });

        private static Told Of(What what, float x, float y, int modifiers) => new Told
        {
            What = what, X = x, Y = y, Shift = (modifiers & 1) != 0, Ctrl = (modifiers & 2) != 0, Alt = (modifiers & 4) != 0, Meta = (modifiers & 8) != 0,
        };

        /// <summary>How much of the view's time may pass between a press and its second, less than a double-click has, and in one frame of it.</summary>
        private const double Within = 0.35, AFrame = 0.05;

        /// <summary>More of that time than a double-click has, and how near two presses have to be to be one.</summary>
        private const double Past = 0.45, Near = 8.0;

        private static double _sincePress = double.PositiveInfinity, _owed;
        private static float _pressX, _pressY;

        /// <summary>
        /// The view counts a double-click on its own time, and a few slow frames can put its two presses too far apart, though the student
        /// was quick and the browser says so. So just after a press a slow frame passes less of that time, and the rest is given back once
        /// the next press has come or is too late to be a second. Frames that keep up are never touched. **And a press the browser counts
        /// as a first is never a second**: a frame passes a third of a second at most, so after a longer one a click from before it was
        /// taken for half of the double-click after it. Such a press passes what is missing.
        /// </summary>
        internal static double Held(double step)
        {
            Told press = default;
            foreach (Told told in Waiting)
                if (told.What == What.Down)
                {
                    press = told;
                    break;
                }

            int clicks = press.Clicks;
            if (_sincePress < Within)
            {
                double most = clicks > 1 ? Within - _sincePress : clicks == 1 ? double.PositiveInfinity : AFrame;
                _owed += step - Math.Min(step, most);
                step = Math.Min(step, most);
            }
            if (clicks == 1 && _sincePress + step < Past && Math.Abs(press.X - _pressX) <= Near && Math.Abs(press.Y - _pressY) <= Near)
            {
                double missing = Past - _sincePress - step;
                _owed = Math.Max(0.0, _owed - missing);
                step += missing;
            }
            _sincePress += step;
            if (_sincePress >= Within && clicks < 2)
            {
                step += _owed;
                _owed = 0.0;
            }
            if (clicks > 0)
            {
                _sincePress = 0.0;
                _pressX = press.X;
                _pressY = press.Y;
            }
            return step;
        }

        internal static void BeginFrame()
        {
            Now.Clear();
            Mouse mouse = Mouse.current;
            Keyboard keys = Keyboard.current;
            Vector2 was = mouse.position.Value;
            mouse.scroll.Value = Vector2.zero;

            // One press a frame, of a button or a key, and the pointer where it was made: what came after it in a slow frame waits
            // for the next, or a click followed at once by Escape was an Escape and then a click, and a click followed by a move a
            // click where the pointer had got to.
            bool pressed = false, acted = false;
            int taken = 0;
            for (; taken < Waiting.Count; taken++)
            {
                Told told = Waiting[taken];
                bool held = (told.What == What.KeyDown || told.What == What.KeyUp) && Holds(told.Key);   // held down with a press, to change it
                bool press = told.What == What.Down || told.What == What.KeyDown && !held;
                if ((press || held) && pressed)
                    break;
                if (acted && !float.IsNaN(told.X) && (told.X != mouse.position.Value.x || Screen.height - told.Y != mouse.position.Value.y))
                    break;
                pressed |= press;
                acted |= told.What == What.Down || told.What == What.Up;
                if (told.What == What.KeyDown && !keys[told.Key].Down && keys[told.Key].ReleasedAt == Time.frameCount)
                    break;
                Now.Add(told);
                if (!float.IsNaN(told.X))
                    mouse.position.Value = new Vector2(told.X, Screen.height - told.Y);
                if (told.What != What.Lost)
                {
                    Shift = told.Shift; Ctrl = told.Ctrl; Alt = told.Alt; Meta = told.Meta;
                }
                switch (told.What)
                {
                    case What.Down: mouse.Of(told.Button).Set(true); break;
                    case What.Up: mouse.Of(told.Button).Set(false); break;
                    case What.Wheel: mouse.scroll.Value += new Vector2(told.DX, told.DY); break;
                    case What.KeyDown: keys[told.Key].Set(true); break;
                    case What.KeyUp: keys[told.Key].Set(false); break;
                    case What.Lost: keys.ReleaseAll(); break;
                    case What.Cancel:
                        mouse.leftButton.Set(false);
                        mouse.rightButton.Set(false);
                        mouse.middleButton.Set(false);
                        break;
                }
            }
            Waiting.RemoveRange(0, taken);
            mouse.delta.Value = mouse.position.Value - was;
        }

        private static bool Holds(Key key) => key == Key.LeftShift || key == Key.RightShift || key == Key.LeftCtrl || key == Key.RightCtrl
            || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftMeta || key == Key.RightMeta;

        internal static void EndFrame() => Now.Clear();
    }

    public interface IEventSystemHandler { }
    public interface IPointerEnterHandler : IEventSystemHandler { void OnPointerEnter(PointerEventData eventData); }
    public interface IPointerExitHandler : IEventSystemHandler { void OnPointerExit(PointerEventData eventData); }
    public interface IPointerDownHandler : IEventSystemHandler { void OnPointerDown(PointerEventData eventData); }
    public interface IPointerUpHandler : IEventSystemHandler { void OnPointerUp(PointerEventData eventData); }
    public interface IPointerClickHandler : IEventSystemHandler { void OnPointerClick(PointerEventData eventData); }
    public interface IDragHandler : IEventSystemHandler { void OnDrag(PointerEventData eventData); }
    public interface IScrollHandler : IEventSystemHandler { void OnScroll(PointerEventData eventData); }
    public interface IDeselectHandler : IEventSystemHandler { void OnDeselect(BaseEventData eventData); }

    public class BaseEventData
    {
        public BaseEventData(EventSystem system) { }
        public virtual void Reset() { }
    }

    public struct RaycastResult { public GameObject gameObject; }

    public sealed class PointerEventData : BaseEventData
    {
        public enum InputButton { Left, Right, Middle }
        public PointerEventData(EventSystem system) : base(system) { }
        public InputButton button { get; set; }
        public Vector2 position { get; set; }
        public Vector2 pressPosition { get; set; }
        public Vector2 delta { get; set; }
        public Vector2 scrollDelta { get; set; }
        public bool dragging { get; set; }
        public int clickCount { get; set; }
        public Camera pressEventCamera => null;
    }

    /// <summary>
    /// Gives each press, move and turn of the wheel to what is under it: the shell where one of its elements takes it, else the
    /// topmost drawing's object, or the nearest over it that answers.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class EventSystem : MonoBehaviour
    {
        /// <summary>How far, in pixels, a press may move and still be a click: past it, it is a drag.</summary>
        public int pixelDragThreshold { get; set; } = 10;

        public static EventSystem current { get; private set; }
        public GameObject currentSelectedGameObject { get; private set; }

        private static readonly GameObject ShellStand = new GameObject("Shell") { Kept = true };
        private readonly List<GameObject> _under = new List<GameObject>();
        private GameObject _over;
        private readonly GameObject[] _pressed = new GameObject[3];
        private readonly PointerEventData[] _press = new PointerEventData[3];

        private void OnEnable() => current = this;
        private void OnDisable() { if (current == this) current = null; }

        public void SetSelectedGameObject(GameObject to)
        {
            if (to == currentSelectedGameObject)
                return;
            GameObject was = currentSelectedGameObject;
            currentSelectedGameObject = to;
            if (was != null)
                Tell<IDeselectHandler>(was, h => h.OnDeselect(new BaseEventData(this)));
        }

        /// <summary>Everything under a point, topmost first: the shell as one nameless thing over all the drawings.</summary>
        public void RaycastAll(PointerEventData at, List<RaycastResult> found)
        {
            if (UIElements.Panel.PickAny(at.position) != null)
                found.Add(new RaycastResult { gameObject = ShellStand });
            _under.Clear();
            Canvas.Under(at.position, _under);
            foreach (GameObject g in _under)
                found.Add(new RaycastResult { gameObject = g });
        }

        private GameObject Topmost(Vector2 at)
        {
            _under.Clear();
            Canvas.Under(at, _under);
            return _under.Count > 0 ? _under[0] : null;
        }

        private static void Tell<T>(GameObject to, Action<T> call) where T : class
        {
            foreach (Component c in to.Components.ToArray())
                if (c is T handler && !(c is Behaviour b && !b.isActiveAndEnabled))
                    Engine.Guard(() => call(handler));
        }

        private static GameObject Answering<T>(GameObject from) where T : class
        {
            for (Transform t = from == null ? null : from.transform; !(t is null); t = t.parent)
                if (t.gameObject.GetComponent<T>() != null)
                    return t.gameObject;
            return null;
        }

        private void Update()
        {
            UIElements.Panel.TakeTyping();
            foreach (InputState.Told told in InputState.Now.ToArray())
            {
                if (told.What == InputState.What.KeyDown)
                    UIElements.Panel.TakeKey(told);
                if (told.What == InputState.What.KeyDown || told.What == InputState.What.KeyUp)
                    continue;
                bool shell = Engine.Guarded(() => UIElements.Panel.Take(told));
                Give(told, shell);
            }
        }

        private void Give(InputState.Told told, bool shell)
        {
            if (float.IsNaN(told.X))
                return;
            var at = new Vector2(told.X, Screen.height - told.Y);
            GameObject top = shell ? null : Topmost(at);

            GameObject over = Answering<IPointerEnterHandler>(top);
            if (over != _over)
            {
                var moved = new PointerEventData(this) { position = at };
                if (_over != null)
                    Tell<IPointerExitHandler>(_over, h => h.OnPointerExit(moved));
                _over = over;
                if (over != null)
                    Tell<IPointerEnterHandler>(over, h => h.OnPointerEnter(moved));
            }

            switch (told.What)
            {
                case InputState.What.Down:
                {
                    var press = new PointerEventData(this)
                    {
                        button = (PointerEventData.InputButton)told.Button, position = at, pressPosition = at, clickCount = told.Clicks,
                    };
                    _press[told.Button] = press;
                    GameObject down = Answering<IPointerDownHandler>(top);
                    _pressed[told.Button] = Answering<IPointerClickHandler>(top) ?? down;

                    // The keyboard goes from whatever had it to what is pressed, or to nothing.
                    GameObject takes = shell ? ShellStand : Answering<IDeselectHandler>(top) ?? Answering<UI.Selectable>(top);
                    if (takes != currentSelectedGameObject)
                        SetSelectedGameObject(shell ? ShellStand : null);
                    if (down != null)
                        Tell<IPointerDownHandler>(down, h => h.OnPointerDown(press));
                    break;
                }

                case InputState.What.Move:
                    for (int b = 0; b < 3; b++)
                    {
                        PointerEventData press = _press[b];
                        if (press == null || _pressed[b] == null)
                            continue;
                        press.delta = at - press.position;
                        press.position = at;
                        if ((at - press.pressPosition).sqrMagnitude >= pixelDragThreshold * pixelDragThreshold)
                            press.dragging = true;
                        if (press.dragging)
                            Tell<IDragHandler>(_pressed[b], h => h.OnDrag(press));
                    }
                    break;

                case InputState.What.Up:
                {
                    PointerEventData press = _press[told.Button];
                    GameObject pressed = _pressed[told.Button];
                    _press[told.Button] = null;
                    _pressed[told.Button] = null;
                    if (press == null || pressed == null)
                        break;
                    press.position = at;
                    Tell<IPointerUpHandler>(pressed, h => h.OnPointerUp(press));
                    if (Answering<IPointerClickHandler>(top) == pressed)
                        Tell<IPointerClickHandler>(pressed, h => h.OnPointerClick(press));
                    break;
                }

                case InputState.What.Wheel:
                {
                    GameObject takes = Answering<IScrollHandler>(top);
                    if (takes != null)
                        Tell<IScrollHandler>(takes, h => h.OnScroll(new PointerEventData(this) { position = at, scrollDelta = new Vector2(told.DX, told.DY) }));
                    break;
                }
            }
        }
    }
}
