using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using BitSorter.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

[assembly: SupportedOSPlatform("browser")]

namespace BitSorter.Browser
{
    /// <summary>
    /// The app's own files, kept in memory while it runs and by the page between runs. Only a file that changed is sent, so a
    /// setting written here never puts an older save back over one another tab wrote.
    /// </summary>
    internal static class Files
    {
        private const string Folder = "/bitsorter";
        private static readonly Dictionary<string, string> Sent = new Dictionary<string, string>();

        internal static void Put(string name, string text)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, Path.GetFileName(name)), text);
            Sent[Path.GetFileName(name)] = text;
        }

        internal static void Open()
        {
            Directory.CreateDirectory(Folder);
            Application.persistentDataPath = Folder;
            PlayerPrefs.Saved += Send;
        }

        internal static void Send()
        {
            var here = new HashSet<string>();
            foreach (string path in Directory.GetFiles(Folder))
            {
                string name = Path.GetFileName(path), text = File.ReadAllText(path);
                here.Add(name);
                if (Sent.TryGetValue(name, out string was) && was == text)
                    continue;
                Sent[name] = text;
                Page.Keep(name, text);
            }
            foreach (string name in new List<string>(Sent.Keys))
                if (!here.Contains(name))
                {
                    Sent.Remove(name);
                    Page.Keep(name, null);
                }
        }
    }

    /// <summary>What the page calls.</summary>
    public static partial class App
    {
        public static void Main() { }

        [JSExport] internal static void PutFile(string name, string text) => Files.Put(name, text);

        [JSExport]
        internal static string Start(int width, int height, double density, byte[] regular, byte[] bold, byte[] mono)
        {
            Engine.Host = new PageHost();
            PageCalls.Page = new Functions();
            Files.Open();
            Assembly here = typeof(App).Assembly;
            foreach (var each in here.GetCustomAttributes<AssemblyMetadataAttribute>())
                if (each.Key == "BitSorterVersion")
                    Application.version = each.Value;
            foreach (string name in here.GetManifestResourceNames())
                if (name.StartsWith("Exercises/", StringComparison.Ordinal))
                    using (var reader = new StreamReader(here.GetManifestResourceStream(name)))
                        Resources.Texts[name] = reader.ReadToEnd();
            AppScene.Regular = new Font("IBMPlexSans-Regular", regular);
            AppScene.Bold = new Font("IBMPlexSans-Bold", bold);
            AppScene.Mono = new Font("IBMPlexMono-Regular", mono);
            UnityEngine.Screen.Set(width, height, (float)density);
            AppScene.Start();
            return AppScene.Regular.Number + "," + AppScene.Bold.Number + "," + AppScene.Mono.Number;
        }

        [JSExport]
        internal static void Resize(int width, int height, double density) => UnityEngine.Screen.Set(width, height, (float)density);

        /// <summary>How many of the screen's pixels a unit of the interface is, for the page's own words.</summary>
        [JSExport]
        internal static double Unit() => UnityEngine.Screen.UnitScale;

        [JSExport]
        internal static void Frame(double seconds) => Engine.Frame(seconds);

        [JSExport] internal static bool TakesKeys() => WebGLInput.captureAllKeyboardInput;
        [JSExport] internal static void Moved(double x, double y, int modifiers) => InputState.Moved((float)x, (float)y, modifiers);
        [JSExport] internal static void Pressed(double x, double y, int button, int clicks, int modifiers) => InputState.Pressed((float)x, (float)y, button, clicks, modifiers);
        [JSExport] internal static void Released(double x, double y, int button, int modifiers) => InputState.Released((float)x, (float)y, button, modifiers);
        [JSExport] internal static void Wheeled(double x, double y, double across, double up, int modifiers) => InputState.Wheeled((float)x, (float)y, (float)across, (float)up, modifiers);
        [JSExport] internal static void Lost() => InputState.Lost();
        [JSExport] internal static void Cancelled() => InputState.Cancelled();
        [JSExport] internal static void Typed(int id, string text, int anchor, int focus, bool changed) => Panel.Typed(id, text, anchor, focus, changed);

        [JSExport]
        internal static void KeyPressed(string code, bool down, int modifiers)
        {
            if (Enum.TryParse(code, out Key key))
                InputState.KeyPressed(key, down, modifiers);
        }
    }
}
