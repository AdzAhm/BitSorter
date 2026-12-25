namespace BitSorter.View
{
    /// <summary>
    /// The page's own functions the view calls -- its code editor, the save shared between tabs, downloads and the file
    /// picker -- answered by whatever <see cref="Page"/> is. This one answers nothing, which is what a test wants.
    /// </summary>
    public class PageFunctions
    {
        public virtual void CodeCreate(string colours) { }
        public virtual void CodePlace(float x, float y, float width, float height, float font) { }
        public virtual void CodeShow(int shown) { }
        public virtual void CodeLoad(string text) { }
        public virtual void CodeSetText(string text) { }
        public virtual string CodeGetText() => "";
        public virtual int CodeTake(string what) => 0;
        public virtual void CodeSetMarks(string marks) { }
        public virtual void CodeGoTo(int line, int column) { }
        public virtual void CodeBlur() { }
        public virtual int CodeFocused() => 0;
        public virtual void CodeSetReadOnly(int on) { }
        public virtual void SaveRead(string stamp, string path) { }
        public virtual int SaveWrittenElsewhere() => 0;
        public virtual void SaveWritten(string stamp, string path) { }
        public virtual int SaveTrouble() => 0;
        public virtual void SaveReload() { }
        public virtual void Download(string name, byte[] bytes, string mime) { }
        public virtual void PickFiles(int folder, int maxFiles, int maxFileSize, int maxTotalSize) { }
        public virtual string TakeFiles() => null;
    }

    /// <summary>The names the view calls them by.</summary>
    public static class PageCalls
    {
        public static PageFunctions Page = new PageFunctions();

        internal static void BitSorterCodeCreate(string colours) => Page.CodeCreate(colours);
        internal static void BitSorterCodePlace(float x, float y, float width, float height, float font) => Page.CodePlace(x, y, width, height, font);
        internal static void BitSorterCodeShow(int shown) => Page.CodeShow(shown);
        internal static void BitSorterCodeLoad(string text) => Page.CodeLoad(text);
        internal static void BitSorterCodeSetText(string text) => Page.CodeSetText(text);
        internal static string BitSorterCodeGetText() => Page.CodeGetText();
        internal static int BitSorterCodeTakeChanged() => Page.CodeTake("takeChanged");
        internal static int BitSorterCodeTakeApply() => Page.CodeTake("takeApply");
        internal static int BitSorterCodeTakeEscape() => Page.CodeTake("takeEscape");
        internal static void BitSorterCodeSetMarks(string marks) => Page.CodeSetMarks(marks);
        internal static void BitSorterCodeGoTo(int line, int column) => Page.CodeGoTo(line, column);
        internal static void BitSorterCodeBlur() => Page.CodeBlur();
        internal static int BitSorterCodeFocused() => Page.CodeFocused();
        internal static void BitSorterCodeSetReadOnly(int on) => Page.CodeSetReadOnly(on);
        internal static void BitSorterSaveRead(string stamp, string path) => Page.SaveRead(stamp, path);
        internal static int BitSorterSaveWrittenElsewhere() => Page.SaveWrittenElsewhere();
        internal static void BitSorterSaveWritten(string stamp, string path) => Page.SaveWritten(stamp, path);
        internal static int BitSorterSaveTrouble() => Page.SaveTrouble();
        internal static void BitSorterSaveReload() => Page.SaveReload();
        internal static void BitSorterDownload(string name, byte[] bytes, int length, string mime) => Page.Download(name, bytes, mime);
        internal static void BitSorterPickFiles(int folder, int maxFiles, int maxFileSize, int maxTotalSize) => Page.PickFiles(folder, maxFiles, maxFileSize, maxTotalSize);
        internal static string BitSorterTakeFiles() => Page.TakeFiles();
    }
}
