using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace UnityEngine
{
    /// <summary>
    /// Runs the view a frame at a time, in the order it was written for: input, the scripts' updates, their coroutines, their
    /// late updates, the shell's layout, then the drawings.
    /// </summary>
    public static class Engine
    {
        /// <summary>What draws and listens for it: the page, or nothing under a test.</summary>
        public static Host Host = new Host();

        /// <summary>Counts every change of what is in the tree or its order, so the drawing's list is made again only then.</summary>
        internal static int TreeVersion;

        internal static readonly List<GameObject> Roots = new List<GameObject>();
        internal static readonly List<Object> Doomed = new List<Object>();
        internal static readonly List<Coroutine> Routines = new List<Coroutine>();
        private static readonly List<MonoBehaviour> Live = new List<MonoBehaviour>();
        private static MonoBehaviour[] _walk = new MonoBehaviour[64];
        private static bool _sorted = true;
        internal static Action LoadNext;

        /// <summary>Told of anything the view threw: a frame goes on without the script that threw, as the view expects.</summary>
        public static event Action<Exception> Threw;

        internal static void Guard(Action call)
        {
            try
            {
                call();
            }
            catch (Exception e)
            {
                Report(e);
            }
        }

        internal static bool Guarded(Func<bool> call)
        {
            try
            {
                return call();
            }
            catch (Exception e)
            {
                Report(e);
                return false;
            }
        }

        internal static void Report(Exception e)
        {
            Debug.LogError(e.ToString());
            Threw?.Invoke(e);
        }

        internal static void Join(MonoBehaviour m)
        {
            if (Live.Contains(m))
                return;
            if (Live.Count > 0 && Live[Live.Count - 1].Order > m.Order)
                _sorted = false;
            Live.Add(m);
        }

        internal static void Leave(MonoBehaviour m) => Live.Remove(m);

        /// <summary>One frame, at <paramref name="now"/> seconds.</summary>
        public static void Frame(double now)
        {
            Time.Advance(now);
            InputState.BeginFrame();
            Canvas.FitAll();

            int count = Walk();
            for (int i = 0; i < count; i++)
                if (!_walk[i].Started && !_walk[i].Dead && _walk[i].isActiveAndEnabled)
                    _walk[i].DoStart();
            count = Walk();
            for (int i = 0; i < count; i++)
                Run(_walk[i], _walk[i].UpdateCall);

            for (int i = 0; i < Routines.Count; i++)
                if (!Routines[i].Done && Routines[i].SteppedAt < Time.frameCount)   // one begun this frame goes on in the next
                    Step(Routines[i]);
            Routines.RemoveAll(r => r.Done);

            count = Walk();
            for (int i = 0; i < count; i++)
                Run(_walk[i], _walk[i].LateUpdateCall);

            foreach (Object o in Doomed.ToArray())
                Object.DestroyImmediate(o);
            Doomed.Clear();
            if (LoadNext != null)
            {
                Action load = LoadNext;
                LoadNext = null;
                load();
            }

            Panel.UpdateAll();
            Canvas.Draw();
            InputState.EndFrame();
        }

        private static void Run(MonoBehaviour m, Action call)
        {
            if (call != null && !m.Dead && m.Started && m.isActiveAndEnabled)
            {
                try
                {
                    call();
                }
                catch (Exception e)
                {
                    Report(e);
                }
            }
        }

        private static int Walk()
        {
            if (!_sorted)
            {
                // Stable, so scripts of one order run as they were made.
                var by = new List<MonoBehaviour>(Live);
                Live.Clear();
                Live.AddRange(System.Linq.Enumerable.OrderBy(by, m => m.Order));
                _sorted = true;
            }
            if (_walk.Length < Live.Count)
                _walk = new MonoBehaviour[Live.Count * 2];
            Array.Clear(_walk, 0, _walk.Length);
            Live.CopyTo(_walk);
            return Live.Count;
        }

        internal static void Step(Coroutine routine)
        {
            if (routine.Owner.Dead || routine.Done)
            {
                routine.Done = true;
                return;
            }
            if (routine.Waiting is AsyncOperation loading && !loading.isDone)
                return;
            if (routine.Waiting is Coroutine other && !other.Done)
                return;
            routine.SteppedAt = Time.frameCount;
            try
            {
                if (!routine.Steps.MoveNext())
                {
                    routine.Done = true;
                    return;
                }
                object next = routine.Steps.Current;
                if (next is IEnumerator inner)
                {
                    var started = new Coroutine { Steps = inner, Owner = routine.Owner };
                    Routines.Add(started);
                    Step(started);
                    next = started;
                }
                routine.Waiting = next;
            }
            catch (Exception e)
            {
                routine.Done = true;
                Report(e);
            }
        }

        /// <summary>Takes down everything but what asked to be kept, for the scene to be made again.</summary>
        internal static void Clear()
        {
            foreach (GameObject root in Roots.ToArray())
                if (!root.Kept)
                    root.Kill();
        }
    }

    /// <summary>What the engine asks of where it runs. This one does nothing, which is what a test wants.</summary>
    public class Host
    {
        public virtual void Log(int level, string text) => Console.WriteLine(text);
        public virtual void OpenUrl(string url) { }

        /// <summary>The shell's elements' changes, as <see cref="Panel"/> writes them.</summary>
        public virtual void Shell(string changes) { }

        /// <summary>Where the elements in <paramref name="ids"/> are: left, top, width and height each, in the panel's units.</summary>
        public virtual void Measure(int[] ids, double[] places) { }

        /// <summary>How far a field's words are scrolled along, in the panel's units.</summary>
        public virtual float FieldScroll(int id) => 0f;

        /// <summary>The element at a point of the window, in pixels from its top left; 0 for none.</summary>
        public virtual int Pick(float x, float y) => 0;

        /// <summary>A drawing's triangles: three floats a point, four bytes a colour, and two floats a corner of its texture or none.</summary>
        public virtual void Mesh(int id, ReadOnlySpan<byte> points, ReadOnlySpan<byte> colours, ReadOnlySpan<byte> corners, ReadOnlySpan<int> triangles) { }

        /// <summary>A text's letters, <see cref="TMPro.TMP_Text.LetterStride"/> numbers each.</summary>
        public virtual void Text(int id, ReadOnlySpan<int> letters) { }
        public virtual void Texture(int id, int width, int height, ReadOnlySpan<byte> pixels) { }
        public virtual void Drop(int id) { }

        /// <summary>One frame of the drawings: <see cref="Canvas.Stride"/> numbers an item.</summary>
        public virtual void Draw(ReadOnlySpan<float> items, int count) { }

        /// <summary>The same drawn as a picture, four bytes a pixel, its first row at the foot; null where nothing can draw one.</summary>
        public virtual byte[] Picture(ReadOnlySpan<float> items, int count, int width, int height, Color32 ground) => null;
        public virtual void Copy(string text) { }
    }
}
