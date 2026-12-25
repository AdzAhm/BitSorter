using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace UnityEngine
{
    public static class Debug
    {
        public static void Log(object message) => Engine.Host.Log(0, message?.ToString());
        public static void LogWarning(object message) => Engine.Host.Log(1, message?.ToString());
        public static void LogError(object message) => Engine.Host.Log(2, message?.ToString());
        public static void LogError(object message, Object about) => LogError(message);
        public static void LogWarning(object message, Object about) => LogWarning(message);
        public static void LogException(Exception e) => LogError(e);
    }

    public static class Time
    {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static double _last = double.NaN;

        public static int frameCount { get; private set; }
        public static float deltaTime { get; private set; }
        public static float unscaledDeltaTime { get; private set; }
        public static double timeAsDouble { get; private set; }
        public static double unscaledTimeAsDouble { get; private set; }
        public static float time => (float)timeAsDouble;
        public static float unscaledTime => (float)unscaledTimeAsDouble;
        public static double realtimeSinceStartupAsDouble => Clock.Elapsed.TotalSeconds;
        public static float realtimeSinceStartup => (float)realtimeSinceStartupAsDouble;

        /// <summary>The longest step the view's own time takes in a frame: a page left and come back to goes on from where it was.</summary>
        private const double Longest = 1.0 / 3.0;

        internal static void Advance(double now)
        {
            double step = double.IsNaN(_last) ? 0.0 : Math.Max(0.0, now - _last);
            _last = now;
            frameCount++;
            unscaledDeltaTime = (float)step;
            unscaledTimeAsDouble += step;
            step = EventSystems.InputState.Held(Math.Min(step, Longest));
            deltaTime = (float)step;
            timeAsDouble += step;
        }
    }

    public struct DisplayInfo { public int width, height; public string name; }

    public static class Screen
    {
        /// <summary>The window's drawing, in the display's own pixels.</summary>
        public static int width { get; internal set; } = 1920;
        public static int height { get; internal set; } = 1080;
        public static bool fullScreen { get; set; }
        public static FullScreenMode fullScreenMode { get; set; }
        public static DisplayInfo mainWindowDisplayInfo => new DisplayInfo { width = width, height = height };
        public static Resolution currentResolution => new Resolution { width = width, height = height };
        public static void SetResolution(int w, int h, bool full) { }
        public static void SetResolution(int w, int h, FullScreenMode mode) { }

        /// <param name="density">How many of the screen's pixels are one of the page's: 2 on a sharp screen.</param>
        public static void Set(int w, int h, float density = 1f)
        {
            if (w == width && h == height && density == _density)
                return;
            _density = density;
            width = Math.Max(1, w);
            height = Math.Max(1, h);
            Canvas.Resized();
        }

        private static float _density = 1f;

        /// <summary>
        /// How many of the page's pixels a unit is at the least, so the smallest words, 12 units, read on a laptop; and the
        /// window the workbench needs in units, which it is made smaller for again.
        /// </summary>
        private const float LeastScale = 0.9f, LeastWidth = 1520f, LeastHeight = 680f;

        /// <summary>
        /// How many pixels a unit of the interface is: the window against 1920 by 1080, halfway between its width and its
        /// height, as Unity's version has it, and in a window that makes words too small to read, more.
        /// </summary>
        public static float UnitScale
        {
            get
            {
                float unity = MathF.Pow(2f, (MathF.Log2(width / 1920f) + MathF.Log2(height / 1080f)) * 0.5f);
                return MathF.Max(unity, MathF.Min(LeastScale * _density, MathF.Min(width / LeastWidth, height / LeastHeight)));
            }
        }

        /// <summary>How many of the page's own pixels a unit is, however sharp the screen: what says whether words can be read.</summary>
        public static float PagePixelsPerUnit => UnitScale / _density;
    }

    public enum FullScreenMode { ExclusiveFullScreen, FullScreenWindow, MaximizedWindow, Windowed }
    public struct Resolution { public int width, height; }
    public enum RuntimePlatform { OSXEditor = 0, OSXPlayer = 1, WindowsPlayer = 2, WindowsEditor = 7, LinuxPlayer = 13, WebGLPlayer = 17 }

    public static class Application
    {
        public static string persistentDataPath { get; set; } = Path.Combine(Path.GetTempPath(), "BitSorter");
        public static string version { get; set; } = "0";
        public static bool isMobilePlatform { get; set; }
        public static RuntimePlatform platform { get; set; } = RuntimePlatform.WebGLPlayer;
        public static bool isEditor => false;
        public static bool isPlaying => true;
        public static int targetFrameRate { get; set; } = -1;
        public static event Action quitting;
        public static void Quit() => quitting?.Invoke();
        public static void OpenURL(string url) => Engine.Host.OpenUrl(url);
    }

    public static class QualitySettings { public static int vSyncCount { get; set; } = 1; }
    public static class WebGLInput { public static bool captureAllKeyboardInput { get; set; } = true; }

    /// <summary>The settings, in a file beside the save.</summary>
    public static class PlayerPrefs
    {
        private static Dictionary<string, int> _values;
        private static string Where => Path.Combine(Application.persistentDataPath, "settings.txt");
        public static event Action Saved;

        private static Dictionary<string, int> Values
        {
            get
            {
                if (_values != null)
                    return _values;
                _values = new Dictionary<string, int>();
                if (File.Exists(Where))
                    foreach (string line in File.ReadAllLines(Where))
                    {
                        int cut = line.LastIndexOf('=');
                        if (cut > 0 && int.TryParse(line.Substring(cut + 1), out int value))
                            _values[line.Substring(0, cut)] = value;
                    }
                return _values;
            }
        }

        public static int GetInt(string key, int otherwise = 0) => Values.TryGetValue(key, out int value) ? value : otherwise;
        public static void SetInt(string key, int value) => Values[key] = value;
        public static bool HasKey(string key) => Values.ContainsKey(key);
        public static void DeleteKey(string key) => Values.Remove(key);

        public static void Save()
        {
            Directory.CreateDirectory(Application.persistentDataPath);
            var lines = new List<string>();
            foreach (KeyValuePair<string, int> pair in Values)
                lines.Add(pair.Key + "=" + pair.Value);
            File.WriteAllLines(Where, lines);
            Saved?.Invoke();
        }
    }

    public class TextAsset : Object
    {
        public string text { get; }
        public TextAsset(string text) => this.text = text;
    }

    public static class Resources
    {
        /// <summary>The files the app carries, by their path under Resources without an ending; put in before the scene is made.</summary>
        public static readonly SortedDictionary<string, string> Texts = new SortedDictionary<string, string>(StringComparer.Ordinal);

        public static T[] LoadAll<T>(string folder) where T : Object
        {
            var found = new List<T>();
            foreach (KeyValuePair<string, string> each in Texts)
                if (each.Key.StartsWith(folder + "/", StringComparison.Ordinal) && new TextAsset(each.Value) { name = Path.GetFileName(each.Key) } is T asset)
                    found.Add(asset);
            return found.ToArray();
        }

        public static T[] FindObjectsOfTypeAll<T>() where T : Object => Array.Empty<T>();
    }

    /// <summary>The camera the scene has for its ground colour; the drawings are on the screen's canvas and need none.</summary>
    public sealed class Camera : Behaviour
    {
        public static Camera main => Object.FindFirstObjectByType<Camera>();
        public bool orthographic { get; set; }
        public float orthographicSize { get; set; }
        public CameraClearFlags clearFlags { get; set; }
        public Color backgroundColor { get; set; }
        public float nearClipPlane { get; set; }
        public float farClipPlane { get; set; }
        public bool allowHDR { get; set; }
        public int cullingMask { get; set; }
        public RenderTexture targetTexture { get; set; }
        public void Render()
        {
            if (targetTexture != null)
                targetTexture.Pixels = Canvas.Picture(this, targetTexture.width, targetTexture.height);
        }
    }

    public enum CameraClearFlags { Skybox = 1, SolidColor = 2, Depth = 3, Nothing = 4 }
}

namespace UnityEngine.Rendering
{
    public static class OnDemandRendering
    {
        public static int renderFrameInterval { get; set; } = 1;
        public static bool willCurrentFrameRender => true;
    }

    public class RenderPipeline
    {
        public class StandardRequest { public RenderTexture destination; }
        public static bool SupportsRenderRequest<T>(Camera camera, T request) => false;   // the camera draws it itself
        public static void SubmitRenderRequest<T>(Camera camera, T request) { }
    }
}

namespace UnityEngine.SceneManagement
{
    public enum LoadSceneMode { Single, Additive }
    public struct Scene { public string name; }

    public static class SceneManager
    {
        /// <summary>What makes the scene: the app's own, called as it starts and again for a change of style.</summary>
        public static Action Build;

        public static Scene GetActiveScene() => new Scene { name = "BitSorter" };
        public static void LoadScene(string name, LoadSceneMode mode = LoadSceneMode.Single) => LoadSceneAsync(name, mode);

        public static AsyncOperation LoadSceneAsync(string name, LoadSceneMode mode = LoadSceneMode.Single)
        {
            var loading = new AsyncOperation();
            Engine.LoadNext = () =>
            {
                Engine.Clear();
                Build?.Invoke();
                loading.isDone = true;
            };
            return loading;
        }
    }
}

namespace UnityEngine
{
    /// <summary>A screen the window may be on. The page asks for no fullscreen of its own, so nothing here is used for one.</summary>
    public sealed class Display
    {
        public static readonly Display main = new Display();
        public int systemWidth => Screen.width;
        public int systemHeight => Screen.height;
    }
}
