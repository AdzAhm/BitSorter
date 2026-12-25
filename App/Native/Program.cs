using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using BitSorter.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BitSorter.Native
{
    /// <summary>
    /// BitSorter as a program: opens the page in a window of its own, runs the engine for as long as that window is up, and keeps what was
    /// open as it closes. A page loaded again gets a program started again, since everything the view keeps is this process's.
    /// </summary>
    /// <remarks>
    /// <c>--no-window</c> says the address and opens nothing, for a test or a browser of one's own; <c>--folder</c> keeps the save
    /// elsewhere. <c>--port</c> and <c>--key</c> are for the program started again.
    /// </remarks>
    internal static class Program
    {
        /// <summary>How long after its page goes the program waits for it to come back.</summary>
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

        private static readonly ManualResetEventSlim Linked = new ManualResetEventSlim(), Wanted = new ManualResetEventSlim();
        private static readonly Stopwatch Clock = new Stopwatch();

        /// <summary><c>--slow 50</c> says where every frame longer than that many milliseconds went.</summary>
        private static int Slow;

        private static Link _link;
        private static int _taken;

        private static int Main(string[] args)
        {
            string Given(string name)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }

            string folder = Given("--folder") ?? DefaultFolder();
            string key = Given("--key") ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            int port = int.TryParse(Given("--port"), out int asked) ? asked : 0;
            int.TryParse(Given("--slow"), out Slow);
            Directory.CreateDirectory(folder);

            Server server = null;
            for (int tries = 0; server == null; tries++)
            {
                try
                {
                    server = new Server(port, key, First, link => { _link = link; Linked.Set(); });
                }
                catch (System.Net.Sockets.SocketException) when (port != 0 && tries < 50)
                {
                    Thread.Sleep(100);   // the program before this one is still closing
                }
            }

            if (port == 0)
            {
                if (Array.IndexOf(args, "--no-window") >= 0)
                    Console.WriteLine(server.Address);
                else if (!Window.Open(server.Address))
                    return 1;
            }
            // A browser may take its time to start; one that never comes leaves nothing running for good.
            if (!Linked.Wait(TimeSpan.FromMinutes(port == 0 ? 2 : 0.5)))
                return 1;

            // A stack deeper than a thread's usual one: a deep expression is walked by calls inside calls.
            var engine = new Thread(() => Run(folder), 256 << 20) { Name = "engine" };
            engine.Start();
            engine.Join();

            if (Wanted.Wait(Patience))
            {
                server.Stop();
                var again = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false };
                if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
                    again.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
                foreach (string each in new[] { "--port", server.Port.ToString(), "--key", key, "--folder", folder })
                    again.ArgumentList.Add(each);
                Process.Start(again);
            }
            return 0;
        }

        /// <summary>The first page to ask is this program's; another, or the same loaded again, waits for the next.</summary>
        private static bool First()
        {
            if (Interlocked.Exchange(ref _taken, 1) == 0)
                return true;
            Wanted.Set();
            return false;
        }

        /// <summary>A folder of its own: never the Unity version's, whose save this program has no business writing.</summary>
        private static string DefaultFolder() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "BitSorter App");

        private static void Run(string folder)
        {
            Link page = _link;
            var functions = new Functions(page);
            bool started = false;
            try
            {
                Engine.Host = new PageHost(page);
                PageCalls.Page = functions;
                Application.persistentDataPath = folder;
                Application.platform = OperatingSystem.IsWindows() ? RuntimePlatform.WindowsPlayer
                    : OperatingSystem.IsMacOS() ? RuntimePlatform.OSXPlayer : RuntimePlatform.LinuxPlayer;
                while (true)
                {
                    JsonElement[] said = page.Next();
                    Do(said, page, functions, folder, ref started);
                }
            }
            catch (Gone)
            {
                // Its window closed: what is open is kept, as a program keeps it when it quits.
                Engine.Host = new Host();
                PageCalls.Page = new PageFunctions();
                if (started)
                    Engine.Quit();
            }
            catch (Exception e)
            {
                try
                {
                    File.WriteAllText(Path.Combine(folder, "stopped.txt"), e.ToString());
                }
                catch (IOException)
                {
                    // Nowhere to say it.
                }
            }
        }

        private static void Do(JsonElement[] said, Link page, Functions functions, string folder, ref bool started)
        {
            float F(int i) => (float)said[i].GetDouble();
            int I(int i) => said[i].GetInt32();
            switch (said[0].GetString())
            {
                case "Resize":
                    UnityEngine.Screen.Set(I(1), I(2), F(3));
                    Engine.Host.Scale(UnityEngine.Screen.UnitScale);
                    break;
                case "Start":
                    AppScene.Carry(typeof(Program).Assembly);
                    AppScene.Regular = Face("IBMPlexSans-Regular");
                    AppScene.Bold = Face("IBMPlexSans-Bold");
                    AppScene.Mono = Face("IBMPlexMono-Regular");
                    AppScene.Start();
                    started = true;
                    page.Ask(21).Text(AppScene.Regular.Number + "," + AppScene.Bold.Number + "," + AppScene.Mono.Number).Send();
                    break;
                case "Frame":
                    Clock.Restart();
                    page.Waited.Reset();
                    page.Questions = 0;
                    functions.Heard(I(2));
                    ((PageHost)Engine.Host).Under(said[3].GetDouble(), said[4].GetDouble(), I(5));
                    Engine.Frame(said[1].GetDouble());
                    page.Ask(22).Send();
                    if (Slow > 0 && Clock.ElapsedMilliseconds > Slow)
                        Console.WriteLine($"a frame of {Clock.ElapsedMilliseconds} ms, {page.Waited.ElapsedMilliseconds} of them waiting for the page's {page.Questions} answers");
                    break;
                case "Moved": InputState.Moved(F(1), F(2), I(3)); break;
                case "Pressed": InputState.Pressed(F(1), F(2), I(3), I(4), I(5)); break;
                case "Released": InputState.Released(F(1), F(2), I(3), I(4)); break;
                case "Wheeled": InputState.Wheeled(F(1), F(2), F(3), F(4), I(5)); break;
                case "Cancelled": InputState.Cancelled(); break;
                case "Typed": Panel.Typed(I(1), said[2].GetString(), I(3), I(4), said[5].GetBoolean()); break;
                case "KeyPressed":
                    if (Enum.TryParse(said[1].GetString(), out Key key))
                        InputState.KeyPressed(key, said[2].GetBoolean(), I(3));
                    break;
                case "Lost":
                    InputState.Lost();
                    if (started)
                        Engine.Focus(false);
                    break;
            }
        }

        private static Font Face(string name)
        {
            using Stream from = Assembly.GetExecutingAssembly().GetManifestResourceStream("page/fonts/" + name + ".ttf");
            var bytes = new byte[from.Length];
            from.ReadExactly(bytes);
            return new Font(name, bytes);
        }
    }

    /// <summary>A window for the page: Edge's or Chrome's with nothing round it but its frame, or whatever opens a link here.</summary>
    internal static class Window
    {
        public static bool Open(string address)
        {
            foreach (string browser in Browsers())
                if (Start(browser, "--app=" + address))
                    return true;
            return Start(address, null);
        }

        private static IEnumerable<string> Browsers()
        {
            if (OperatingSystem.IsWindows())
            {
                foreach (Environment.SpecialFolder root in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData })
                    foreach (string at in new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe" })
                    {
                        string path = Path.Combine(Environment.GetFolderPath(root), at);
                        if (File.Exists(path))
                            yield return path;
                    }
            }
            else if (OperatingSystem.IsMacOS())
            {
                foreach (string at in new[] { "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome", "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge" })
                    if (File.Exists(at))
                        yield return at;
            }
            else
            {
                foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
                    foreach (string name in new[] { "google-chrome", "chromium", "chromium-browser", "microsoft-edge" })
                        if (folder.Length > 0 && File.Exists(Path.Combine(folder, name)))
                            yield return Path.Combine(folder, name);
            }
        }

        private static bool Start(string what, string argument)
        {
            try
            {
                var start = new ProcessStartInfo(what) { UseShellExecute = argument == null };
                if (argument != null)
                    start.ArgumentList.Add(argument);
                using Process begun = Process.Start(start);
                return true;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is FileNotFoundException)
            {
                return false;
            }
        }
    }
}
