using UnityEngine;

namespace BitSorter.View
{
    /// <summary>
    /// CodeMirror over the canvas, in a browser build (Part 12f): the calls <see cref="CodeEditorView"/> makes to the page,
    /// through <c>Assets/Plugins/WebGL/BitSorterCode.jslib</c>, to the editor bundled in <c>codemirror.jspre</c>. Everywhere
    /// else -- the editor, a desktop build, the tests -- <see cref="Available"/> is false, nothing is called, and the code is
    /// typed in TextMesh Pro's field.
    /// </summary>
    internal static class CodeMirrorBridge
    {
        private static void BitSorterCodeCreate(string colours) => PageCalls.BitSorterCodeCreate(colours);
        private static void BitSorterCodePlace(float x, float y, float width, float height, float font) => PageCalls.BitSorterCodePlace(x, y, width, height, font);
        private static void BitSorterCodeShow(int shown) => PageCalls.BitSorterCodeShow(shown);
        private static void BitSorterCodeLoad(string text) => PageCalls.BitSorterCodeLoad(text);
        private static void BitSorterCodeSetText(string text) => PageCalls.BitSorterCodeSetText(text);
        private static string BitSorterCodeGetText() => PageCalls.BitSorterCodeGetText();
        private static int BitSorterCodeTakeChanged() => PageCalls.BitSorterCodeTakeChanged();
        private static int BitSorterCodeTakeApply() => PageCalls.BitSorterCodeTakeApply();
        private static int BitSorterCodeTakeEscape() => PageCalls.BitSorterCodeTakeEscape();
        private static void BitSorterCodeSetMarks(string marks) => PageCalls.BitSorterCodeSetMarks(marks);
        private static void BitSorterCodeGoTo(int line, int column) => PageCalls.BitSorterCodeGoTo(line, column);
        private static void BitSorterCodeBlur() => PageCalls.BitSorterCodeBlur();
        private static int BitSorterCodeFocused() => PageCalls.BitSorterCodeFocused();
        private static void BitSorterCodeSetReadOnly(int on) => PageCalls.BitSorterCodeSetReadOnly(on);

        public static bool Available => true;

        private static int _focusFrame = -1;
        private static bool _focused;

        public static void Create(string colours) => BitSorterCodeCreate(colours);

        /// <summary>
        /// The editor over <paramref name="screen"/>, a rectangle of the game's screen (its pixels, from the bottom-left), its
        /// letters <paramref name="font"/> of those pixels high, as the game's own code is.
        /// </summary>
        public static void Place(Rect screen, float font) =>
            BitSorterCodePlace(screen.xMin, Screen.height - screen.yMax, screen.width, screen.height, font);

        public static void Show(bool shown) => BitSorterCodeShow(shown ? 1 : 0);
        /// <summary>A block's code shown, as it is stepped into: the editor's undo starts from it (Part 14g).</summary>
        public static void Load(string text) => BitSorterCodeLoad(text ?? "");

        /// <summary>The game's text put in over the code shown -- REVERT -- a step the editor's undo takes back.</summary>
        public static void SetText(string text) => BitSorterCodeSetText(text ?? "");
        public static string GetText() => BitSorterCodeGetText() ?? "";
        public static bool TakeChanged() => BitSorterCodeTakeChanged() != 0;
        public static bool TakeApply() => BitSorterCodeTakeApply() != 0;
        public static bool TakeEscape() => BitSorterCodeTakeEscape() != 0;
        public static void SetMarks(string marks) => BitSorterCodeSetMarks(marks ?? "[]");
        public static void GoTo(int line, int column) => BitSorterCodeGoTo(line, column);
        public static void Blur() => BitSorterCodeBlur();

        /// <summary>Read only while the document is locked (Part 15h-4d): selected, copied and searched, never typed into.</summary>
        public static void SetReadOnly(bool on) => BitSorterCodeSetReadOnly(on ? 1 : 0);

        /// <summary>
        /// Whether the editor has the keyboard -- so the game's keys are the editor's -- asked of the page once a frame, since
        /// every key the game binds asks it (<see cref="UiText.Typing"/>).
        /// </summary>
        public static bool Focused
        {
            get
            {
                if (!Available)
                    return false;
                if (_focusFrame != Time.frameCount)
                {
                    _focusFrame = Time.frameCount;
                    _focused = BitSorterCodeFocused() != 0;
                }

                return _focused;
            }
        }
    }
}
