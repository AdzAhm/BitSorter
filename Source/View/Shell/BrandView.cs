using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.View
{
    /// <summary>
    /// The logo in the shell: the b of sorted pieces, and the name in the look's own text colour. Its drawing is the page's, the
    /// loading screen's too (App/logo/make.mjs), and the page puts it in what is called by these names (shell.js).
    /// </summary>
    public static class BrandView
    {
        public const string MarkName = "logo mark", LettersName = "logo name";

        /// <summary>How wide the name is for its height: the box its letters are drawn in, 4078 by 732.</summary>
        private const float LettersRatio = 4078f / 732f;

        /// <summary>The b, <paramref name="size"/> square.</summary>
        public static VisualElement Mark(float size) => Sized(MarkName, size, size);

        /// <summary>The name, its letters <paramref name="height"/> tall.</summary>
        public static VisualElement Letters(float height, Color colour)
        {
            VisualElement letters = Sized(LettersName, LettersWidth(height), height);
            letters.style.color = colour;
            return letters;
        }

        public static float LettersWidth(float height) => height * LettersRatio;

        /// <summary>The two side by side, as a page is headed, the b <paramref name="size"/> tall.</summary>
        public static VisualElement Heading(string name, float size, Color colour)
        {
            var row = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.alignSelf = Align.Center;
            row.style.flexShrink = 0f;
            VisualElement mark = Mark(size);
            mark.style.marginRight = size * 0.28f;
            row.Add(mark);
            row.Add(Letters(size * 0.62f, colour));
            return row;
        }

        private static VisualElement Sized(string name, float width, float height)
        {
            var element = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            element.style.width = width;
            element.style.height = height;
            element.style.flexShrink = 0f;
            return element;
        }
    }
}
