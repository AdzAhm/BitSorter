using System;
using System.IO;
using BitSorter.View;
using UnityEngine;

class Quiet : Host
{
    public int Draws, Meshes, Texts, Shells; public long ShellChars;
    public override void Log(int level, string text) { if (level > 0) Console.WriteLine($"[{level}] {text}"); }
    public override void Shell(string c) { Shells++; ShellChars += c.Length; if (Environment.GetEnvironmentVariable("SHOW") != null) Console.WriteLine(c.Replace('\u001e', '\n').Replace('\u001f', '|')); }
}

static class Smoke
{
    static void Main(string[] args)
    {
        string assets = args[0];
        Font F(string p) => new Font(Path.GetFileNameWithoutExtension(p), File.ReadAllBytes(Path.Combine(assets, "Fonts", p)));
        AppScene.Regular = F("IBMPlexSans/IBMPlexSans-Regular.ttf"); AppScene.Bold = F("IBMPlexSans/IBMPlexSans-Bold.ttf"); AppScene.Mono = F("IBMPlexMono/IBMPlexMono-Regular.ttf");
        foreach (string f in Directory.GetFiles(Path.Combine(assets, "Resources/Exercises"), "*.json"))
            Resources.Texts["Exercises/" + Path.GetFileNameWithoutExtension(f)] = File.ReadAllText(f);
        Application.persistentDataPath = Directory.CreateTempSubdirectory("bitsorter").FullName;
        var host = new Quiet(); Engine.Host = host;
        int threw = 0; Engine.Threw += e => threw++;
        Screen.Set(1920, 1080);
        AppScene.Start();
        var w = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 120; i++) { Engine.Frame(i / 60.0); if (i == 0) Console.WriteLine($"first frame {w.ElapsedMilliseconds} ms"); }
        // A slow frame: what the student did in it is read a press at a time, each where it was made.
        double t = 2;
        string Seen()
        {
            Engine.Frame(t += 1 / 60.0);
            var m = UnityEngine.InputSystem.Mouse.current;
            return (m.leftButton.wasPressedThisFrame ? "press " : "") + (m.leftButton.wasReleasedThisFrame ? "release " : "")
                + (UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame ? "escape " : "") + m.position.ReadValue().x;
        }
        UnityEngine.EventSystems.InputState.Pressed(5, 500, 0, 1, 0);
        UnityEngine.EventSystems.InputState.Released(5, 500, 0, 0);
        UnityEngine.EventSystems.InputState.Moved(6, 500, 0);
        UnityEngine.EventSystems.InputState.Pressed(6, 500, 0, 1, 0);
        UnityEngine.EventSystems.InputState.Released(6, 500, 0, 0);
        UnityEngine.EventSystems.InputState.KeyPressed(UnityEngine.InputSystem.Key.Escape, true, 0);
        string seen = Seen() + ", " + Seen() + ", " + Seen();
        if (seen != "press release 5, press release 6, escape 6")
        {
            Console.WriteLine("a slow frame's clicks were read as " + seen);
            threw++;
        }

        // Three frames of a quarter second between two presses the browser counted as one double-click, and as two clicks.
        double Apart(int clicks)
        {
            UnityEngine.EventSystems.InputState.Pressed(5, 500, 0, 1, 0);
            UnityEngine.EventSystems.InputState.Released(5, 500, 0, 0);
            Engine.Frame(t += 2);
            double at = Time.timeAsDouble;
            Engine.Frame(t += 0.25);
            Engine.Frame(t += 0.25);
            UnityEngine.EventSystems.InputState.Pressed(5, 500, 0, clicks, 0);
            UnityEngine.EventSystems.InputState.Released(5, 500, 0, 0);
            Engine.Frame(t += 0.25);
            at = Time.timeAsDouble - at;
            Engine.Frame(t += 2);
            return at;
        }
        double quick = Apart(2), slow = Apart(1);
        if (quick > 0.4 || slow <= 0.4)
        {
            Console.WriteLine($"a double-click over slow frames took {quick} s, two clicks {slow} s");
            threw++;
        }
        Environment.ExitCode = threw > 0 ? 1 : 0;
        Console.WriteLine($"threw {threw}, shells {host.Shells} ({host.ShellChars} chars), {w.ElapsedMilliseconds} ms");
    }
}
