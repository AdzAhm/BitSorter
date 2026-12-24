using System;
using System.Runtime.InteropServices;
using BitSorter.View;
using UnityEngine;

namespace BitSorter.Native
{
    /// <summary>What the engine asks of the page, sent over the <see cref="Link"/>. The numbers are native.js's.</summary>
    internal sealed class PageHost : Host
    {
        private readonly Link _to;
        public PageHost(Link to) => _to = to;

        public override void Log(int level, string text) => _to.Ask(1).Int(level).Text(text);
        public override void OpenUrl(string url) => _to.Ask(2).Text(url);
        public override void Copy(string text) => _to.Ask(3).Text(text);
        public override void Shell(string changes)
        {
            _underKnown = false;
            _to.Ask(4).Text(changes);
        }

        public override void Scale(double unit) => _to.Ask(5).Real(unit);
        public override void Drop(int id) => _to.Ask(6).Int(id);
        public override float FieldScroll(int id) => (float)_to.Ask(8).Int(id).Number();

        // What is under the pointer is asked every frame, so it comes with the frame, and holds until the shell changes in it.
        private bool _underKnown;
        private double _underX, _underY;
        private int _under;

        public void Under(double x, double y, int id)
        {
            _underX = x;
            _underY = y;
            _under = id;
            _underKnown = true;
        }

        public override int Pick(float x, float y) =>
            _underKnown && Math.Abs(x - _underX) < 0.01 && Math.Abs(y - _underY) < 0.01 ? _under : (int)_to.Ask(9).Real(x).Real(y).Number();

        public override void Measure(int[] ids, double[] places)
        {
            int count = Array.IndexOf(ids, 0);
            if (count < 0)
                count = ids.Length;
            byte[] at = _to.Ask(7).Int(count).Bytes(MemoryMarshal.AsBytes(ids.AsSpan(0, count))).Blank(count * 80).Answer();
            MemoryMarshal.Cast<byte, double>(at).CopyTo(places);
        }

        public override void Mesh(int id, ReadOnlySpan<byte> points, ReadOnlySpan<byte> colours, ReadOnlySpan<byte> corners, ReadOnlySpan<int> triangles) =>
            _to.Ask(10).Int(id).Int(colours.Length / 4).Int(triangles.Length)
                .Bytes(points).Bytes(colours).Bytes(corners, none: corners.IsEmpty).Bytes(MemoryMarshal.AsBytes(triangles));

        public override void Text(int id, ReadOnlySpan<int> letters) => _to.Ask(11).Int(id).Int(letters.Length).Bytes(MemoryMarshal.AsBytes(letters));
        public override void Texture(int id, int width, int height, ReadOnlySpan<byte> pixels) => _to.Ask(12).Int(id).Int(width).Int(height).Bytes(pixels);
        public override void Draw(ReadOnlySpan<float> items, int count) => _to.Ask(13).Int(count).Bytes(MemoryMarshal.AsBytes(items.Slice(0, count * Canvas.Stride)));

        public override byte[] Picture(ReadOnlySpan<float> items, int count, int width, int height, Color32 ground) =>
            _to.Ask(14).Int(count).Int(width).Int(height).Real(ground.r / 255.0).Real(ground.g / 255.0).Real(ground.b / 255.0)
                .Bytes(MemoryMarshal.AsBytes(items.Slice(0, count * Canvas.Stride))).Blank(width * height * 4).Answer();
    }

    /// <summary>What the view asks of it: the code editor, downloads, and files picked.</summary>
    internal sealed class Functions : PageFunctions
    {
        private const int Focused = 1, FilesWait = 16;
        private static readonly string[] Taken = { "takeChanged", "takeApply", "takeEscape" };
        private readonly Link _to;
        private int _state;

        public Functions(Link to) => _to = to;

        /// <summary>What came with a frame: whether the code has the keyboard and files wait, as they are now, and each thing done in the code until it is taken.</summary>
        public void Heard(int state) => _state = (_state & ~(Focused | FilesWait)) | state;

        private void Code(string what, string text = null, double a = 0, double b = 0, double c = 0, double d = 0, double e = 0) =>
            _to.Ask(15).Text(what).Text(text).Real(a).Real(b).Real(c).Real(d).Real(e);

        public override void CodeCreate(string colours) => Code("create", colours);
        public override void CodePlace(float x, float y, float width, float height, float font) => Code("place", null, x, y, width, height, font);
        public override void CodeShow(int shown) => Code("show", null, shown);
        public override void CodeLoad(string text) => Code("load", text);
        public override void CodeSetText(string text) => Code("setText", text);
        public override string CodeGetText() => _to.Ask(16).Words() ?? "";
        public override void CodeSetMarks(string marks) => Code("setMarks", marks);
        public override void CodeGoTo(int line, int column) => Code("goTo", null, line, column);
        public override int CodeFocused() => _state & Focused;
        public override void CodeSetReadOnly(int on) => Code("setReadOnly", null, on);

        public override void CodeBlur()
        {
            Code("blur");
            _state &= ~Focused;
        }

        public override int CodeTake(string what)
        {
            int bit = 2 << Array.IndexOf(Taken, what), was = _state & bit;
            _state &= ~bit;
            return was != 0 ? 1 : 0;
        }

        public override void SaveReload() => _to.Ask(20);
        public override void Download(string name, byte[] bytes, string mime) => _to.Ask(17).Text(name).Text(mime).Bytes(bytes);
        public override void PickFiles(int folder, int maxFiles, int maxFileSize, int maxTotalSize) =>
            _to.Ask(18).Int(folder).Int(maxFiles).Int(maxFileSize).Int(maxTotalSize);

        public override string TakeFiles()
        {
            if ((_state & FilesWait) == 0)
                return null;
            _state &= ~FilesWait;
            return _to.Ask(19).Words();
        }
    }
}
