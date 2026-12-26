using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using BitSorter.Native;
using BitSorter.View;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Builders;
using NUnit.Framework.Internal.Commands;
using UnityEngine;
using UnityEngine.EventSystems;

[assembly: NonParallelizable]
[assembly: UnityEngine.TestTools.AfterEach]

/// <summary>
/// The page every test runs against: the download's own, in a browser with no window, since where the shell's elements come out and
/// what is under the pointer are the page's to say. The drawings are not sent to it, but for a picture asked for.
/// </summary>
[SetUpFixture]
public sealed class Running
{
    internal static Link Page;
    private static Server _server;
    private static TestPage _page;
    private static Process _browser;
    private static string _folder;
    private static double _now;

    /// <summary>The time of the last frame, which the tests drive.</summary>
    internal static double Now => _now;

    /// <summary>Whether the page is handed the drawings: not for a test that runs no frames, which would never send them.</summary>
    internal static bool Drawn = true;

    private static long _made;

    /// <summary>What the last frame made for the collector, with what the test did just before it.</summary>
    internal static long LastFrameBytes { get; private set; }

    /// <summary>What <paramref name="action"/> makes for the collector.</summary>
    internal static long BytesIn(Action action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>The code editor is a box of the page's: what a test types in it, and what it then shows, the line gone to and whether it takes typing.</summary>
    internal static void TypeCode(string text) => _page.Type(text);
    internal static void LeaveTheCode() => _page.CodeBlur();
    internal static string CodeShown => _page.Shown;

    /// <summary>Whether the page has that box up, over whatever else is there.</summary>
    internal static bool CodeUp => _page.Up;
    internal static int CodeLine => _page.Line;
    internal static bool CodeReadOnly => _page.ReadOnly;

    internal static void Frame() => Frame(1.0 / 60.0);

    /// <summary>A frame <paramref name="seconds"/> after the last: a long one is a computer that stood still.</summary>
    internal static void Frame(double seconds)
    {
        Engine.Frame(_now += seconds);
        Page.Send();
        long made = GC.GetAllocatedBytesForCurrentThread();
        LastFrameBytes = made - _made;
        _made = made;
    }

    /// <summary>Anything the view or the engine threw since the last look.</summary>
    internal static readonly List<Exception> Threw = new List<Exception>();

    [OneTimeSetUp]
    public void Open()
    {
        _folder = Directory.CreateTempSubdirectory("bitsorter-tests").FullName;
        var linked = new BlockingCollection<Link>();
        _server = new Server(0, Guid.NewGuid().ToString("N"), () => true, linked.Add);

        // The page 1920 by 1080, whatever a browser keeps of its window for itself.
        for (int over = 113, height = 0, tries = 0; height != 1080; over += 1080 - height, tries++)
        {
            Close(_browser);
            Assert.Less(tries, 3, "the browser gives the page no window of the size asked for");
            _browser = Start(1080 + over, tries);
            if (!linked.TryTake(out Page, TimeSpan.FromSeconds(60)))
                throw new Exception("The browser never opened the page.");
            JsonElement[] said;
            do said = Page.Next(); while (said[0].GetString() != "Start");
            height = said[2].GetInt32();
        }

        Engine.Host = new Quiet(new PageHost(Page));
        Engine.Threw += Threw.Add;
        Application.persistentDataPath = _folder;
        Application.platform = RuntimePlatform.WindowsPlayer;
        PageCalls.Page = _page = new TestPage(new Functions(Page));
        UnityEngine.Screen.Set(1920, 1080);
        Engine.Host.Scale(UnityEngine.Screen.UnitScale);
        AppScene.Carry(typeof(Running).Assembly);
        AppScene.Regular = Face("IBMPlexSans-Regular");
        AppScene.Bold = Face("IBMPlexSans-Bold");
        AppScene.Mono = Face("IBMPlexMono-Regular");
        BitSorter.PlayMode.Tests.SaveGuard.Redirect();
        AppScene.Start();
        Page.Ask(21).Text(AppScene.Regular.Number + "," + AppScene.Bold.Number + "," + AppScene.Mono.Number).Send();
        while (Page.Next()[0].GetString() != "Frame") { }
        Page.Ask(22).Send();   // the page takes its loading screen down once it has drawn
        Frame();
        Engine.Clear();   // nothing up until a test loads it: the first one would take this scene down in the middle of its own
    }

    private static Process Start(int height, int number)
    {
        var start = new ProcessStartInfo(Browser()) { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (string each in new[] { "--headless=new", "--no-sandbox", "--no-first-run", "--disable-background-networking", "--use-angle=swiftshader",
            "--enable-unsafe-swiftshader", "--hide-scrollbars", "--window-size=1920," + height, "--user-data-dir=" + Path.Combine(_folder, "browser" + number), _server.Address })
            start.ArgumentList.Add(each);
        Process browser = Process.Start(start);
        browser.ErrorDataReceived += (_, _) => { };
        browser.OutputDataReceived += (_, _) => { };
        browser.BeginErrorReadLine();
        browser.BeginOutputReadLine();
        return browser;
    }

    private static void Close(Process browser)
    {
        try { browser?.Kill(true); } catch (InvalidOperationException) { }
        browser?.WaitForExit(5000);
    }

    [OneTimeTearDown]
    public void Finish()
    {
        _server?.Stop();
        Close(_browser);
        try { Directory.Delete(_folder, true); } catch (IOException) { }
    }

    /// <summary>The repository, for the tests that read its own files.</summary>
    internal static string Repository { get; } = Root(AppContext.BaseDirectory);
    private static string Root(string at) => File.Exists(Path.Combine(at, "CLAUDE.md")) ? at : Root(Path.GetDirectoryName(at));

    private static string Browser()
    {
        string given = Environment.GetEnvironmentVariable("BITSORTER_BROWSER");
        if (!string.IsNullOrEmpty(given))
            return given;
        return new[]
        {
            "/opt/pw-browsers/chromium", "/usr/bin/google-chrome", "/usr/bin/chromium", "/usr/bin/microsoft-edge",
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
        }.FirstOrDefault(File.Exists) ?? throw new Exception("No browser found to run the page in. Name one in BITSORTER_BROWSER.");
    }

    private static Font Face(string name)
    {
        using Stream from = typeof(Running).Assembly.GetManifestResourceStream("page/fonts/" + name + ".ttf")
            ?? throw new Exception("The page is not built: node App/build.mjs --native");
        var bytes = new byte[from.Length];
        from.ReadExactly(bytes);
        return new Font(name, bytes);
    }

    /// <summary>The page's own functions, but for its two dialogs: a file saved lands in the tests' folder, and files picked are the test's answer.</summary>
    private sealed class TestPage : PageFunctions
    {
        private readonly PageFunctions _page;
        private string _picked;
        private string _typed;
        private bool _codeHasTheKeyboard;
        internal string Shown = "";
        internal bool Up;
        internal int Line;
        internal bool ReadOnly;
        public TestPage(PageFunctions page) => _page = page;
        public override void CodeCreate(string colours) => _page.CodeCreate(colours);
        public override void CodePlace(float x, float y, float width, float height, float font) => _page.CodePlace(x, y, width, height, font);
        public override void CodeShow(int shown) { Up = shown != 0; _codeHasTheKeyboard &= Up; _page.CodeShow(shown); }
        public override void CodeLoad(string text) => _page.CodeLoad(Shown = text);
        public override void CodeSetText(string text) => _page.CodeSetText(Shown = text);
        public override string CodeGetText() => Shown;
        public override void CodeSetMarks(string marks) => _page.CodeSetMarks(marks);
        public override void CodeGoTo(int line, int column) { _codeHasTheKeyboard = true; _page.CodeGoTo(Line = line, column); }
        public override void CodeBlur() { _codeHasTheKeyboard = false; _page.CodeBlur(); }
        public override void CodeSetReadOnly(int on) { ReadOnly = on != 0; _page.CodeSetReadOnly(on); }
        public override int CodeFocused() => _codeHasTheKeyboard ? 1 : 0;

        // What the page's editor would say was done in it: typed by a test, or let go on Escape.
        internal void Type(string text) { CodeSetText(text); _typed = text; }

        public override int CodeTake(string what)
        {
            bool done = what == "takeChanged" && _typed != null || what == "takeEscape" && _codeHasTheKeyboard && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame;
            if (what == "takeChanged")
                _typed = null;
            else if (done)
                CodeBlur();
            return done ? 1 : 0;
        }

        public override void SaveReload() => UnityEngine.SceneManagement.SceneManager.LoadScene(BitSorter.PlayMode.Tests.TestScene.GameScene);

        public override void Download(string name, byte[] bytes, string mime)
        {
            Directory.CreateDirectory(FileSaver.Folder);
            File.WriteAllBytes(Path.Combine(FileSaver.Folder, name), bytes);
        }

        public override void PickFiles(int folder, int maxFiles, int maxFileSize, int maxTotalSize)
        {
            string[] chosen = FileImport.Chooser(folder != 0);
            if (chosen == null)
                return;
            var files = folder != 0
                ? Directory.GetFiles(chosen[0], "*", SearchOption.AllDirectories).Select(f => (Path.GetRelativePath(Path.GetDirectoryName(chosen[0]), f).Replace('\\', '/'), f))
                : chosen.Select(f => (Path.GetFileName(f), f));
            _picked = JsonSerializer.Serialize(new { files = files.Select(f => new { path = f.Item1, text = File.ReadAllText(f.Item2), read = true, size = new FileInfo(f.Item2).Length }) });
        }

        public override string TakeFiles()
        {
            string picked = _picked;
            _picked = null;
            return picked;
        }
    }

    /// <summary>The page's host, told of every drawing and not asked to put them on its screen each frame.</summary>
    private sealed class Quiet : Host
    {
        private readonly PageHost _page;
        public Quiet(PageHost page) => _page = page;
        public override void Log(int level, string text) { if (level > 0) TestContext.Progress.WriteLine(text); }
        public override void Copy(string text) => _page.Copy(text);
        public override void Shell(string changes) => _page.Shell(changes);
        public override void Scale(double unit) => _page.Scale(unit);
        public override void Measure(int[] ids, double[] places) => _page.Measure(ids, places);
        public override float FieldScroll(int id) => _page.FieldScroll(id);
        public override int Pick(float x, float y) => _page.Pick(x, y);
        public override void Drop(int id) => _page.Drop(id);
        public override void Mesh(int id, ReadOnlySpan<byte> points, ReadOnlySpan<byte> colours, ReadOnlySpan<byte> corners, ReadOnlySpan<int> triangles) { if (Drawn) _page.Mesh(id, points, colours, corners, triangles); }
        public override void Text(int id, ReadOnlySpan<int> letters) { if (Drawn) _page.Text(id, letters); }
        public override void Texture(int id, int width, int height, ReadOnlySpan<byte> pixels) { if (Drawn) _page.Texture(id, width, height, pixels); }
        public override byte[] Picture(ReadOnlySpan<float> items, int count, int width, int height, Color32 ground) => _page.Picture(items, count, width, height, ground);
    }
}

namespace UnityEngine.TestTools
{
    /// <summary>A test that goes on over frames: each thing it yields is waited for, one frame at the least.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class UnityTestAttribute : NUnitAttribute, ISimpleTestBuilder, IImplyFixture, IWrapTestMethod
    {
        public TestMethod BuildFrom(IMethodInfo method, Test suite)
        {
            var parms = new TestCaseParameters { ExpectedResult = new object(), HasExpectedResult = true };
            TestMethod test = new NUnitTestCaseBuilder().BuildTestMethod(method, suite, parms);
            parms.HasExpectedResult = false;
            return test;
        }

        public TestCommand Wrap(TestCommand command) => new Frames(command.Test);

        private sealed class Frames : TestCommand
        {
            public Frames(Test test) : base(test) { }

            public override TestResult Execute(TestExecutionContext context)
            {
                Through((IEnumerator)Test.Method.Invoke(context.TestObject, null));
                context.CurrentResult.SetResult(ResultState.Success);
                return context.CurrentResult;
            }
        }

        /// <summary>Runs one to its end, those it yields inside it.</summary>
        public static void Through(IEnumerator steps)
        {
            while (steps.MoveNext())
            {
                switch (steps.Current)
                {
                    case IEnumerator inner: Through(inner); break;
                    case AsyncOperation loading:
                        while (!loading.isDone)
                            Running.Frame();
                        break;
                    default: Running.Frame(); break;
                }
            }
        }
    }

    /// <summary>What is run over frames after each test of its fixture.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class UnityTearDownAttribute : Attribute { }

    /// <summary>On a fixture's tests through the assembly: runs the <see cref="UnityTearDownAttribute"/> methods after a test's own tear-down.</summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class AfterEachAttribute : Attribute, ITestAction
    {
        public ActionTargets Targets => ActionTargets.Test;
        public void BeforeTest(ITest test)
        {
            Running.Threw.Clear();
            Running.LeaveTheCode();
            Running.Drawn = !test.FullName.Contains("EditMode");
            if (!Running.Drawn)
                Engine.Clear();
        }

        public void AfterTest(ITest test)
        {
            if (test.Fixture == null)
                return;
            foreach (MethodInfo m in test.Fixture.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (m.IsDefined(typeof(UnityTearDownAttribute)))
                    UnityTestAttribute.Through((IEnumerator)m.Invoke(test.Fixture, null));
            Assert.IsEmpty(Running.Threw.Select(e => e.ToString()), "the view threw");
        }
    }
}

namespace UnityEngine.InputSystem
{
    /// <summary>A test's own mouse and keyboard: what it presses comes to the view as the page would tell of it.</summary>
    public class InputTestFixture
    {
        private static readonly Key[] Keys = (Key[])Enum.GetValues(typeof(Key));

        [SetUp] public virtual void Setup() { }

        [TearDown]
        public virtual void TearDown()
        {
            foreach (Key key in Keys)
                if (Keyboard.current[key].isPressed)
                    InputState.KeyPressed(key, false, 0);
            for (int button = 0; button < 3; button++)
                if (Mouse.current.Of(button).isPressed)
                    InputState.Released(_x, _y, button, 0);
            _held = 0;
        }

        private static float _x, _y;
        private static int _held;

        public void Press(ButtonControl control) => Tell(control, true);
        public void Release(ButtonControl control) => Tell(control, false);
        public void PressAndRelease(ButtonControl control) { Press(control); Release(control); }
        public void Move(Vector2Control position, Vector2 to) => Set(position, to);

        public void Set(Vector2Control control, Vector2 to)
        {
            if (control == Mouse.current.scroll)
            {
                InputState.Wheeled(_x, _y, to.x, to.y, _held);
                return;
            }
            _x = to.x;
            _y = Screen.height - to.y;
            InputState.Moved(_x, _y, _held);
        }

        private static double _pressedAt = double.NegativeInfinity;
        private static float _pressedX, _pressedY;
        private static int _pressed, _count;

        /// <summary>Which press in a row this is, as a browser counts them: the same button, near the last and soon after it.</summary>
        private static int Counted(int button)
        {
            bool again = button == _pressed && Running.Now - _pressedAt <= 0.4 && Math.Abs(_x - _pressedX) <= 4f && Math.Abs(_y - _pressedY) <= 4f;
            _count = again ? _count + 1 : 1;
            (_pressed, _pressedAt, _pressedX, _pressedY) = (button, Running.Now, _x, _y);
            return _count;
        }

        private static void Tell(ButtonControl control, bool down)
        {
            for (int button = 0; button < 3; button++)
                if (Mouse.current.Of(button) == control)
                {
                    if (down)
                        InputState.Pressed(_x, _y, button, Counted(button), _held);
                    else
                        InputState.Released(_x, _y, button, _held);
                    return;
                }
            Key key = control == Keyboard.current.ctrlKey ? Key.LeftCtrl : control == Keyboard.current.shiftKey ? Key.LeftShift
                : control == Keyboard.current.altKey ? Key.LeftAlt : Keys.First(k => Keyboard.current[k] == control);
            int bit = key == Key.LeftShift || key == Key.RightShift ? 1 : key == Key.LeftCtrl || key == Key.RightCtrl ? 2 : key == Key.LeftAlt || key == Key.RightAlt ? 4 : 0;
            _held = down ? _held | bit : _held & ~bit;
            InputState.KeyPressed(key, down, _held);
        }
    }
}
