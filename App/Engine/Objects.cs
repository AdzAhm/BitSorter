using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    [Flags]
    public enum HideFlags { None = 0, HideInHierarchy = 1, DontSave = 52, HideAndDontSave = 61 }

    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string text) { } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DisallowMultipleComponent : Attribute { }
    [AttributeUsage(AttributeTargets.Class)] public sealed class RequireComponent : Attribute { public readonly Type Needs; public RequireComponent(Type needs) => Needs = needs; }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DefaultExecutionOrder : Attribute { public readonly int Order; public DefaultExecutionOrder(int order) => Order = order; }
    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }
    [AttributeUsage(AttributeTargets.Method)] public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType when = RuntimeInitializeLoadType.AfterSceneLoad) { } }

    /// <summary>Anything the view makes and may destroy. A destroyed one equals null, which the view relies on.</summary>
    public class Object
    {
        private static int _ids;
        private readonly int _id = ++_ids;
        internal bool Dead;

        public virtual string name { get; set; } = "";
        public HideFlags hideFlags { get; set; }

        public static implicit operator bool(Object o) => !IsNull(o);
        public static bool operator ==(Object a, Object b) => ReferenceEquals(a, b) || (IsNull(a) && IsNull(b));
        public static bool operator !=(Object a, Object b) => !(a == b);
        private static bool IsNull(Object o) => o is null || o.Dead;
        public override bool Equals(object other) => other is Object o ? this == o : other is null && Dead;
        public override int GetHashCode() => _id;
        public int GetInstanceID() => _id;
        public override string ToString() => $"{name} ({GetType().Name})";

        /// <summary>Destroys at the end of the frame, as the view expects: what is destroyed is still there until then.</summary>
        public static void Destroy(Object o)
        {
            if (o != null)
                Engine.Doomed.Add(o);
        }

        public static void DestroyImmediate(Object o)
        {
            if (o == null)
                return;
            switch (o)
            {
                case GameObject g: g.Kill(); break;
                case Component c: c.gameObject.Remove(c); break;
                default: o.Dead = true; o.Killed(); break;
            }
        }

        internal virtual void Killed() { }

        public static void DontDestroyOnLoad(Object o)
        {
            GameObject g = o as GameObject ?? (o as Component)?.gameObject;
            if (g != null)
                g.Kept = true;
        }

        public static T FindFirstObjectByType<T>() where T : Object
        {
            foreach (GameObject root in Engine.Roots)
            {
                T found = root.activeSelf ? In<T>(root) : null;
                if (found != null)
                    return found;
            }
            return null;
        }

        private static T In<T>(GameObject g) where T : Object
        {
            foreach (Component c in g.Components)
                if (c is T found)
                    return found;
            foreach (Transform child in g.transform.Children)
            {
                T found = child.gameObject.activeSelf ? In<T>(child.gameObject) : null;
                if (found != null)
                    return found;
            }
            return null;
        }
    }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
    }

    public sealed class GameObject : Object
    {
        internal readonly List<Component> Components = new List<Component>();
        internal bool Kept;
        private bool _self = true;

        public Transform transform { get; private set; }
        public string tag { get; set; } = "Untagged";
        public int layer { get; set; }
        public GameObject gameObject => this;
        public bool activeSelf => _self;
        public bool activeInHierarchy { get; private set; } = true;

        public GameObject() : this("New Game Object") { }

        public GameObject(string name, params Type[] parts)
        {
            this.name = name;
            transform = Array.IndexOf(parts, typeof(RectTransform)) >= 0 ? new RectTransform() : new Transform();
            transform.gameObject = this;
            Components.Add(transform);
            Engine.Roots.Add(this);
            foreach (Type part in parts)
                if (part != typeof(RectTransform) && part != typeof(Transform))
                    AddComponent(part);
        }

        public void SetActive(bool active)
        {
            if (_self == active || Dead)
                return;
            _self = active;
            Refresh();
        }

        /// <summary>Works out again whether it and all under it are active, telling the components of each that changed.</summary>
        internal void Refresh()
        {
            bool now = _self && (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
            if (now == activeInHierarchy)
                return;
            activeInHierarchy = now;
            Engine.TreeVersion++;
            for (int i = 0; i < Components.Count; i++)
                if (Components[i] is Behaviour b)
                    b.Refresh();
            for (int i = 0; i < transform.Children.Count; i++)
                transform.Children[i].gameObject.Refresh();
        }

        public T AddComponent<T>() where T : Component => (T)AddComponent(typeof(T));

        /// <summary>What each kind of component needs beside it, read off it once.</summary>
        private static readonly System.Collections.Generic.Dictionary<Type, Type[]> Needed = new System.Collections.Generic.Dictionary<Type, Type[]>();

        public Component AddComponent(Type type)
        {
            if (typeof(RectTransform).IsAssignableFrom(type))
                return transform is RectTransform ? transform : BecomeRect();
            if (!Needed.TryGetValue(type, out Type[] needed))
                Needed[type] = needed = Array.ConvertAll(type.GetCustomAttributes(typeof(RequireComponent), true), needs => ((RequireComponent)needs).Needs);
            foreach (Type needs in needed)
                if (GetComponent(needs) == null)
                    AddComponent(needs);
            var made = (Component)Activator.CreateInstance(type, true);
            if (made.NeedsRect && !(transform is RectTransform))
                BecomeRect();
            made.gameObject = this;
            Components.Add(made);
            Engine.TreeVersion++;
            if (made is Behaviour b)
                b.Refresh();
            return made;
        }

        /// <summary>A plain transform made a rectangle's, where something added to it is laid out as one.</summary>
        private RectTransform BecomeRect()
        {
            var rect = new RectTransform { gameObject = this };
            rect.TakeOver(transform);
            transform.Dead = true;
            Components[0] = rect;
            transform = rect;
            return rect;
        }

        internal void Remove(Component c)
        {
            if (c.Dead)
                return;
            if (c is Behaviour b)
                b.Leave();
            c.Dead = true;
            c.Killed();
            Components.Remove(c);
            Engine.TreeVersion++;
        }

        internal void Kill()
        {
            if (Dead)
                return;
            _self = false;
            Refresh();
            KillAll();
            transform.LeaveParent();
        }

        private void KillAll()
        {
            for (int i = transform.Children.Count - 1; i >= 0; i--)
                transform.Children[i].gameObject.KillAll();
            for (int i = Components.Count - 1; i >= 0; i--)
            {
                Component c = Components[i];
                if (c is Behaviour b)
                    b.Leave();
                c.Dead = true;
                c.Killed();
            }
            Dead = true;
            Engine.TreeVersion++;
        }

        public Component GetComponent(Type type)
        {
            for (int i = 0; i < Components.Count; i++)
                if (type.IsInstanceOfType(Components[i]))
                    return Components[i];
            return null;
        }

        public T GetComponent<T>()
        {
            for (int i = 0; i < Components.Count; i++)
                if (Components[i] is T found)
                    return found;
            return default;
        }

        public bool TryGetComponent<T>(out T found)
        {
            found = GetComponent<T>();
            return found != null;
        }

        public T GetComponentInParent<T>(bool inactive = false)
        {
            for (Transform t = transform; !(t is null); t = t.parent)
            {
                if (!inactive && !t.gameObject.activeInHierarchy)
                    continue;
                T found = t.gameObject.GetComponent<T>();
                if (found != null)
                    return found;
            }
            return default;
        }

        public T GetComponentInChildren<T>(bool inactive = false)
        {
            if (inactive || activeInHierarchy)
            {
                T found = GetComponent<T>();
                if (found != null)
                    return found;
            }
            foreach (Transform child in transform.Children)
            {
                T found = child.gameObject.GetComponentInChildren<T>(inactive);
                if (found != null)
                    return found;
            }
            return default;
        }

        public T[] GetComponentsInChildren<T>(bool inactive = false)
        {
            var all = new List<T>();
            Gather(all, inactive);
            return all.ToArray();
        }

        private void Gather<T>(List<T> all, bool inactive)
        {
            if (inactive || activeInHierarchy)
                foreach (Component c in Components)
                    if (c is T found)
                        all.Add(found);
            foreach (Transform child in transform.Children)
                child.gameObject.Gather(all, inactive);
        }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
        public Transform transform => gameObject.transform;
        public override string name { get => gameObject is null ? "" : gameObject.name; set => gameObject.name = value; }
        public string tag { get => gameObject.tag; set => gameObject.tag = value; }
        internal virtual bool NeedsRect => false;

        public T GetComponent<T>() => gameObject.GetComponent<T>();
        public bool TryGetComponent<T>(out T found) => gameObject.TryGetComponent(out found);
        public T GetComponentInParent<T>(bool inactive = false) => gameObject.GetComponentInParent<T>(inactive);
        public T GetComponentInChildren<T>(bool inactive = false) => gameObject.GetComponentInChildren<T>(inactive);
        public T[] GetComponentsInChildren<T>(bool inactive = false) => gameObject.GetComponentsInChildren<T>(inactive);
    }

    public class Behaviour : Component
    {
        private bool _enabled = true;
        private bool _on, _awake;

        public bool enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value)
                    return;
                _enabled = value;
                Refresh();
            }
        }

        public bool isActiveAndEnabled => _enabled && gameObject.activeInHierarchy;

        internal virtual void DoAwake() { }
        internal virtual void DoEnable() { }
        internal virtual void DoDisable() { }
        internal virtual void DoDestroy() { }

        internal void Refresh()
        {
            if (Dead)
                return;
            if (!_awake && gameObject.activeInHierarchy)
            {
                _awake = true;
                DoAwake();
            }
            bool on = _awake && _enabled && gameObject.activeInHierarchy;
            if (on == _on)
                return;
            _on = on;
            Engine.TreeVersion++;
            if (on)
                DoEnable();
            else
                DoDisable();
        }

        internal void Leave()
        {
            if (_on)
            {
                _on = false;
                DoDisable();
            }
            if (_awake)
                DoDestroy();
            _awake = false;
        }
    }

    public class YieldInstruction { }
    public sealed class Coroutine : YieldInstruction { internal IEnumerator Steps; internal MonoBehaviour Owner; internal object Waiting; internal bool Done; internal int SteppedAt; }
    public class AsyncOperation : YieldInstruction { public bool isDone { get; internal set; } }
    public sealed class WaitForEndOfFrame : YieldInstruction { }

    /// <summary>A script of the view. Its Awake, Start, Update and the rest are found by name, as the view writes them.</summary>
    public class MonoBehaviour : Behaviour
    {
        private const BindingFlags Anywhere = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private sealed class Calls { public MethodInfo Awake, OnEnable, OnDisable, Start, Update, LateUpdate, OnDestroy; public int Order; }

        private static readonly Dictionary<Type, Calls> Known = new Dictionary<Type, Calls>();

        private Calls _calls;
        internal Action UpdateCall, LateUpdateCall;
        internal bool Started, Joined;
        internal int Order => _calls.Order;

        private static Calls Of(Type type)
        {
            if (Known.TryGetValue(type, out Calls calls))
                return calls;
            calls = new Calls
            {
                Awake = Find(type, "Awake"), OnEnable = Find(type, "OnEnable"), OnDisable = Find(type, "OnDisable"),
                Start = Find(type, "Start"), Update = Find(type, "Update"), LateUpdate = Find(type, "LateUpdate"),
                OnDestroy = Find(type, "OnDestroy"),
                Order = ((DefaultExecutionOrder)Attribute.GetCustomAttribute(type, typeof(DefaultExecutionOrder)))?.Order ?? 0,
            };
            Known[type] = calls;
            return calls;
        }

        private static MethodInfo Find(Type type, string name)
        {
            for (Type t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                MethodInfo m = t.GetMethod(name, Anywhere, null, Type.EmptyTypes, null);
                if (m != null)
                    return m;
            }
            return null;
        }

        private void Call(MethodInfo m)
        {
            if (m != null)
                Engine.Guard((Action)m.CreateDelegate(typeof(Action), this));
        }

        internal override void DoAwake()
        {
            _calls = Of(GetType());
            if (_calls.Update != null)
                UpdateCall = (Action)_calls.Update.CreateDelegate(typeof(Action), this);
            if (_calls.LateUpdate != null)
                LateUpdateCall = (Action)_calls.LateUpdate.CreateDelegate(typeof(Action), this);
            Call(_calls.Awake);
        }

        internal override void DoEnable()
        {
            if (!Started || UpdateCall != null || LateUpdateCall != null)
                Engine.Join(this);
            Call(_calls.OnEnable);
        }

        internal override void DoDisable()
        {
            Engine.Leave(this);
            Call(_calls.OnDisable);
        }

        internal override void DoDestroy() => Call(_calls.OnDestroy);

        internal void DoStart()
        {
            Started = true;
            if (_calls.Start == null)
                return;
            if (_calls.Start.ReturnType == typeof(IEnumerator))
                StartCoroutine((IEnumerator)_calls.Start.Invoke(this, null));
            else
                Call(_calls.Start);
        }

        public Coroutine StartCoroutine(IEnumerator steps)
        {
            var routine = new Coroutine { Steps = steps, Owner = this };
            Engine.Routines.Add(routine);
            Engine.Step(routine);
            return routine;
        }

        public void StopCoroutine(Coroutine routine)
        {
            if (routine != null)
                routine.Done = true;
        }

        public void StopAllCoroutines()
        {
            foreach (Coroutine r in Engine.Routines)
                if (ReferenceEquals(r.Owner, this))
                    r.Done = true;
        }
    }
}
