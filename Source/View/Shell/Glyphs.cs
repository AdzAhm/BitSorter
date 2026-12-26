using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>The signs of the run's buttons, as every player draws them: each filled in a square <c>size</c> across, its corner at (x, y).</summary>
    public static class Glyphs
    {
        private const float StepBar = 0.17f;

        /// <summary>A sign of <paramref name="draw"/>'s in <paramref name="colour"/> at a button's left, beside its words.</summary>
        public static DrawnSheet Beside(Color colour, float left, float size, Action<Painter2D, float, float, float> draw) =>
            new DrawnSheet("sign", (painter, width, height) =>
            {
                painter.fillColor = painter.strokeColor = colour;
                draw(painter, left, (height - size) * 0.5f, size);
            });

        public static void Play(Painter2D p, float x, float y, float size) => Triangle(p, x + size * 0.12f, x + size, y, size);

        public static void Pause(Painter2D p, float x, float y, float size)
        {
            Box(p, x + size * 0.12f, y, size * 0.26f, size);
            Box(p, x + size * 0.62f, y, size * 0.26f, size);
        }

        /// <summary>To the run's start: a bar and two triangles against it.</summary>
        public static void Restart(Painter2D p, float x, float y, float size)
        {
            Box(p, x, y, size * StepBar, size);
            Triangle(p, x + size * 0.6f, x + size * StepBar, y, size);
            Triangle(p, x + size, x + size * 0.56f, y, size);
        }

        /// <summary>To the edge before.</summary>
        public static void StepBack(Painter2D p, float x, float y, float size)
        {
            Box(p, x + size * 0.08f, y, size * StepBar, size);
            Triangle(p, x + size * 0.92f, x + size * 0.32f, y, size);
        }

        /// <summary>To the next edge.</summary>
        public static void Step(Painter2D p, float x, float y, float size)
        {
            Triangle(p, x + size * 0.08f, x + size * 0.68f, y, size);
            Box(p, x + size * 0.75f, y, size * StepBar, size);
        }

        private static void Triangle(Painter2D p, float back, float tip, float y, float size)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(back, y));
            p.LineTo(new Vector2(tip, y + size * 0.5f));
            p.LineTo(new Vector2(back, y + size));
            p.ClosePath();
            p.Fill();
        }

        private static void Box(Painter2D p, float x, float y, float width, float height)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + width, y));
            p.LineTo(new Vector2(x + width, y + height));
            p.LineTo(new Vector2(x, y + height));
            p.ClosePath();
            p.Fill();
        }
    }
}
