using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UnityEngine
{
    public enum MeshTopology { Triangles = 0 }
    public enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera, WorldSpace }

    /// <summary>Triangles on their way to a renderer, which hands them straight on: one is shared by every drawing.</summary>
    public sealed class Mesh : Object
    {
        internal Vector3[] Points = Array.Empty<Vector3>();
        internal Color32[] Colours = Array.Empty<Color32>();
        internal Vector2[] Corners = Array.Empty<Vector2>();
        internal int[] Triangles = Array.Empty<int>();
        internal int PointCount, TriangleCount;
        internal bool Textured;

        public void Clear() { PointCount = TriangleCount = 0; Textured = false; }
        public void SetVertices(Vector3[] from, int start, int count) { Points = from; PointCount = count; }
        public void SetColors(Color32[] from, int start, int count) => Colours = from;
        public void SetUVs(int channel, Vector2[] from, int start, int count) { Corners = from; Textured = true; }
        public void SetIndices(int[] from, int start, int count, MeshTopology kind, int part, bool calculateBounds = true) { Triangles = from; TriangleCount = count; }
    }

    /// <summary>One drawing's place in the picture: what was last handed over for it, kept by the page under its number.</summary>
    public sealed class CanvasRenderer : Component
    {
        private static int _numbers;
        internal readonly int Number = ++_numbers;
        internal bool Empty = true;
        internal static bool Changed = true;
        internal override bool NeedsRect => true;

        public void SetMesh(Mesh m)
        {
            Changed = true;
            Empty = m == null || m.TriangleCount == 0;
            if (Empty)
                return;
            Engine.Host.Mesh(Number, MemoryMarshal.AsBytes(m.Points.AsSpan(0, m.PointCount)), MemoryMarshal.AsBytes(m.Colours.AsSpan(0, m.PointCount)),
                m.Textured ? MemoryMarshal.AsBytes(m.Corners.AsSpan(0, m.PointCount)) : default, m.Triangles.AsSpan(0, m.TriangleCount));
        }

        internal void SetLetters(ReadOnlySpan<int> letters)
        {
            Changed = true;
            Empty = letters.Length == 0;
            if (!Empty)
                Engine.Host.Text(Number, letters);
        }

        public void Clear() { Empty = true; Changed = true; }
        internal override void Killed() => Engine.Host.Drop(Number);
    }

    public sealed class CanvasGroup : Behaviour
    {
        private float _alpha = 1f;
        public float alpha { get => _alpha; set { if (_alpha == value) return; _alpha = value; CanvasRenderer.Changed = true; } }
        public bool interactable { get; set; } = true;
        public bool blocksRaycasts { get; set; } = true;
    }

    /// <summary>A sheet drawings are laid on: the window's, in units a 1920 by 1080 window has as many of as pixels.</summary>
    public sealed class Canvas : Behaviour
    {
        private static readonly List<Canvas> All = new List<Canvas>();
        private int _order;
        private bool _override;
        internal CanvasScaler Scaler;

        internal override bool NeedsRect => true;
        public RenderMode renderMode { get; set; }
        public Camera worldCamera { get; set; }
        public float planeDistance { get; set; }
        public float scaleFactor { get; private set; } = 1f;
        public bool overrideSorting { get => _override; set { _override = value; Engine.TreeVersion++; } }
        public int sortingOrder { get => _order; set { _order = value; Engine.TreeVersion++; } }
        public bool isRootCanvas => transform.parent == null || transform.parent.GetComponentInParent<Canvas>(true) == null;

        public Canvas rootCanvas
        {
            get
            {
                Canvas top = this;
                for (Transform t = transform.parent; !(t is null); t = t.parent)
                    if (t.TryGetComponent(out Canvas over))
                        top = over;
                return top;
            }
        }

        internal override void DoEnable() { All.Add(this); Fit(); }
        internal override void DoDisable() => All.Remove(this);

        internal static void Resized() => FitAll();

        internal static void FitAll()
        {
            for (int i = 0; i < All.Count; i++)
                All[i].Fit();
        }

        internal void Fit()
        {
            if (!isRootCanvas)
                return;
            var rect = (RectTransform)transform;
            Texture target = renderMode == RenderMode.ScreenSpaceCamera && worldCamera != null ? worldCamera.targetTexture : null;
            var window = target != null ? new Vector2(target.width, target.height) : new Vector2(Screen.width, Screen.height);
            float scale = Scaler == null ? 1f : Scaler.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize ? Scaler.scaleFactor : Screen.UnitScale;
            Vector2 size = window / scale, middle = window / 2f;
            Vector2 at = rect.Screen != null ? (Vector2)rect.localPosition : new Vector2(float.NaN, 0f);
            if (rect.Screen is Vector2 was && was.x == size.x && was.y == size.y && scale == scaleFactor && at.x == middle.x && at.y == middle.y)
                return;
            scaleFactor = scale;
            rect.Screen = size;
            rect.localPosition = middle;
            rect.localScale = new Vector3(scale, scale, 1f);
            Transform.Moves++;
        }

        // ---- what is drawn, back to front ----

        /// <summary>A drawing with what it is under: the masks it is cut to and the groups it fades with.</summary>
        internal sealed class Item
        {
            public Graphic Graphic;
            public Canvas Root;
            public int Order;
            public RectMask2D[] Masks;
            public CanvasGroup[] Groups;
        }

        internal static readonly List<Item> Items = new List<Item>();
        private static int _listedAt = -1, _drawnMoves = -1;

        private static void List()
        {
            if (_listedAt == Engine.TreeVersion)
                return;
            _listedAt = Engine.TreeVersion;
            CanvasRenderer.Changed = true;
            Items.Clear();
            var masks = new List<RectMask2D>();
            var groups = new List<CanvasGroup>();
            for (int i = 0; i < All.Count; i++)
                if (All[i].isRootCanvas)
                    Gather(All[i].transform, All[i], All[i]._order, masks, groups);
            // A sheet sorted over another is drawn after it, and within one the tree's own order stands.
            var sorted = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(Items, item => item.Order));
            Items.Clear();
            Items.AddRange(sorted);
        }

        private static void Gather(Transform t, Canvas root, int order, List<RectMask2D> masks, List<CanvasGroup> groups)
        {
            GameObject g = t.gameObject;
            if (!g.activeInHierarchy)
                return;
            int masked = masks.Count, grouped = groups.Count;
            Graphic drawn = null;
            for (int i = 0; i < g.Components.Count; i++)
            {
                switch (g.Components[i])
                {
                    case Canvas c when c._override && c.enabled: order = c._order; break;
                    case RectMask2D m when m.enabled: masks.Add(m); break;
                    case CanvasGroup c when c.enabled: groups.Add(c); break;
                    case Graphic d when d.enabled: drawn = d; break;
                }
            }
            if (drawn != null)
                Items.Add(new Item { Graphic = drawn, Root = root, Order = order, Masks = masks.ToArray(), Groups = groups.ToArray() });
            for (int i = 0; i < t.Children.Count; i++)
                Gather(t.Children[i], root, order, masks, groups);
            masks.RemoveRange(masked, masks.Count - masked);
            groups.RemoveRange(grouped, groups.Count - grouped);
        }

        /// <summary>Numbers an item is given to the page as: its kind, its number, its placing (six), how opaque it is, the window it is cut to (left, foot, right, top), its texture and its sheet's order.</summary>
        public const int Stride = 15;
        private static float[] _out = new float[Stride * 256];

        public static void ForceUpdateCanvases()
        {
            FitAll();
            List();
            for (int i = 0; i < Items.Count; i++)
                Items[i].Graphic.Rebuild();
        }

        internal static void Draw()
        {
            ForceUpdateCanvases();
            if (!CanvasRenderer.Changed && _drawnMoves == Transform.Moves)
                return;
            CanvasRenderer.Changed = false;
            _drawnMoves = Transform.Moves;
            int count = Write(null, Screen.width, Screen.height);
            Engine.Host.Draw(_out.AsSpan(0, count * Stride), count);
        }

        internal static byte[] Picture(Camera camera, int width, int height)
        {
            ForceUpdateCanvases();
            int count = Write(camera, width, height);
            CanvasRenderer.Changed = true;
            return Engine.Host.Picture(_out.AsSpan(0, count * Stride), count, width, height, camera.backgroundColor);
        }

        private static int Write(Camera camera, float width, float height)
        {
            int count = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                Item item = Items[i];
                if (item.Graphic.canvasRenderer.Empty || (item.Root.renderMode == RenderMode.ScreenSpaceCamera ? item.Root.worldCamera : null) != camera)
                    continue;
                float alpha = 1f, left = 0f, foot = 0f, right = width, top = height;
                for (int k = 0; k < item.Groups.Length; k++)
                    alpha *= item.Groups[k].alpha;
                if (alpha <= 0f)
                    continue;
                for (int k = 0; k < item.Masks.Length; k++)
                {
                    var rect = (RectTransform)item.Masks[k].transform;
                    Rect r = rect.rect;
                    Vector2 a = rect.Placed.Apply(r.min), b = rect.Placed.Apply(r.max);
                    left = Math.Max(left, a.x); foot = Math.Max(foot, a.y); right = Math.Min(right, b.x); top = Math.Min(top, b.y);
                }
                if (right <= left || top <= foot)
                    continue;
                if (_out.Length < (count + 1) * Stride)
                    Array.Resize(ref _out, _out.Length * 2);
                Placing p = item.Graphic.transform.Placed;
                int at = count++ * Stride;
                _out[at] = item.Graphic is TMP_Text ? 1f : 0f;
                _out[at + 1] = item.Graphic.canvasRenderer.Number;
                _out[at + 2] = p.A; _out[at + 3] = p.B; _out[at + 4] = p.C; _out[at + 5] = p.D; _out[at + 6] = p.E; _out[at + 7] = p.F;
                _out[at + 8] = alpha;
                _out[at + 9] = left; _out[at + 10] = foot; _out[at + 11] = right; _out[at + 12] = top;
                _out[at + 13] = item.Graphic.TextureNumber;
                _out[at + 14] = item.Order;
            }
            return count;
        }

        /// <summary>Everything under a point of the window that takes the pointer, the topmost first.</summary>
        internal static void Under(Vector2 point, List<GameObject> found)
        {
            List();
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                Item item = Items[i];
                if (!item.Graphic.raycastTarget || item.Root.renderMode != RenderMode.ScreenSpaceOverlay || !item.Graphic.canvas.TryGetComponent(out GraphicRaycaster _))
                    continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint(item.Graphic.rectTransform, point))
                    continue;
                bool cut = false;
                for (int k = 0; k < item.Masks.Length && !cut; k++)
                    cut = !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)item.Masks[k].transform, point);
                for (int k = 0; k < item.Groups.Length && !cut; k++)
                    cut = !item.Groups[k].blocksRaycasts;
                if (!cut)
                    found.Add(item.Graphic.gameObject);
            }
        }
    }
}

namespace UnityEngine.UI
{
    public sealed class CanvasScaler : Behaviour
    {
        public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize, ConstantPhysicalSize }
        public enum ScreenMatchMode { MatchWidthOrHeight, Expand, Shrink }
        private ScaleMode _mode;
        private float _factor = 1f;
        public ScaleMode uiScaleMode { get => _mode; set { _mode = value; Refit(); } }
        public float scaleFactor { get => _factor; set { _factor = value; Refit(); } }
        public Vector2 referenceResolution { get; set; }
        public ScreenMatchMode screenMatchMode { get; set; }
        public float matchWidthOrHeight { get; set; }
        internal override void DoEnable() => Refit();

        private void Refit()
        {
            if (TryGetComponent(out Canvas canvas))
            {
                canvas.Scaler = this;
                canvas.Fit();
            }
        }
    }

    public sealed class GraphicRaycaster : Behaviour { }
    public sealed class RectMask2D : Behaviour { internal override bool NeedsRect => true; }

    public sealed class VertexHelper { public void Clear() { } }

    /// <summary>Anything drawn on a canvas. It draws itself again only once something says it has changed, or its size has.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public abstract class Graphic : MonoBehaviour
    {
        private Color _color = Color.white;
        private CanvasRenderer _renderer;
        private Canvas _canvas;
        private int _canvasAt = -1;
        private bool _dirty = true;
        private Rect _drawnAt;

        internal override bool NeedsRect => true;
        internal virtual int TextureNumber => 0;
        public virtual Color color { get => _color; set { if (_color == value) return; _color = value; SetVerticesDirty(); } }
        public bool raycastTarget { get; set; } = true;
        public RectTransform rectTransform => (RectTransform)transform;
        public CanvasRenderer canvasRenderer => _renderer ??= GetComponent<CanvasRenderer>();

        public Canvas canvas
        {
            get
            {
                if (_canvasAt != Engine.TreeVersion)
                {
                    _canvasAt = Engine.TreeVersion;
                    _canvas = GetComponentInParent<Canvas>(true);
                }
                return _canvas;
            }
        }

        public virtual void SetVerticesDirty() => _dirty = true;
        public virtual void SetLayoutDirty() { }
        public virtual void SetMaterialDirty() { }
        public virtual void SetAllDirty() => SetVerticesDirty();
        internal override void DoEnable() { _dirty = true; base.DoEnable(); }

        internal void Rebuild()
        {
            Rect now = rectTransform.rect;
            if (!_dirty && now == _drawnAt)
                return;
            _dirty = false;
            _drawnAt = now;
            try
            {
                UpdateGeometry();
            }
            catch (Exception e)
            {
                Engine.Report(e);
            }
        }

        protected virtual void UpdateGeometry() { }
        protected virtual void OnPopulateMesh(VertexHelper vh) { }
    }

    public abstract class MaskableGraphic : Graphic { public bool maskable { get; set; } = true; }

    /// <summary>A flat rectangle, or one drawn with a sprite whose corners keep their size.</summary>
    public sealed class Image : MaskableGraphic
    {
        public enum Type { Simple, Sliced, Tiled, Filled }
        private static readonly Mesh Made = new Mesh { Points = new Vector3[16], Colours = new Color32[16], Corners = new Vector2[16], Triangles = new int[54] };
        private static readonly float[] Xs = new float[4], Ys = new float[4], Us = new float[4], Vs = new float[4];
        private Sprite _sprite;
        private Type _type;
        private Color _tint = Color.white;

        public Sprite sprite { get => _sprite; set { if (_sprite == value) return; _sprite = value; SetVerticesDirty(); } }
        public Type type { get => _type; set { _type = value; SetVerticesDirty(); } }
        internal Color Tint { set { if (_tint == value) return; _tint = value; SetVerticesDirty(); } }
        internal override int TextureNumber => _sprite != null ? _sprite.texture.Number : 0;

        protected override void UpdateGeometry()
        {
            Rect r = rectTransform.rect;
            Color32 colour = color * _tint;
            Made.Clear();
            if (_sprite == null)
            {
                Made.PointCount = 4;
                Made.Points[0] = new Vector3(r.xMin, r.yMin);
                Made.Points[1] = new Vector3(r.xMin, r.yMax);
                Made.Points[2] = new Vector3(r.xMax, r.yMax);
                Made.Points[3] = new Vector3(r.xMax, r.yMin);
                for (int i = 0; i < 4; i++)
                    Made.Colours[i] = colour;
                int[] t = Made.Triangles;
                t[0] = 0; t[1] = 1; t[2] = 2; t[3] = 2; t[4] = 3; t[5] = 0;
                Made.TriangleCount = 6;
                canvasRenderer.SetMesh(Made);
                return;
            }

            _sprite.texture.Send();
            Made.Textured = true;
            Vector4 b = _type == Type.Sliced ? _sprite.border : Vector4.zero;
            float unit = 100f / _sprite.pixelsPerUnit, w = _sprite.rect.width, h = _sprite.rect.height;
            float left = b.x * unit, foot = b.y * unit, right = b.z * unit, top = b.w * unit;
            if (left + right > r.width && left + right > 0f)
            {
                float k = r.width / (left + right);
                left *= k; right *= k;
            }
            if (foot + top > r.height && foot + top > 0f)
            {
                float k = r.height / (foot + top);
                foot *= k; top *= k;
            }
            Xs[0] = r.xMin; Xs[1] = r.xMin + left; Xs[2] = r.xMax - right; Xs[3] = r.xMax;
            Ys[0] = r.yMin; Ys[1] = r.yMin + foot; Ys[2] = r.yMax - top; Ys[3] = r.yMax;
            Us[0] = 0f; Us[1] = b.x / w; Us[2] = 1f - b.z / w; Us[3] = 1f;
            Vs[0] = 0f; Vs[1] = b.y / h; Vs[2] = 1f - b.w / h; Vs[3] = 1f;
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                {
                    int at = y * 4 + x;
                    Made.Points[at] = new Vector3(Xs[x], Ys[y]);
                    Made.Corners[at] = new Vector2(Us[x], Vs[y]);
                    Made.Colours[at] = colour;
                }
            int n = 0;
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                {
                    int at = y * 4 + x;
                    Made.Triangles[n++] = at; Made.Triangles[n++] = at + 4; Made.Triangles[n++] = at + 5;
                    Made.Triangles[n++] = at + 5; Made.Triangles[n++] = at + 1; Made.Triangles[n++] = at;
                }
            Made.PointCount = 16;
            Made.TriangleCount = n;
            canvasRenderer.SetMesh(Made);
        }
    }

    public struct Navigation
    {
        public enum Mode { None, Horizontal, Vertical, Automatic, Explicit }
        public Mode mode { get; set; }
    }

    public struct ColorBlock
    {
        public Color normalColor { get; set; }
        public Color highlightedColor { get; set; }
        public Color pressedColor { get; set; }
        public Color selectedColor { get; set; }
        public Color disabledColor { get; set; }
        public float colorMultiplier { get; set; }
        public float fadeDuration { get; set; }
        internal static ColorBlock Default => new ColorBlock
        {
            normalColor = Color.white, highlightedColor = new Color(0.96f, 0.96f, 0.96f), pressedColor = new Color(0.78f, 0.78f, 0.78f),
            selectedColor = new Color(0.96f, 0.96f, 0.96f), disabledColor = new Color(0.78f, 0.78f, 0.78f, 0.5f), colorMultiplier = 1f, fadeDuration = 0.1f,
        };
    }

    public class Selectable : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public enum Transition { None, ColorTint, SpriteSwap, Animation }
        private bool _over, _down, _interactable = true;
        private Color _from = Color.white, _shown = Color.white;
        private float _since = 1f;
        private ColorBlock _colors = ColorBlock.Default;

        public bool interactable { get => _interactable; set { if (_interactable == value) return; _interactable = value; Turn(); } }
        public Graphic targetGraphic { get; set; }
        public Navigation navigation { get; set; }
        public ColorBlock colors { get => _colors; set { _colors = value; Turn(); } }
        public Transition transition { get; set; } = Transition.ColorTint;
        public bool IsInteractable() => _interactable;

        private Color Wanted => !_interactable ? _colors.disabledColor : _down ? _colors.pressedColor : _over ? _colors.highlightedColor : _colors.normalColor;

        private void Turn() { _from = _shown; _since = 0f; }

        internal override void DoDisable()
        {
            _over = _down = false;
            _since = _colors.fadeDuration;
            base.DoDisable();
            Show(Wanted);
        }

        internal override void DoAwake()
        {
            base.DoAwake();
            Action own = UpdateCall;
            UpdateCall = () => { Tint(); own?.Invoke(); };
        }

        private void Tint()
        {
            if (_since >= _colors.fadeDuration && _shown == Wanted)
                return;
            _since += Time.unscaledDeltaTime;
            Show(Color.Lerp(_from, Wanted, _colors.fadeDuration > 0f ? _since / _colors.fadeDuration : 1f));
        }

        private void Show(Color c)
        {
            _shown = c;
            if (transition == Transition.ColorTint && targetGraphic is Image image && image != null)
                image.Tint = c;
        }

        public virtual void OnPointerEnter(PointerEventData e) { _over = true; Turn(); }
        public virtual void OnPointerExit(PointerEventData e) { _over = false; Turn(); }
        public virtual void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left)
                return;
            _down = true;
            Turn();
            if (_interactable)
                EventSystem.current?.SetSelectedGameObject(gameObject);
        }
        public virtual void OnPointerUp(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { _down = false; Turn(); } }
    }

    public class UnityEvent
    {
        private Action _calls;
        public void AddListener(Action call) => _calls += call;
        public void RemoveListener(Action call) => _calls -= call;
        public void RemoveAllListeners() => _calls = null;
        public void Invoke() => _calls?.Invoke();
    }

    public class UnityEvent<T>
    {
        private Action<T> _calls;
        public void AddListener(Action<T> call) => _calls += call;
        public void RemoveListener(Action<T> call) => _calls -= call;
        public void RemoveAllListeners() => _calls = null;
        public void Invoke(T with) => _calls?.Invoke(with);
    }

    public sealed class Button : Selectable, IPointerClickHandler
    {
        public UnityEvent onClick { get; } = new UnityEvent();
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && interactable && isActiveAndEnabled)
                onClick.Invoke();
        }
    }
}
