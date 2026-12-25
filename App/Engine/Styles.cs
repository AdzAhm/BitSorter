using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UnityEngine
{
    public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }
    public enum FontStyle { Normal, Bold, Italic, BoldAndItalic }
}

namespace UnityEngine.TextCore.Text
{
    /// <summary>A typeface as the shell uses it.</summary>
    public sealed class FontAsset : Object
    {
        public Font sourceFontFile { get; private set; }
        public Material material => null;
        public Texture2D[] atlasTextures => null;
        public static FontAsset CreateFontAsset(Font font) => new FontAsset { sourceFontFile = font };
        public bool TryAddCharacters(string characters, bool includeFontFeatures = false) => true;
        public bool HasCharacter(char c) => sourceFontFile.Has(c);
    }
}

namespace UnityEngine.UIElements
{
    using UnityEngine.TextCore.Text;

    public enum DisplayStyle { Flex, None }
    public enum Position { Relative, Absolute }
    public enum FlexDirection { Column, ColumnReverse, Row, RowReverse }
    public enum Align { Auto, FlexStart, Center, FlexEnd, Stretch }
    public enum Justify { FlexStart, Center, FlexEnd, SpaceBetween, SpaceAround }
    public enum Overflow { Visible, Hidden }
    public enum WhiteSpace { Normal, NoWrap, Pre, PreWrap }
    public enum TextOverflow { Clip, Ellipsis }
    public enum Visibility { Visible, Hidden }
    public enum StyleKeyword { Undefined, Null, Auto, None, Initial }
    public enum LengthUnit { Pixel, Percent }

    public struct Length
    {
        public float value;
        public LengthUnit unit;
        public Length(float value, LengthUnit unit = LengthUnit.Pixel) { this.value = value; this.unit = unit; }
        public static implicit operator Length(float v) => new Length(v);
    }

    public struct StyleLength
    {
        public Length value { get; set; }
        public StyleKeyword keyword { get; set; }
        public StyleLength(float v) { value = v; keyword = StyleKeyword.Undefined; }
        public StyleLength(Length v) { value = v; keyword = StyleKeyword.Undefined; }
        public StyleLength(StyleKeyword k) { value = default; keyword = k; }
        public static implicit operator StyleLength(float v) => new StyleLength(v);
        public static implicit operator StyleLength(Length v) => new StyleLength(v);
        public static implicit operator StyleLength(StyleKeyword k) => new StyleLength(k);
    }

    public struct StyleFloat
    {
        public float value { get; set; }
        public StyleKeyword keyword { get; set; }
        public static implicit operator StyleFloat(float v) => new StyleFloat { value = v };
        public static implicit operator StyleFloat(StyleKeyword k) => new StyleFloat { keyword = k };
    }

    public struct StyleColor
    {
        public Color value { get; set; }
        public StyleKeyword keyword { get; set; }
        public static implicit operator StyleColor(Color v) => new StyleColor { value = v };
        public static implicit operator StyleColor(StyleKeyword k) => new StyleColor { keyword = k };
    }

    public struct StyleEnum<T> where T : struct, Enum
    {
        public T value { get; set; }
        public StyleKeyword keyword { get; set; }
        public static implicit operator StyleEnum<T>(T v) => new StyleEnum<T> { value = v };
        public static implicit operator StyleEnum<T>(StyleKeyword k) => new StyleEnum<T> { keyword = k };
        public static bool operator ==(StyleEnum<T> a, StyleEnum<T> b) => a.keyword == b.keyword && EqualityComparer<T>.Default.Equals(a.value, b.value);
        public static bool operator !=(StyleEnum<T> a, StyleEnum<T> b) => !(a == b);
        public override bool Equals(object other) => other is StyleEnum<T> e && this == e;
        public override int GetHashCode() => value.GetHashCode();
    }

    public struct FontDefinition
    {
        public FontAsset fontAsset { get; private set; }
        public static FontDefinition FromSDFFont(FontAsset asset) => new FontDefinition { fontAsset = asset };
    }

    public struct StyleFontDefinition
    {
        public FontDefinition value { get; set; }
        public StyleKeyword keyword { get; set; }
        public StyleFontDefinition(FontDefinition v) { value = v; keyword = StyleKeyword.Undefined; }
        public StyleFontDefinition(StyleKeyword k) { value = default; keyword = k; }
    }

    /// <summary>
    /// How an element is laid out and drawn, as set on it. Set to what it already is, nothing changes; changed, the element's
    /// style is written out again for the page, once a frame.
    /// </summary>
    public sealed class Style
    {
        private enum Kind : byte { Unset, Units, Percent, Number, Colour, Choice, Auto, None }

        private enum Of
        {
            Display, Position, Left, Right, Top, Bottom, Width, Height, MinWidth, MaxWidth, MinHeight, MaxHeight,
            MarginLeft, MarginRight, MarginTop, MarginBottom, PaddingLeft, PaddingRight, PaddingTop, PaddingBottom,
            BorderLeftWidth, BorderRightWidth, BorderTopWidth, BorderBottomWidth,
            BorderTopLeftRadius, BorderTopRightRadius, BorderBottomLeftRadius, BorderBottomRightRadius, FontSize, LetterSpacing,
            FlexGrow, FlexShrink, Opacity,
            Color, BackgroundColor, BorderLeftColor, BorderRightColor, BorderTopColor, BorderBottomColor,
            FlexDirection, AlignItems, AlignSelf, JustifyContent, Overflow, WhiteSpace, TextOverflow, Visibility, TextAlign, FontStyle, Font, Count,
        }

        private static readonly string[] Names =
        {
            "display", "position", "left", "right", "top", "bottom", "width", "height", "min-width", "max-width", "min-height", "max-height",
            "margin-left", "margin-right", "margin-top", "margin-bottom", "padding-left", "padding-right", "padding-top", "padding-bottom",
            "border-left-width", "border-right-width", "border-top-width", "border-bottom-width",
            "border-top-left-radius", "border-top-right-radius", "border-bottom-left-radius", "border-bottom-right-radius", "font-size", "letter-spacing",
            "flex-grow", "flex-shrink", "opacity",
            "color", "background-color", "border-left-color", "border-right-color", "border-top-color", "border-bottom-color",
            "flex-direction", "align-items", "align-self", "justify-content", "overflow", "white-space", "", "visibility", "", "font-weight", "font-family",
        };

        private static readonly string[] Displays = { "flex", "none" }, Positions = { "relative", "absolute" },
            Directions = { "column", "column-reverse", "row", "row-reverse" }, Aligns = { "auto", "flex-start", "center", "flex-end", "stretch" },
            Justifies = { "flex-start", "center", "flex-end", "space-between", "space-around" }, Overflows = { "visible", "hidden" },
            Spaces = { "pre-wrap", "pre", "pre", "pre-wrap" }, Visibilities = { "visible", "hidden" }, Weights = { "normal", "bold", "normal", "bold" },
            Across = { "left", "center", "right" };

        private readonly VisualElement _on;
        private readonly Kind[] _kinds = new Kind[(int)Of.Count];
        private readonly double[] _values = new double[(int)Of.Count];
        private FontDefinition _font;

        internal Style(VisualElement on) => _on = on;

        private void Put(Of of, Kind kind, double value)
        {
            if (_kinds[(int)of] == kind && _values[(int)of] == value)
                return;
            _kinds[(int)of] = kind;
            _values[(int)of] = value;
            _on.Restyled();
        }

        private static Kind KindOf(StyleKeyword k, Kind otherwise) => k == StyleKeyword.Undefined ? otherwise : k == StyleKeyword.Auto ? Kind.Auto : k == StyleKeyword.None ? Kind.None : Kind.Unset;

        private StyleKeyword Word(Of of)
        {
            Kind k = _kinds[(int)of];
            return k == Kind.Unset ? StyleKeyword.Null : k == Kind.Auto ? StyleKeyword.Auto : k == Kind.None ? StyleKeyword.None : StyleKeyword.Undefined;
        }

        private StyleLength L(Of of) => new StyleLength(new Length((float)_values[(int)of], _kinds[(int)of] == Kind.Percent ? LengthUnit.Percent : LengthUnit.Pixel)) { keyword = Word(of) };
        private void L(Of of, StyleLength v)
        {
            Kind kind = KindOf(v.keyword, v.value.unit == LengthUnit.Percent ? Kind.Percent : Kind.Units);
            Put(of, kind, kind == Kind.Units || kind == Kind.Percent ? v.value.value : 0f);
        }

        private StyleFloat F(Of of) => new StyleFloat { value = (float)_values[(int)of], keyword = Word(of) };
        private void F(Of of, StyleFloat v, Kind kind) => Put(of, KindOf(v.keyword, kind), v.keyword == StyleKeyword.Undefined ? v.value : 0f);

        private StyleColor C(Of of)
        {
            var c = (uint)_values[(int)of];
            return new StyleColor { value = new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24)), keyword = Word(of) };
        }

        private void C(Of of, StyleColor v)
        {
            Color32 c = v.value;
            Put(of, KindOf(v.keyword, Kind.Colour), (uint)(c.r | (c.g << 8) | (c.b << 16) | (c.a << 24)));
        }

        private StyleEnum<T> E<T>(Of of) where T : struct, Enum => new StyleEnum<T> { value = (T)Enum.ToObject(typeof(T), (int)_values[(int)of]), keyword = Word(of) };
        private void E(Of of, StyleKeyword word, int v) => Put(of, KindOf(word, Kind.Choice), v);

        public StyleEnum<DisplayStyle> display { get => new StyleEnum<DisplayStyle> { value = (DisplayStyle)(int)_values[(int)Of.Display], keyword = Word(Of.Display) }; set => E(Of.Display, value.keyword, (int)value.value); }
        public StyleEnum<Position> position { get => E<Position>(Of.Position); set => E(Of.Position, value.keyword, (int)value.value); }
        public StyleLength left { get => L(Of.Left); set => L(Of.Left, value); }
        public StyleLength right { get => L(Of.Right); set => L(Of.Right, value); }
        public StyleLength top { get => L(Of.Top); set => L(Of.Top, value); }
        public StyleLength bottom { get => L(Of.Bottom); set => L(Of.Bottom, value); }
        public StyleLength width { get => L(Of.Width); set => L(Of.Width, value); }
        public StyleLength height { get => L(Of.Height); set => L(Of.Height, value); }
        public StyleLength minWidth { get => L(Of.MinWidth); set => L(Of.MinWidth, value); }
        public StyleLength maxWidth { get => L(Of.MaxWidth); set => L(Of.MaxWidth, value); }
        public StyleLength minHeight { get => L(Of.MinHeight); set => L(Of.MinHeight, value); }
        public StyleLength maxHeight { get => L(Of.MaxHeight); set => L(Of.MaxHeight, value); }
        public StyleLength marginLeft { get => L(Of.MarginLeft); set => L(Of.MarginLeft, value); }
        public StyleLength marginRight { get => L(Of.MarginRight); set => L(Of.MarginRight, value); }
        public StyleLength marginTop { get => L(Of.MarginTop); set => L(Of.MarginTop, value); }
        public StyleLength marginBottom { get => L(Of.MarginBottom); set => L(Of.MarginBottom, value); }
        public StyleLength paddingLeft { get => L(Of.PaddingLeft); set => L(Of.PaddingLeft, value); }
        public StyleLength paddingRight { get => L(Of.PaddingRight); set => L(Of.PaddingRight, value); }
        public StyleLength paddingTop { get => L(Of.PaddingTop); set => L(Of.PaddingTop, value); }
        public StyleLength paddingBottom { get => L(Of.PaddingBottom); set => L(Of.PaddingBottom, value); }
        public StyleFloat borderLeftWidth { get => F(Of.BorderLeftWidth); set => F(Of.BorderLeftWidth, value, Kind.Units); }
        public StyleFloat borderRightWidth { get => F(Of.BorderRightWidth); set => F(Of.BorderRightWidth, value, Kind.Units); }
        public StyleFloat borderTopWidth { get => F(Of.BorderTopWidth); set => F(Of.BorderTopWidth, value, Kind.Units); }
        public StyleFloat borderBottomWidth { get => F(Of.BorderBottomWidth); set => F(Of.BorderBottomWidth, value, Kind.Units); }
        public StyleLength borderTopLeftRadius { get => L(Of.BorderTopLeftRadius); set => L(Of.BorderTopLeftRadius, value); }
        public StyleLength borderTopRightRadius { get => L(Of.BorderTopRightRadius); set => L(Of.BorderTopRightRadius, value); }
        public StyleLength borderBottomLeftRadius { get => L(Of.BorderBottomLeftRadius); set => L(Of.BorderBottomLeftRadius, value); }
        public StyleLength borderBottomRightRadius { get => L(Of.BorderBottomRightRadius); set => L(Of.BorderBottomRightRadius, value); }
        public StyleLength fontSize { get => L(Of.FontSize); set => L(Of.FontSize, value); }
        public StyleLength letterSpacing { get => L(Of.LetterSpacing); set => L(Of.LetterSpacing, value); }
        public StyleFloat flexGrow { get => F(Of.FlexGrow); set => F(Of.FlexGrow, value, Kind.Number); }
        public StyleFloat flexShrink { get => F(Of.FlexShrink); set => F(Of.FlexShrink, value, Kind.Number); }
        public StyleFloat opacity { get => _kinds[(int)Of.Opacity] == Kind.Unset ? 1f : F(Of.Opacity); set => F(Of.Opacity, value, Kind.Number); }
        public StyleColor color { get => C(Of.Color); set => C(Of.Color, value); }
        public StyleColor backgroundColor { get => C(Of.BackgroundColor); set => C(Of.BackgroundColor, value); }
        public StyleColor borderLeftColor { get => C(Of.BorderLeftColor); set => C(Of.BorderLeftColor, value); }
        public StyleColor borderRightColor { get => C(Of.BorderRightColor); set => C(Of.BorderRightColor, value); }
        public StyleColor borderTopColor { get => C(Of.BorderTopColor); set => C(Of.BorderTopColor, value); }
        public StyleColor borderBottomColor { get => C(Of.BorderBottomColor); set => C(Of.BorderBottomColor, value); }
        public StyleEnum<FlexDirection> flexDirection { get => E<FlexDirection>(Of.FlexDirection); set => E(Of.FlexDirection, value.keyword, (int)value.value); }
        public StyleEnum<Align> alignItems { get => E<Align>(Of.AlignItems); set => E(Of.AlignItems, value.keyword, (int)value.value); }
        public StyleEnum<Align> alignSelf { get => E<Align>(Of.AlignSelf); set => E(Of.AlignSelf, value.keyword, (int)value.value); }
        public StyleEnum<Justify> justifyContent { get => E<Justify>(Of.JustifyContent); set => E(Of.JustifyContent, value.keyword, (int)value.value); }
        public StyleEnum<Overflow> overflow { get => E<Overflow>(Of.Overflow); set => E(Of.Overflow, value.keyword, (int)value.value); }
        public StyleEnum<WhiteSpace> whiteSpace { get => E<WhiteSpace>(Of.WhiteSpace); set => E(Of.WhiteSpace, value.keyword, (int)value.value); }
        public StyleEnum<TextOverflow> textOverflow { get => E<TextOverflow>(Of.TextOverflow); set => E(Of.TextOverflow, value.keyword, (int)value.value); }
        public StyleEnum<Visibility> visibility { get => E<Visibility>(Of.Visibility); set => E(Of.Visibility, value.keyword, (int)value.value); }
        public StyleEnum<TextAnchor> unityTextAlign { get => E<TextAnchor>(Of.TextAlign); set => E(Of.TextAlign, value.keyword, (int)value.value); }
        public StyleEnum<FontStyle> unityFontStyleAndWeight { get => E<FontStyle>(Of.FontStyle); set => E(Of.FontStyle, value.keyword, (int)value.value); }

        public StyleFontDefinition unityFontDefinition
        {
            get => new StyleFontDefinition(_font) { keyword = Word(Of.Font) };
            set
            {
                _font = value.value;
                Put(Of.Font, KindOf(value.keyword, Kind.Choice), _font.fontAsset?.sourceFontFile?.Number ?? 0);
            }
        }

        /// <summary>The size words of <paramref name="size"/> units are drawn at: a whole number of pixels.</summary>
        internal static float Drawn(float size) => Mathf.Round(size * Screen.UnitScale) / Screen.UnitScale;

        internal Font Face => _font.fontAsset?.sourceFontFile;

        /// <summary>A length in the page's own unit, which is a hundred of the interface's: the page sets how large one is by the window.</summary>
        private static void Units(StringBuilder css, float units) =>
            css.Append((units / 100f).ToString("0.#####", CultureInfo.InvariantCulture)).Append("rem");

        internal void Write(StringBuilder css, bool text)
        {
            for (int i = 0; i < (int)Of.Count; i++)
            {
                Kind kind = _kinds[i];
                if (kind == Kind.Unset)
                    continue;
                var v = (float)_values[i];
                var of = (Of)i;
                if (of == Of.TextAlign)
                {
                    int anchor = (int)v;
                    css.Append("text-align:").Append(Across[anchor % 3]).Append(';');
                    // How high the words stand, for whatever words are in it.
                    css.Append("--v:").Append(Justifies[anchor / 3]).Append(';');
                    continue;
                }
                if (of == Of.TextOverflow)
                {
                    if ((TextOverflow)(int)v == TextOverflow.Ellipsis)
                        css.Append("--cut:ellipsis;--clip:hidden;");
                    continue;
                }
                css.Append(Names[i]).Append(':');
                if (of == Of.FontSize && kind == Kind.Units)
                {
                    // In whole pixels of the screen, as UI Toolkit sets words: they are sharper, and lines break where they did.
                    css.Append("round(");
                    Units(css, v);
                    css.Append(",var(--dot));");
                    continue;
                }
                switch (kind)
                {
                    case Kind.Units: Units(css, v); break;
                    case Kind.Percent: css.Append(v.ToString("0.###", CultureInfo.InvariantCulture)).Append('%'); break;
                    case Kind.Number: css.Append(v.ToString("0.####", CultureInfo.InvariantCulture)); break;
                    case Kind.Auto: css.Append("auto"); break;
                    case Kind.None: css.Append("none"); break;
                    case Kind.Colour:
                        var c = (uint)_values[i];
                        css.Append('#').Append(((c & 0xFF) << 24 | (c >> 8 & 0xFF) << 16 | (c >> 16 & 0xFF) << 8 | c >> 24).ToString("x8"));
                        break;
                    case Kind.Choice:
                        css.Append(of switch
                        {
                            Of.Display => Displays[(int)v], Of.Position => Positions[(int)v], Of.FlexDirection => Directions[(int)v],
                            Of.AlignItems => Aligns[(int)v], Of.AlignSelf => Aligns[(int)v], Of.JustifyContent => Justifies[(int)v],
                            Of.Overflow => Overflows[(int)v], Of.WhiteSpace => Spaces[(int)v], Of.Visibility => Visibilities[(int)v],
                            Of.FontStyle => Weights[(int)v], _ => "bs" + (int)v,
                        });
                        break;
                }
                css.Append(';');
            }
        }
    }
}
