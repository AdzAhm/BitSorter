using System;
using System.IO;
using System.IO.Compression;

namespace UnityEngine
{
    public enum TextureFormat { RGB24 = 3, RGBA32 = 4, ARGB32 = 5 }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum TextureWrapMode { Repeat, Clamp }
    public enum SpriteMeshType { FullRect, Tight }
    public enum RenderTextureFormat { ARGB32 }
    public class Texture : Object
    {
        private static int _numbers;
        internal readonly int Number = ++_numbers;
        public int width { get; protected set; }
        public int height { get; protected set; }
        public FilterMode filterMode { get; set; }
        public TextureWrapMode wrapMode { get; set; }
    }

    public struct RenderTextureDescriptor
    {
        public int width, height;
        public bool sRGB { get; set; }
        public RenderTextureDescriptor(int width, int height, RenderTextureFormat format, int depth) { this.width = width; this.height = height; sRGB = true; }
    }

    public sealed class RenderTexture : Texture
    {
        public static RenderTexture active { get; set; }
        internal byte[] Pixels;
        public RenderTexture(RenderTextureDescriptor d) { width = d.width; height = d.height; }
        public void Release() => Pixels = null;
    }

    /// <summary>A picture held in memory, its first row at the foot, and given to the page when it is drawn.</summary>
    public sealed class Texture2D : Texture
    {
        private readonly byte[] _pixels;
        private bool _sent;

        public Texture2D(int width, int height, TextureFormat format = TextureFormat.RGBA32, bool mips = false)
        {
            this.width = width;
            this.height = height;
            _pixels = new byte[width * height * 4];
        }

        public void SetPixels32(Color32[] from)
        {
            for (int i = 0; i < from.Length; i++)
            {
                _pixels[i * 4] = from[i].r;
                _pixels[i * 4 + 1] = from[i].g;
                _pixels[i * 4 + 2] = from[i].b;
                _pixels[i * 4 + 3] = from[i].a;
            }
        }

        public void Apply() => _sent = false;

        internal void Send()
        {
            if (_sent)
                return;
            _sent = true;
            Engine.Host.Texture(Number, width, height, _pixels);
        }

        public void ReadPixels(Rect from, int x, int y)
        {
            byte[] drawn = RenderTexture.active?.Pixels;
            if (drawn != null)
                Array.Copy(drawn, _pixels, Math.Min(drawn.Length, _pixels.Length));
        }

        /// <summary>The picture as a PNG file, without its alpha: three bytes a pixel, no row filtered.</summary>
        public byte[] EncodeToPNG()
        {
            var file = new MemoryStream();
            file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var head = new byte[13];
            Big(head, 0, (uint)width);
            Big(head, 4, (uint)height);
            head[8] = 8;
            head[9] = 2;
            Chunk(file, "IHDR", head);
            var packed = new MemoryStream();
            using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true))
            {
                var row = new byte[1 + width * 3];
                for (int y = height - 1; y >= 0; y--)
                {
                    for (int x = 0; x < width; x++)
                        Array.Copy(_pixels, (y * width + x) * 4, row, 1 + x * 3, 3);
                    z.Write(row);
                }
            }
            Chunk(file, "IDAT", packed.ToArray());
            Chunk(file, "IEND", Array.Empty<byte>());
            return file.ToArray();
        }

        private static void Big(byte[] into, int at, uint value)
        {
            for (int i = 0; i < 4; i++)
                into[at + i] = (byte)(value >> (24 - 8 * i));
        }

        private static void Chunk(Stream file, string kind, byte[] data)
        {
            var whole = new byte[data.Length + 12];
            Big(whole, 0, (uint)data.Length);
            for (int i = 0; i < 4; i++)
                whole[4 + i] = (byte)kind[i];
            data.CopyTo(whole, 8);
            uint crc = uint.MaxValue;
            for (int i = 4; i < data.Length + 8; i++)
            {
                crc ^= whole[i];
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
            Big(whole, data.Length + 8, ~crc);
            file.Write(whole);
        }
    }

    public sealed class Sprite : Object
    {
        public Texture2D texture { get; private set; }
        public Vector4 border { get; private set; }
        public Rect rect { get; private set; }
        public float pixelsPerUnit { get; private set; }

        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType mesh, Vector4 border) =>
            new Sprite { texture = texture, rect = rect, pixelsPerUnit = pixelsPerUnit, border = border };
    }

    public sealed class Material : Object { }
}
