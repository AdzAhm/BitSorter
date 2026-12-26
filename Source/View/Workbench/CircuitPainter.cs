using System.Collections.Generic;
using BitSorter.Board;
using BitSorter.SystemVerilog;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;
using PartGeometry = BitSorter.Board.PartGeometry;

namespace BitSorter.View
{
    /// <summary>
    /// The circuit's own shapes drawn small on the shell (2026-12-26): a part's symbol on its button in PARTS, and a whole
    /// circuit on its card on the start page. The bodies are the ones the canvas draws (<see cref="WorkbenchDrawing.Body"/>),
    /// so a symbol here is the symbol the click places.
    /// </summary>
    internal static class CircuitPainter
    {
        /// <summary>The stage put on a sheet: how much smaller, and where its corner goes.</summary>
        private readonly struct Fit
        {
            public Fit(float scale, float x, float y)
            {
                Scale = scale;
                X = x;
                Y = y;
            }

            public readonly float Scale, X, Y;

            public Vector2 Of(Vec2 p) => new Vector2(p.x * Scale + X, p.y * Scale + Y);
        }

        private static readonly List<Vec2> Shape = new List<Vec2>();

        // -----------------------------------------------------------------
        // A part's symbol
        // -----------------------------------------------------------------

        /// <summary>The most a cell is drawn on a button, in units.</summary>
        private const float SymbolCell = 17f;

        /// <summary>
        /// What draws the symbol of <paramref name="entry"/> in the middle of a sheet; null for a block, which is a box with a
        /// name whatever it is.
        /// </summary>
        public static System.Action<Painter2D, float, float> Symbol(Project project, string module, CatalogEntry entry, SchematicPalette palette)
        {
            switch (entry.Kind)
            {
                case CatalogKind.Block:
                    return null;
                case CatalogKind.Input:
                case CatalogKind.Output:
                case CatalogKind.Clock:
                case CatalogKind.Reset:
                case CatalogKind.Constant:
                    return (painter, width, height) => Port(painter, entry.Kind, width, height, palette.TextDim);
            }

            Part part = PartsCatalog.Make(project, module, entry);
            PartOutline local = PartGeometry.Local(project, part);
            var frame = new SchematicLayout.Frame(DocumentSchematic.Cell, 0, 0, 0f);
            var layout = new PartLayout(DocumentSchematic.SymbolOf(part), part, default, local, "", "", null, System.Array.Empty<string>(), frame);
            Color none = palette.Ground;
            none.a = 0f;   // the button's own fill shows through, lit or not
            return (painter, width, height) =>
            {
                float tall = (float)(local.Top - local.Bottom), wide = (float)(local.Right - local.Left);
                float cell = Mathf.Min(SymbolCell, Mathf.Min(height / tall, width / wide));
                Vec2 middle = layout.ToStage((local.Left + local.Right) * 0.5, (local.Top + local.Bottom) * 0.5);
                float scale = cell / DocumentSchematic.Cell;
                var fit = new Fit(scale, width * 0.5f - middle.x * scale, height * 0.5f - middle.y * scale);
                painter.strokeColor = palette.TextDim;
                painter.lineWidth = SymbolLine;
                foreach (PinSpot pin in local.Pins)
                {
                    (double x, double y) = SymbolGeometry.LeadEnd(layout, pin);
                    Line(painter, fit.Of(layout.ToStage(pin.At.X, pin.At.Y)), fit.Of(layout.ToStage(x, y)));
                }
                Body(painter, layout, fit, palette.TextDim, none, SymbolLine);
            };
        }

        private const float SymbolLine = 1.4f;

        /// <summary>
        /// A port: its box with its lead on the side its wire leaves. In a clock's box its square wave, in a reset's the level that
        /// falls once, in a constant's a 1.
        /// </summary>
        private static void Port(Painter2D painter, CatalogKind kind, float width, float height, Color colour)
        {
            const float boxWidth = 22f, boxHeight = 13f, lead = 9f, corner = 4f;
            bool output = kind == CatalogKind.Output;
            float left = Mathf.Round((width - boxWidth - lead) * 0.5f) + (output ? lead : 0f), middle = height * 0.5f;
            float right = left + boxWidth, top = middle - boxHeight * 0.5f, bottom = middle + boxHeight * 0.5f;
            painter.strokeColor = painter.fillColor = colour;
            painter.lineWidth = SymbolLine;
            painter.lineJoin = LineJoin.Round;

            painter.BeginPath();
            painter.MoveTo(new Vector2(left + corner, top));
            painter.ArcTo(new Vector2(right, top), new Vector2(right, bottom), corner);
            painter.ArcTo(new Vector2(right, bottom), new Vector2(left, bottom), corner);
            painter.ArcTo(new Vector2(left, bottom), new Vector2(left, top), corner);
            painter.ArcTo(new Vector2(left, top), new Vector2(right, top), corner);
            painter.ClosePath();
            painter.Stroke();
            if (output)
                Line(painter, new Vector2(left - lead, middle), new Vector2(left, middle));
            else
                Line(painter, new Vector2(right, middle), new Vector2(right + lead, middle));

            float x = left + 4f, up = middle - 3f, down = middle + 3f, step = (boxWidth - 8f) / 4f;
            switch (kind)
            {
                case CatalogKind.Clock:
                    Path(painter, new Vector2(x, down), new Vector2(x + step * 0.5f, down), new Vector2(x + step * 0.5f, up), new Vector2(x + step * 1.5f, up),
                        new Vector2(x + step * 1.5f, down), new Vector2(x + step * 2.5f, down), new Vector2(x + step * 2.5f, up),
                        new Vector2(x + step * 3.5f, up), new Vector2(x + step * 3.5f, down), new Vector2(x + step * 4f, down));
                    break;
                case CatalogKind.Reset:
                    Path(painter, new Vector2(x, up), new Vector2(x + step * 1.6f, up), new Vector2(x + step * 1.6f, down), new Vector2(x + step * 4f, down));
                    break;
                case CatalogKind.Constant:
                    float one = (left + right) * 0.5f;
                    Path(painter, new Vector2(one - 2f, up + 1.5f), new Vector2(one, up - 0.5f), new Vector2(one, down + 0.5f));
                    Path(painter, new Vector2(one - 2.5f, down + 0.5f), new Vector2(one + 2.5f, down + 0.5f));
                    break;
            }
        }

        // -----------------------------------------------------------------
        // A whole circuit
        // -----------------------------------------------------------------

        /// <summary>
        /// A circuit drawn to fit a sheet, its wires in the colours of <paramref name="values"/>, a net each: no words, which
        /// nobody could read this small.
        /// </summary>
        public static void Circuit(Painter2D painter, float width, float height, SchematicLayout layout, IReadOnlyList<LogicVec> values, SchematicPalette palette)
        {
            // The stage without its margin, but for a line's width.
            const float margin = DocumentSchematic.Margin - 4f;
            float wide = layout.Size.x - 2f * margin, tall = layout.Size.y - 2f * margin;
            float scale = Mathf.Min(MostCircuitScale, Mathf.Min(width / wide, height / tall));
            var fit = new Fit(scale, (width - layout.Size.x * scale) * 0.5f, (height - layout.Size.y * scale) * 0.5f);

            painter.lineCap = LineCap.Butt;
            painter.lineJoin = LineJoin.Round;
            for (int n = 0; n < layout.Nets.Count; n++)
            {
                painter.strokeColor = palette.Of(values[n]);
                painter.lineWidth = layout.Nets[n].Width > 1 ? 2f : 1.4f;
                foreach (StageRoute branch in layout.Nets[n].Branches)
                {
                    painter.BeginPath();
                    painter.MoveTo(fit.Of(branch.Point(0)));
                    for (int i = 1; i < branch.PointCount; i++)
                        painter.LineTo(fit.Of(branch.Point(i)));
                    painter.Stroke();
                }
            }

            foreach (PartLayout part in layout.Parts)
                Body(painter, part, fit, palette.TextDim, palette.Ground, 1.2f);
            foreach (PortLayout port in layout.Ports)
            {
                Shape.Clear();
                Shape.Add(new Vec2(port.Box.xMin, port.Box.yMin));
                Shape.Add(new Vec2(port.Box.xMax, port.Box.yMin));
                Shape.Add(new Vec2(port.Box.xMax, port.Box.yMax));
                Shape.Add(new Vec2(port.Box.xMin, port.Box.yMax));
                Filled(painter, fit, palette.TextDim, palette.Ground, 1.2f);
            }
        }

        /// <summary>No sample is drawn larger than this of the canvas's own size: a block alone would fill its card.</summary>
        private const float MostCircuitScale = 0.3f;

        // -----------------------------------------------------------------
        // Shapes
        // -----------------------------------------------------------------

        private static void Body(Painter2D painter, PartLayout part, Fit fit, Color stroke, Color fill, float width)
        {
            painter.lineJoin = LineJoin.Round;
            if (part.Symbol == PartSymbol.Splitter || part.Symbol == PartSymbol.Joiner)
            {
                double bar = part.Local.Top - 0.1;
                painter.strokeColor = stroke;
                painter.lineWidth = width * 1.8f;
                Line(painter, fit.Of(part.ToStage(0, bar)), fit.Of(part.ToStage(0, -bar)));
                return;
            }

            WorkbenchDrawing.Body(Shape, part);
            Filled(painter, fit, stroke, fill, width);

            if (part.Symbol == PartSymbol.Xor || part.Symbol == PartSymbol.Xnor)
            {
                double half = PartGeometry.Half(part.Local.Pins.Count - 1);
                painter.BeginPath();
                for (int s = 0; s <= 8; s++)
                {
                    double v = -half + 2 * half * s / 8.0;
                    Vector2 at = fit.Of(part.ToStage(SymbolGeometry.BackX(-0.66, v, half), v));
                    if (s == 0)
                        painter.MoveTo(at);
                    else
                        painter.LineTo(at);
                }
                painter.Stroke();
            }

            if (part.Symbol == PartSymbol.Register)
                Path(painter, fit.Of(part.ToStage(-0.6, -0.05)), fit.Of(part.ToStage(-0.35, -0.25)), fit.Of(part.ToStage(-0.6, -0.45)));

            if (SymbolGeometry.Inverts(part.Symbol))
            {
                double radius = SymbolGeometry.Bubble(part);
                Vector2 middle = fit.Of(part.ToStage(SymbolGeometry.Tip(part.Symbol) + radius, 0));
                painter.BeginPath();
                painter.Arc(middle, (float)radius * DocumentSchematic.Cell * fit.Scale, 0f, 360f);
                painter.ClosePath();
                painter.Fill();
                painter.Stroke();
            }
        }

        /// <summary><see cref="Shape"/>, closed, filled and stroked.</summary>
        private static void Filled(Painter2D painter, Fit fit, Color stroke, Color fill, float width)
        {
            painter.strokeColor = stroke;
            painter.fillColor = fill;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.MoveTo(fit.Of(Shape[0]));
            for (int i = 1; i < Shape.Count; i++)
                painter.LineTo(fit.Of(Shape[i]));
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();
        }

        private static void Line(Painter2D painter, Vector2 from, Vector2 to) => Path(painter, from, to);

        private static void Path(Painter2D painter, params Vector2[] points)
        {
            painter.BeginPath();
            painter.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++)
                painter.LineTo(points[i]);
            painter.Stroke();
        }
    }
}
