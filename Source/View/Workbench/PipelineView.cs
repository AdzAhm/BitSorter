using System;
using System.Collections.Generic;
using System.Globalization;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// A pipeline drawn as a textbook draws one: a row for each instruction in the order fetched, a column for each clock cycle, and in
    /// each square the stage the instruction is in -- F, D, E, M or W. A square an instruction waits in is empty behind its letter, one
    /// it is dropped in is crossed out, and a line down a column is a result forwarded to the instruction in execute.
    /// </summary>
    /// <remarks>
    /// **One way to scroll.** Instructions and cycles go together, so the rows shown decide the columns: the first is the cycle the top
    /// row was fetched in, and the diagonal is always in sight.
    /// </remarks>
    public sealed class PipelineView : VisualElement
    {
        public const float NameWidth = 250f, CellWidth = 38f;
        private const float Left = 14f;

        // In a laptop's dock the rows stand closer: five instructions are under way at once, and fewer rows would hide some of them.
        private bool _close;
        private float RowHeight => _close ? 20f : 26f;
        private float HeadHeight => _close ? 18f : 24f;
        private float Inset => _close ? 1.5f : 3f;

        private readonly List<Label> _labels = new List<Label>();
        private int _used, _top, _now = -1;
        private PipelineTrace _trace;

        public PipelineView() => generateVisualContent += Draw;

        /// <summary>A cycle chosen, by a press on its column.</summary>
        public Action<int> Chosen;

        /// <summary>How many whole rows it has room for, and columns.</summary>
        public int Rows => Mathf.Max(0, Mathf.FloorToInt((Size.y - HeadHeight) / RowHeight));
        public int Columns => Mathf.Max(0, Mathf.FloorToInt((Size.x - Left - NameWidth) / CellWidth));

        /// <summary>The instruction in the top row.</summary>
        public int Top => _top;

        private Vector2 Size { get; set; }

        private int FirstCycle => _trace != null && _top < _trace.Instructions.Count ? _trace.Instructions[_top].First : 0;

        /// <summary>Where it stands and its size, laid again.</summary>
        public void PlaceAt(float x, float y, float width, float height)
        {
            ShellTheme.Place(this, x, y, width, height);
            Size = new Vector2(width, height);
            _close = height < 24f + 7f * 26f;
        }

        /// <summary>Shows <paramref name="trace"/> with <paramref name="cycle"/> marked, scrolled so that everything in a stage then is in sight.</summary>
        public void Show(PipelineTrace trace, int cycle)
        {
            _trace = trace;
            _now = cycle;
            // The oldest under way two rows down where there is room, so what just finished is still there to compare with; the one
            // being fetched on the last row where there is not.
            _top = trace == null || cycle < 0 ? 0 : Mathf.Max(trace.OldestIn(cycle) - 2, Mathf.Min(trace.OldestIn(cycle), trace.Cycles[cycle].Slots[0] - Rows + 1));
            ScrollBy(0);
        }

        /// <summary>Scrolls <paramref name="rows"/> down, never past either end.</summary>
        public void ScrollBy(int rows)
        {
            int most = _trace == null ? 0 : Mathf.Max(0, _trace.Instructions.Count - Mathf.Max(1, Rows));
            _top = Mathf.Clamp(_top + rows, 0, most);
            Lay();
        }

        /// <summary>The cycle whose column is at <paramref name="x"/>, or -1.</summary>
        public int CycleAt(float x)
        {
            int column = Mathf.FloorToInt((x - Left - NameWidth) / CellWidth);
            int cycle = FirstCycle + column;
            return _trace == null || column < 0 || column >= Columns || cycle >= _trace.Cycles.Count ? -1 : cycle;
        }

        private void Put(string name, string text, float x, float y, float width, float height, UiType type, Color colour, TextAnchor anchor, bool bold)
        {
            // Kept and given new words: while the run plays this is laid again every cycle.
            if (_used == _labels.Count)
            {
                Label made = ShellTheme.Label("pipeline", "", UiType.Caption, colour, anchor);
                made.pickingMode = PickingMode.Ignore;
                _labels.Add(made);
                Add(made);
            }
            Label label = _labels[_used++];
            label.name = name;
            label.text = text;
            label.style.fontSize = UiTheme.SizeOf(type);
            label.style.color = colour;
            label.style.unityTextAlign = anchor;
            label.style.unityFontDefinition = bold ? ShellFonts.Bold : ShellFonts.Regular;
            label.style.display = DisplayStyle.Flex;
            ShellTheme.Place(label, x, y, width, height);
        }

        private void Lay()
        {
            _used = 0;
            SchematicPalette palette = SchematicPalette.Current;
            if (_trace != null)
            {
                int first = FirstCycle, columns = Mathf.Min(Columns, _trace.Cycles.Count - first);
                Put("pipeline head", "CYCLE", Left, 0f, NameWidth, HeadHeight, UiType.Micro, palette.TextDim, TextAnchor.MiddleLeft, true);
                for (int c = 0; c < columns; c++)
                    Put("pipeline cycle " + (first + c), (first + c + 1).ToString(CultureInfo.InvariantCulture), Left + NameWidth + c * CellWidth, 0f, CellWidth, HeadHeight,
                        UiType.Micro, first + c == _now ? palette.Accent : palette.TextDim, TextAnchor.MiddleCenter, first + c == _now);

                for (int r = 0; r < Rows && _top + r < _trace.Instructions.Count; r++)
                {
                    PipelineInstruction i = _trace.Instructions[_top + r];
                    float y = HeadHeight + r * RowHeight;
                    bool here = i.StageIn(_now) >= 0;
                    Color ink = here && !i.Dropped ? palette.Text : palette.TextDim;
                    Put("pipeline address " + r, RiscVText.Address(i.Address), Left, y, 44f, RowHeight, UiType.Caption, palette.TextDim, TextAnchor.MiddleLeft, false);
                    Put("pipeline row " + r, i.Text, Left + 48f, y, NameWidth - 54f, RowHeight, UiType.Caption, ink, TextAnchor.MiddleLeft, false);
                    for (int c = 0; c < i.Stages.Count; c++)
                    {
                        int column = i.First + c - first;
                        if (column < 0 || column >= columns)
                            continue;
                        Put("pipeline stage", PipelineTrace.Letters[i.Stages[c]], Left + NameWidth + column * CellWidth, y, CellWidth, RowHeight, UiType.Caption,
                            Lost(i, c) || Waits(i, c) ? palette.TextDim : palette.Text, TextAnchor.MiddleCenter, !Lost(i, c) && !Waits(i, c));
                    }
                }
            }
            for (int l = _used; l < _labels.Count; l++)
                _labels[l].style.display = DisplayStyle.None;
            MarkDirtyRepaint();
        }

        private static bool Lost(PipelineInstruction i, int c) => i.Dropped && c == i.Stages.Count - 1;

        /// <summary>Whether it is in the same stage the cycle after: a square it waits in.</summary>
        private static bool Waits(PipelineInstruction i, int c) => c + 1 < i.Stages.Count && i.Stages[c + 1] == i.Stages[c];

        private void Draw(MeshGenerationContext context)
        {
            if (_trace == null)
                return;
            SchematicPalette palette = SchematicPalette.Current;
            Painter2D painter = context.painter2D;
            int first = FirstCycle, columns = Mathf.Min(Columns, _trace.Cycles.Count - first), rows = Mathf.Min(Rows, _trace.Instructions.Count - _top);

            float X(int cycle) => Left + NameWidth + (cycle - first) * CellWidth;
            float Y(int instruction) => HeadHeight + (instruction - _top) * RowHeight;
            if (_now >= first && _now < first + columns)
            {
                painter.fillColor = palette.Selection;
                Box(painter, X(_now), 0f, CellWidth, HeadHeight + rows * RowHeight);
                painter.Fill();
            }

            painter.lineWidth = 1.5f;
            for (int n = _top; n < _top + rows; n++)
            {
                PipelineInstruction i = _trace.Instructions[n];
                for (int c = 0; c < i.Stages.Count; c++)
                {
                    if (i.First + c < first || i.First + c >= first + columns)
                        continue;
                    float x = X(i.First + c) + Inset, y = Y(n) + Inset, width = CellWidth - 2f * Inset, height = RowHeight - 2f * Inset;
                    bool lost = Lost(i, c), waits = Waits(i, c);
                    painter.strokeColor = lost || waits ? palette.Muted : palette.Outline;
                    painter.fillColor = palette.Chip;
                    Box(painter, x, y, width, height);
                    if (!lost && !waits)
                        painter.Fill();
                    painter.Stroke();
                    if (lost)
                    {
                        painter.BeginPath();
                        painter.MoveTo(new Vector2(x, y + height));
                        painter.LineTo(new Vector2(x + width, y));
                        painter.Stroke();
                    }
                }
            }

            // A result handed on early: from the square of the instruction that made it down to the one in execute, in the same cycle.
            painter.strokeColor = painter.fillColor = palette.Accent;
            painter.lineWidth = 2f;
            for (int cycle = first; cycle < first + columns; cycle++)
            {
                PipelineCycle c = _trace.Cycles[cycle];
                int to = c.Slots[2];
                foreach (int stage in new[] { c.ForwardFirst, c.ForwardSecond })
                {
                    if (stage == 0 || to < _top || to >= _top + rows || c.Slots[stage] < _top)
                        continue;
                    // Memory's down the right of the column and write-back's down its left, so two are told apart.
                    float x = X(cycle) + (stage == 3 ? CellWidth - 1f : 1f), from = Y(c.Slots[stage]) + RowHeight / 2f, end = Y(to) + RowHeight / 2f;
                    float into = stage == 3 ? -Inset - 1f : Inset + 1f;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(x + into, from));
                    painter.LineTo(new Vector2(x, from));
                    painter.LineTo(new Vector2(x, end));
                    painter.Stroke();
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(x + 2f * into, end));
                    painter.LineTo(new Vector2(x - into * 0.25f, end - 4f));
                    painter.LineTo(new Vector2(x - into * 0.25f, end + 4f));
                    painter.ClosePath();
                    painter.Fill();
                }
            }
        }

        private static void Box(Painter2D painter, float x, float y, float width, float height)
        {
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, y));
            painter.LineTo(new Vector2(x + width, y));
            painter.LineTo(new Vector2(x + width, y + height));
            painter.LineTo(new Vector2(x, y + height));
            painter.ClosePath();
        }
    }
}
