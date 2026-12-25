using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BitSorter.View
{
    /// <summary>
    /// The scene as <c>HalfAdderDemoSceneBuilder</c> makes it for Unity, made here as the app starts and again whenever a new
    /// style is chosen. What it adds has to stay what that builder adds.
    /// </summary>
    public static class AppScene
    {
        public static Font Regular, Bold, Mono;

        /// <summary>The exercises and the version, from the program that carries them (Carried.props).</summary>
        public static void Carry(Assembly from)
        {
            foreach (var each in from.GetCustomAttributes<AssemblyMetadataAttribute>())
                if (each.Key == "BitSorterVersion")
                    Application.version = each.Value;
            foreach (string name in from.GetManifestResourceNames())
                if (name.StartsWith("Exercises/", StringComparison.Ordinal))
                    using (var reader = new System.IO.StreamReader(from.GetManifestResourceStream(name)))
                        Resources.Texts[name] = reader.ReadToEnd();
        }

        /// <summary>Everything the app needs before its first frame. The faces and Resources' files are in place by now.</summary>
        public static void Start()
        {
            TMPro.TMP_Settings.Use(Regular, Bold);
            // What Unity calls before the first scene, the look and the frame rate among it.
            foreach (Type type in typeof(AppScene).Assembly.GetTypes())
                foreach (MethodInfo hook in type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    if (hook.IsDefined(typeof(RuntimeInitializeOnLoadMethodAttribute)))
                        hook.Invoke(null, null);
            SceneManager.Build = Make;
            Make();
        }

        private static void Make()
        {
            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5.5f;
            camera.backgroundColor = Palette.Current.Ground;

            var ui = new GameObject("Game UI");
            var canvas = ui.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = ui.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = UiTheme.ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            ui.AddComponent<GraphicRaycaster>();

            var events = new GameObject("Event System");
            events.AddComponent<EventSystem>();
            events.AddComponent<InputSystemUIInputModule>();

            // Off until every reference is in, as a scene's objects wake only once it is loaded.
            var host = new GameObject("Simulation");
            host.SetActive(false);
            var progress = host.AddComponent<ProgressTracker>();
            var settings = host.AddComponent<SettingsPanel>();
            var workbench = host.AddComponent<WorkbenchPanel>();
            var fonts = host.AddComponent<ShellFonts>();
            var credits = host.AddComponent<CreditsPanel>();
            var counter = host.AddComponent<FrameRateCounter>();
            Set(fonts, "_regular", Regular);
            Set(fonts, "_bold", Bold);
            Set(fonts, "_mono", Mono);
            Set(settings, "_progress", progress);
            Set(settings, "_credits", credits);
            Set(settings, "_workbench", workbench);
            Set(workbench, "_canvas", canvas);
            Set(credits, "_settings", settings);
            Set(credits, "_workbench", workbench);
            Set(counter, "_canvas", canvas);
            host.SetActive(true);
        }

        private static void Set(object on, string field, object value)
        {
            FieldInfo found = on.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            if (found == null)
                throw new MissingFieldException(on.GetType().Name, field);
            found.SetValue(on, value);
        }
    }
}
