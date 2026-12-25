using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    /// <summary>A turn in the plane: nothing here is drawn in depth.</summary>
    public struct Quaternion
    {
        internal float Degrees;
        public static Quaternion identity => default;
        public static Quaternion Euler(float x, float y, float z) => new Quaternion { Degrees = z };
    }

    /// <summary>A move, a turn and a scale in the plane: x' = A x + C y + E, y' = B x + D y + F.</summary>
    public struct Placing
    {
        public float A, B, C, D, E, F;
        public static readonly Placing Identity = new Placing { A = 1f, D = 1f };
        public Vector2 Apply(Vector2 p) => new Vector2(A * p.x + C * p.y + E, B * p.x + D * p.y + F);

        public Vector2 Undo(Vector2 p)
        {
            float det = A * D - B * C;
            if (det == 0f)
                return Vector2.zero;
            float x = p.x - E, y = p.y - F;
            return new Vector2((D * x - C * y) / det, (A * y - B * x) / det);
        }

        /// <summary>This one after <paramref name="inner"/>.</summary>
        public Placing Around(in Placing inner) => new Placing
        {
            A = A * inner.A + C * inner.B, B = B * inner.A + D * inner.B,
            C = A * inner.C + C * inner.D, D = B * inner.C + D * inner.D,
            E = A * inner.E + C * inner.F + E, F = B * inner.E + D * inner.F + F,
        };
    }

    public class Transform : Component, IEnumerable
    {
        internal readonly List<Transform> Children = new List<Transform>();
        private Transform _parent;
        private Vector3 _position, _scale = Vector3.one;
        private Quaternion _turn;

        /// <summary>Counts every move of anything, so a place worked out stands until something moves.</summary>
        internal static int Moves = 1;
        private int _placedAt;
        private Placing _placed;

        public Transform parent { get => _parent; set => SetParent(value, true); }
        public int childCount => Children.Count;
        public Transform GetChild(int i) => Children[i];
        public IEnumerator GetEnumerator() => Children.GetEnumerator();

        public virtual Vector3 localPosition { get => _position; set { _position = value; Moves++; } }
        public Vector3 localScale { get => _scale; set { if (_scale.x == value.x && _scale.y == value.y) return; _scale = value; Moves++; } }
        public Quaternion localRotation { get => _turn; set { _turn = value; Moves++; } }

        public Vector3 position
        {
            get { Placing p = Placed; return new Vector3(p.E, p.F, 0f); }
            set => localPosition = _parent is null ? value : (Vector3)_parent.Placed.Undo(value);
        }

        public Vector3 lossyScale
        {
            get
            {
                Vector3 s = _scale;
                for (Transform t = _parent; !(t is null); t = t._parent)
                    s = new Vector3(s.x * t._scale.x, s.y * t._scale.y, s.z * t._scale.z);
                return s;
            }
        }

        /// <summary>From its own units to the world's, which on the screen's canvas are pixels, y up.</summary>
        internal Placing Placed
        {
            get
            {
                if (_placedAt == Moves)
                    return _placed;
                Vector3 at = localPosition;
                float c = 1f, s = 0f;
                if (_turn.Degrees != 0f)
                {
                    c = MathF.Cos(_turn.Degrees * Mathf.Deg2Rad);
                    s = MathF.Sin(_turn.Degrees * Mathf.Deg2Rad);
                }
                var own = new Placing { A = c * _scale.x, B = s * _scale.x, C = -s * _scale.y, D = c * _scale.y, E = at.x, F = at.y };
                _placed = _parent is null ? own : _parent.Placed.Around(own);
                _placedAt = Moves;
                return _placed;
            }
        }

        public Vector3 TransformPoint(Vector3 p) => Placed.Apply(p);
        public Vector3 InverseTransformPoint(Vector3 p) => Placed.Undo(p);

        public void SetParent(Transform to, bool worldPositionStays = true)
        {
            if (ReferenceEquals(to, _parent))
                return;
            Vector3 was = worldPositionStays ? position : default;
            LeaveParent();
            _parent = to;
            if (to is null)
                Engine.Roots.Add(gameObject);
            else
                to.Children.Add(this);
            Moves++;
            Engine.TreeVersion++;
            if (worldPositionStays && !(this is RectTransform))
                position = was;
            gameObject.Refresh();
        }

        internal void LeaveParent()
        {
            if (_parent is null)
                Engine.Roots.Remove(gameObject);
            else
                _parent.Children.Remove(this);
            _parent = null;
        }

        /// <summary>Takes the place of a plain transform, with its parent and children.</summary>
        internal void TakeOver(Transform old)
        {
            _parent = old._parent;
            if (!(_parent is null))
                _parent.Children[_parent.Children.IndexOf(old)] = this;
            foreach (Transform child in old.Children)
            {
                child._parent = this;
                Children.Add(child);
            }
            _scale = old._scale;
            Moves++;
            Engine.TreeVersion++;
        }

        public int GetSiblingIndex() => _parent is null ? Engine.Roots.IndexOf(gameObject) : _parent.Children.IndexOf(this);

        public void SetSiblingIndex(int index)
        {
            if (_parent is null)
                return;
            List<Transform> all = _parent.Children;
            index = Mathf.Clamp(index, 0, all.Count - 1);
            if (ReferenceEquals(all[index], this))
                return;
            all.Remove(this);
            all.Insert(index, this);
            Engine.TreeVersion++;
        }

        public void SetAsLastSibling() => SetSiblingIndex(int.MaxValue);
        public void SetAsFirstSibling() => SetSiblingIndex(0);

        public bool IsChildOf(Transform other)
        {
            for (Transform t = this; !(t is null); t = t._parent)
                if (ReferenceEquals(t, other))
                    return true;
            return false;
        }
    }

    /// <summary>
    /// A rectangle placed by anchors in its parent's: its corners follow the parent's by the shares the anchors give, and it is
    /// that much larger or smaller as <see cref="sizeDelta"/> says.
    /// </summary>
    public sealed class RectTransform : Transform
    {
        private Vector2 _min = new Vector2(0.5f, 0.5f), _max = new Vector2(0.5f, 0.5f), _pivot = new Vector2(0.5f, 0.5f);
        private Vector2 _at, _size = new Vector2(100f, 100f);
        private int _laidAt;
        private Rect _rect;
        private Vector2 _corner;

        /// <summary>Set by a canvas on its own rectangle, which nothing else lays out.</summary>
        internal Vector2? Screen;

        public Vector2 anchorMin { get => _min; set => Put(ref _min, value); }
        public Vector2 anchorMax { get => _max; set => Put(ref _max, value); }
        public Vector2 pivot { get => _pivot; set => Put(ref _pivot, value); }
        public Vector2 anchoredPosition { get => _at; set => Put(ref _at, value); }
        public Vector2 sizeDelta { get => _size; set => Put(ref _size, value); }

        private static void Put(ref Vector2 field, Vector2 value)
        {
            if (field.x == value.x && field.y == value.y)
                return;
            field = value;
            Moves++;
        }

        public Vector2 offsetMin
        {
            get => _at - _size * _pivot;
            set
            {
                Vector2 by = value - offsetMin;
                sizeDelta = _size - by;
                anchoredPosition = _at + by * (Vector2.one - _pivot);
            }
        }

        public Vector2 offsetMax
        {
            get => _at + _size * (Vector2.one - _pivot);
            set
            {
                Vector2 by = value - offsetMax;
                sizeDelta = _size + by;
                anchoredPosition = _at + by * _pivot;
            }
        }

        private void Lay()
        {
            if (_laidAt == Moves)
                return;
            _laidAt = Moves;
            if (Screen is Vector2 screen)
            {
                _rect = new Rect(-screen * _pivot, screen);
                return;
            }
            Rect outer = parent is RectTransform p ? p.rect : default;
            Vector2 size = (_max - _min) * outer.size + _size;
            _rect = new Rect(-size.x * _pivot.x, -size.y * _pivot.y, size.x, size.y);
            _corner = outer.position + outer.size * (_min + (_max - _min) * _pivot) + _at;
        }

        /// <summary>Its rectangle in its own units, its pivot at nought.</summary>
        public Rect rect { get { Lay(); return _rect; } }

        public override Vector3 localPosition
        {
            get { if (Screen != null) return base.localPosition; Lay(); return _corner; }
            set
            {
                if (Screen != null) { base.localPosition = value; return; }
                Lay();
                anchoredPosition = _at + ((Vector2)value - _corner);
            }
        }

        /// <summary>Its corners in the world: lower left, upper left, upper right, lower right.</summary>
        public void GetWorldCorners(Vector3[] corners)
        {
            Rect r = rect;
            Placing p = Placed;
            corners[0] = p.Apply(new Vector2(r.xMin, r.yMin));
            corners[1] = p.Apply(new Vector2(r.xMin, r.yMax));
            corners[2] = p.Apply(new Vector2(r.xMax, r.yMax));
            corners[3] = p.Apply(new Vector2(r.xMax, r.yMin));
        }
    }

    public static class RectTransformUtility
    {
        public static bool ScreenPointToLocalPointInRectangle(RectTransform rect, Vector2 point, Camera camera, out Vector2 local)
        {
            local = rect.Placed.Undo(point);
            return true;
        }

        public static bool RectangleContainsScreenPoint(RectTransform rect, Vector2 point, Camera camera = null) =>
            rect.rect.Contains(rect.Placed.Undo(point));

        public static Vector2 WorldToScreenPoint(Camera camera, Vector3 world) => world;
    }
}
