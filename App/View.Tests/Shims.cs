using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using TMPro;

namespace UnityEngine
{
    public enum FindObjectsInactive { Exclude, Include }
    public enum FindObjectsSortMode { None, InstanceID }
    public enum SendMessageOptions { RequireReceiver, DontRequireReceiver }

    /// <summary>What the tests ask of the engine and the view never does, so it stands here and not in the engine.</summary>
    public static class Shims
    {
        private static IEnumerable<GameObject> All(bool hidden)
        {
            var waiting = new Stack<GameObject>(Enumerable.Reverse(Engine.Roots));
            while (waiting.Count > 0)
            {
                GameObject g = waiting.Pop();
                if (g.Dead || !hidden && !g.activeSelf)
                    continue;
                yield return g;
                foreach (Transform child in Enumerable.Reverse(g.transform.Children.ToArray()))
                    waiting.Push(child.gameObject);
            }
        }

        extension(Object)
        {
            public static T[] FindObjectsByType<T>(FindObjectsInactive which, FindObjectsSortMode sort) where T : Object =>
                All(which == FindObjectsInactive.Include).SelectMany(g => g.Components).OfType<T>().ToArray();
            public static T[] FindObjectsByType<T>(FindObjectsSortMode sort) where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, sort);
            public static Object[] FindObjectsByType(Type type, FindObjectsSortMode sort) =>
                All(false).SelectMany(g => g.Components).Where(type.IsInstanceOfType).ToArray<Object>();
        }

        extension(GameObject)
        {
            public static GameObject Find(string name) => All(false).FirstOrDefault(g => g.name == name);
        }

        extension(Component c)
        {
            public void SendMessage(string method, object with, SendMessageOptions options = SendMessageOptions.RequireReceiver)
            {
                foreach (Component each in c.gameObject.Components.ToArray())
                    each.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(each, new[] { with });
            }
        }

        extension(Transform t)
        {
            public Transform Find(string name) => t.Children.FirstOrDefault(c => c.gameObject.name == name);
        }

        extension(Vector3)
        {
            public static float Distance(Vector3 a, Vector3 b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));
        }

        extension(Vector2)
        {
            public static Vector2 LerpUnclamped(Vector2 a, Vector2 b, float t) => a + (b - a) * t;
        }

        extension(Application)
        {
            public static string temporaryCachePath => Application.persistentDataPath;
        }

        extension(Debug)
        {
            public static void Assert(bool so, string otherwise) => NUnit.Framework.Assert.IsTrue(so, otherwise);
        }

        extension(Texture2D t)
        {
            public Color32[] GetPixels32()
            {
                var from = (byte[])Pixels.GetValue(t);
                var to = new Color32[from.Length / 4];
                for (int i = 0; i < to.Length; i++)
                    to[i] = new Color32(from[i * 4], from[i * 4 + 1], from[i * 4 + 2], from[i * 4 + 3]);
                return to;
            }

            public Color[] GetPixels() => t.GetPixels32().Select(p => (Color)p).ToArray();
            public Color GetPixel(int x, int y) => t.GetPixels32()[y * t.width + x];
        }

        private static readonly FieldInfo Pixels = typeof(Texture2D).GetField("_pixels", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>A PNG as this engine writes one: three bytes a pixel, no row filtered; its rows from the foot up, as a texture's are.</summary>
        internal static Texture2D Read(byte[] png)
        {
            int Number(int at) => png[at] << 24 | png[at + 1] << 16 | png[at + 2] << 8 | png[at + 3];
            int width = Number(16), height = Number(20);
            NUnit.Framework.Assert.AreEqual(2, png[25], "a colour type this does not read");
            using var packed = new MemoryStream();
            for (int at = 8; at < png.Length; at += Number(at) + 12)
                if (png[at + 4] == 'I' && png[at + 5] == 'D')
                    packed.Write(png, at + 8, Number(at));
            packed.Position = 0;
            using var rows = new ZLibStream(packed, CompressionMode.Decompress);
            var read = new Texture2D(width, height);
            var pixels = new Color32[width * height];
            var row = new byte[1 + width * 3];
            for (int y = height - 1; y >= 0; y--)
            {
                rows.ReadExactly(row);
                NUnit.Framework.Assert.AreEqual(0, row[0], "a row filter this does not read");
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = new Color32(row[1 + x * 3], row[2 + x * 3], row[3 + x * 3], 255);
            }
            read.SetPixels32(pixels);
            return read;
        }

        extension(IResolvedStyle s)
        {
            private Style Own => ((VisualElement)s).style;
            public Color color => s.Own.color.value;
            public Color backgroundColor => s.Own.backgroundColor.value;
            public Color borderLeftColor => s.Own.borderLeftColor.value;
            public Color borderTopColor => s.Own.borderTopColor.value;
            public float opacity => s.Own.opacity.value;
            public float fontSize => s.Own.fontSize.value.value;
            public float paddingLeft => s.Own.paddingLeft.value.value;
            public float paddingRight => s.Own.paddingRight.value.value;
            public float borderLeftWidth => s.Own.borderLeftWidth.value;
            public float borderRightWidth => s.Own.borderRightWidth.value;
        }

        extension(TextMeshProUGUI t)
        {
            public string GetParsedText() => new string(t.textInfo.characterInfo.Take(t.textInfo.characterCount).Select(c => c.character).ToArray());
        }

        extension(TMP_LineInfo l)
        {
            public int lastCharacterIndex => l.firstCharacterIndex + l.characterCount - 1;
        }

        extension(UnityEngine.TextCore.Text.FontAsset f)
        {
            public bool HasCharacter(char c, bool fallbacks, bool add) => f.HasCharacter(c);
        }

        extension(Keyboard k)
        {
            public KeyControl aKey => k[Key.A];
            public KeyControl cKey => k[Key.C];
            public KeyControl eKey => k[Key.E];
            public KeyControl fKey => k[Key.F];
            public KeyControl gKey => k[Key.G];
            public KeyControl hKey => k[Key.H];
            public KeyControl kKey => k[Key.K];
            public KeyControl lKey => k[Key.L];
            public KeyControl rKey => k[Key.R];
            public KeyControl uKey => k[Key.U];
            public KeyControl vKey => k[Key.V];
            public KeyControl wKey => k[Key.W];
            public KeyControl xKey => k[Key.X];
            public KeyControl commaKey => k[Key.Comma];
            public KeyControl periodKey => k[Key.Period];
            public KeyControl equalsKey => k[Key.Equals];
            public KeyControl minusKey => k[Key.Minus];
            public KeyControl deleteKey => k[Key.Delete];
            public KeyControl upArrowKey => k[Key.UpArrow];
            public KeyControl downArrowKey => k[Key.DownArrow];
            public KeyControl leftArrowKey => k[Key.LeftArrow];
            public KeyControl rightArrowKey => k[Key.RightArrow];
            public KeyControl leftAltKey => k[Key.LeftAlt];
            public KeyControl leftCtrlKey => k[Key.LeftCtrl];
            public KeyControl leftShiftKey => k[Key.LeftShift];
        }
    }
}
