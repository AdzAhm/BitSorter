using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using BitSorter.View;
using UnityEngine;

namespace BitSorter.Browser
{
    /// <summary>What the engine and the view ask of the page. Anything long goes as its place in memory and its length, read there and then.</summary>
    internal static partial class Page
    {
        private const string From = "page";
        [JSImport("log", From)] internal static partial void Log(int level, string text);
        [JSImport("open", From)] internal static partial void Open(string url);
        [JSImport("scale", From)] internal static partial void Scale(double unit);
        [JSImport("copy", From)] internal static partial void Copy(string text);
        [JSImport("shell", From)] internal static partial void Shell(string changes);
        [JSImport("measure", From)] internal static partial void Measure(nint ids, nint places, int count);
        [JSImport("fieldScroll", From)] internal static partial double FieldScroll(int id);
        [JSImport("pick", From)] internal static partial int Pick(double x, double y);
        [JSImport("mesh", From)] internal static partial void Mesh(int id, nint points, nint colours, nint corners, int count, nint triangles, int triangleCount);
        [JSImport("text", From)] internal static partial void Text(int id, nint letters, int count);
        [JSImport("texture", From)] internal static partial void Texture(int id, int width, int height, nint pixels);
        [JSImport("drop", From)] internal static partial void Drop(int id);
        [JSImport("draw", From)] internal static partial void Draw(nint items, int count);
        [JSImport("picture", From)] internal static partial void Picture(nint items, int count, int width, int height, double r, double g, double b, nint into);

        [JSImport("code", From)] internal static partial void Code(string what, string text, double a, double b, double c, double d, double e);
        [JSImport("codeText", From)] internal static partial string CodeText();
        [JSImport("codeTake", From)] internal static partial int CodeTake(string what);
        [JSImport("hearSaves", From)] internal static partial void HearSaves(string stamp, string path);
        [JSImport("savedElsewhere", From)] internal static partial int SavedElsewhere();
        [JSImport("keep", From)] internal static partial void Keep(string name, string text);
        [JSImport("tellSave", From)] internal static partial void TellSave(string stamp, string path);
        [JSImport("saveTrouble", From)] internal static partial int SaveTrouble();
        [JSImport("reload", From)] internal static partial void Reload();
        [JSImport("download", From)] internal static partial void Download(string name, byte[] bytes, string mime);
        [JSImport("pickFiles", From)] internal static partial void PickFiles(int folder, int maxFiles, int maxFileSize, int maxTotalSize);
        [JSImport("takeFiles", From)] internal static partial string TakeFiles();
    }

    internal sealed unsafe class PageHost : Host
    {
        public override void Log(int level, string text) => Page.Log(level, text);
        public override void OpenUrl(string url) => Page.Open(url);
        public override void Copy(string text) => Page.Copy(text);
        public override void Shell(string changes) => Page.Shell(changes);
        public override float FieldScroll(int id) => (float)Page.FieldScroll(id);
        public override int Pick(float x, float y) => Page.Pick(x, y);
        public override void Drop(int id) => Page.Drop(id);

        public override void Measure(int[] ids, double[] places)
        {
            int count = Array.IndexOf(ids, 0);
            fixed (int* i = ids)
            fixed (double* p = places)
                Page.Measure((nint)i, (nint)p, count < 0 ? ids.Length : count);
        }

        public override void Mesh(int id, ReadOnlySpan<byte> points, ReadOnlySpan<byte> colours, ReadOnlySpan<byte> corners, ReadOnlySpan<int> triangles)
        {
            fixed (byte* p = points)
            fixed (byte* c = colours)
            fixed (byte* u = corners)
            fixed (int* t = triangles)
                Page.Mesh(id, (nint)p, (nint)c, (nint)u, colours.Length / 4, (nint)t, triangles.Length);
        }

        public override void Text(int id, ReadOnlySpan<int> letters)
        {
            fixed (int* l = letters)
                Page.Text(id, (nint)l, letters.Length);
        }

        public override void Texture(int id, int width, int height, ReadOnlySpan<byte> pixels)
        {
            fixed (byte* p = pixels)
                Page.Texture(id, width, height, (nint)p);
        }

        public override void Draw(ReadOnlySpan<float> items, int count)
        {
            fixed (float* i = items)
                Page.Draw((nint)i, count);
        }

        public override byte[] Picture(ReadOnlySpan<float> items, int count, int width, int height, Color32 ground)
        {
            var into = new byte[width * height * 4];
            fixed (float* i = items)
            fixed (byte* p = into)
                Page.Picture((nint)i, count, width, height, ground.r / 255.0, ground.g / 255.0, ground.b / 255.0, (nint)p);
            return into;
        }
    }

    internal sealed class Functions : PageFunctions
    {
        public override void CodeCreate(string colours) => Page.Code("create", colours, 0, 0, 0, 0, 0);
        public override void CodePlace(float x, float y, float width, float height, float font) => Page.Code("place", null, x, y, width, height, font);
        public override void CodeShow(int shown) => Page.Code("show", null, shown, 0, 0, 0, 0);
        public override void CodeLoad(string text) => Page.Code("load", text, 0, 0, 0, 0, 0);
        public override void CodeSetText(string text) => Page.Code("setText", text, 0, 0, 0, 0, 0);
        public override string CodeGetText() => Page.CodeText();
        public override int CodeTake(string what) => Page.CodeTake(what);
        public override void CodeSetMarks(string marks) => Page.Code("setMarks", marks, 0, 0, 0, 0, 0);
        public override void CodeGoTo(int line, int column) => Page.Code("goTo", null, line, column, 0, 0, 0);
        public override void CodeBlur() => Page.Code("blur", null, 0, 0, 0, 0, 0);
        public override int CodeFocused() => Page.CodeTake("focused");
        public override void CodeSetReadOnly(int on) => Page.Code("setReadOnly", null, on, 0, 0, 0, 0);
        public override void SaveRead(string stamp, string path) => Page.HearSaves(stamp, path);
        public override int SaveWrittenElsewhere() => Page.SavedElsewhere();
        public override int SaveTrouble() => Page.SaveTrouble();
        public override void SaveReload() => Page.Reload();
        public override void Download(string name, byte[] bytes, string mime) => Page.Download(name, bytes, mime);
        public override void PickFiles(int folder, int maxFiles, int maxFileSize, int maxTotalSize) => Page.PickFiles(folder, maxFiles, maxFileSize, maxTotalSize);
        public override string TakeFiles() => Page.TakeFiles();

        public override void SaveWritten(string stamp, string path)
        {
            Files.Send();
            Page.TellSave(stamp, path);
        }
    }
}
