using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// A sheet over all of what it is in, drawn by a function given its size: a slider's bars, a part's symbol on its button.
    /// Drawn again when its size changes or it is asked to be, and otherwise left as it is. It takes no clicks.
    /// </summary>
    public sealed class DrawnSheet : VisualElement
    {
        public DrawnSheet(string name, Action<Painter2D, float, float> draw)
        {
            this.name = name;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = style.right = style.top = style.bottom = 0f;
            generateVisualContent += context =>
            {
                if (layout.width > 1f && layout.height > 1f)
                    draw(context.painter2D, layout.width, layout.height);
            };
            RegisterCallback<GeometryChangedEvent>(_ => MarkDirtyRepaint());
        }

        /// <summary>An upright bar with round ends, its middle at <paramref name="x"/> and <paramref name="y"/>; a dot where it is no taller than wide.</summary>
        public static void Bar(Painter2D painter, float x, float y, float width, float height)
        {
            float reach = Mathf.Max(0.005f, (height - width) * 0.5f);   // a line of no length has no ends to draw
            painter.lineWidth = width;
            painter.lineCap = LineCap.Round;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, y - reach));
            painter.LineTo(new Vector2(x, y + reach));
            painter.Stroke();
        }
    }
}
