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
        Console.WriteLine($"threw {threw}, shells {host.Shells} ({host.ShellChars} chars), {w.ElapsedMilliseconds} ms");
    }
}
