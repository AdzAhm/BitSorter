using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TMPro
{
    [Flags] public enum FontStyles { Normal = 0, Bold = 1, Italic = 2 }
    public enum TextWrappingModes { NoWrap, Normal, PreserveWhitespace, PreserveWhitespaceNoWrap }
    public enum TextOverflowModes { Overflow, Ellipsis, Masking, Truncate }

    /// <summary>Across in the low byte, up and down in the high one, as the names pair them.</summary>
    public enum TextAlignmentOptions
    {
        TopLeft = 0x101, Top = 0x102, TopRight = 0x104,
        Left = 0x201, Center = 0x202, Right = 0x204,
        BottomLeft = 0x401, Bottom = 0x402, BottomRight = 0x404,
        BaselineLeft = 0x801, Baseline = 0x802, BaselineRight = 0x804,
        MidlineLeft = 0x1001, Midline = 0x1002, MidlineRight = 0x1004,
    }

    /// <summary>A typeface as the drawings use it, with its bold beside it.</summary>
    public sealed class TMP_FontAsset : UnityEngine.Object
    {
        private static readonly Dictionary<Font, TMP_FontAsset> Made = new Dictionary<Font, TMP_FontAsset>();
        public Font sourceFontFile { get; private set; }
        internal Font Bold;
        public bool getFontFeatures { get; set; }
        public List<TMP_FontAsset> fallbackFontAssetTable { get; set; }
        public Material material => null;
        public Texture2D[] atlasTextures => null;

        public static TMP_FontAsset CreateFontAsset(Font font)
        {
            if (!Made.TryGetValue(font, out TMP_FontAsset asset))
                Made[font] = asset = new TMP_FontAsset { sourceFontFile = font, name = font.name };
            return asset;
        }

        public static TMP_FontAsset CreateFontAsset(string family, string style) => null;
        public bool HasCharacter(char c, bool fallbacks = false, bool add = false) => sourceFontFile.Has(c);
        public bool TryAddCharacters(string characters, bool includeFontFeatures = false) => true;
    }

    public static class TMP_Settings
    {
        public static TMP_FontAsset defaultFontAsset { get; private set; }

        /// <summary>The face every label is drawn in unless it is given another, set before the scene is made.</summary>
        public static void Use(Font regular, Font bold)
        {
            defaultFontAsset = TMP_FontAsset.CreateFontAsset(regular);
            defaultFontAsset.Bold = bold;
        }
    }

    public struct TMP_CharacterInfo { public char character; public int index, lineNumber, vertexIndex, materialReferenceIndex; public bool isVisible; public float origin, xAdvance; }
    public struct TMP_LineInfo { public int firstCharacterIndex, characterCount; public float ascender, descender, baseline, width; }
    public struct TMP_MeshInfo { public Color32[] colors32; }

    public sealed class TMP_TextInfo
    {
        public int characterCount, lineCount;
        public TMP_CharacterInfo[] characterInfo = Array.Empty<TMP_CharacterInfo>();
        public TMP_LineInfo[] lineInfo = Array.Empty<TMP_LineInfo>();
        public TMP_MeshInfo[] meshInfo = { new TMP_MeshInfo { colors32 = Array.Empty<Color32>() } };
    }

    /// <summary>
    /// A label of the drawings: its letters laid out from the typeface's own widths, in lines, and handed to the page as
    /// letters and places, which draws each at the size it is on the screen.
    /// </summary>
    public class TMP_Text : MaskableGraphic
    {
        /// <summary>Numbers a letter is given to the page as: the letter, its pen's place across and up, its size, its colour and its face.</summary>
        public const int LetterStride = 6;

        private struct Letter { public char C; public int Index; public Color32 Ink; public bool Tinted; public float X, Advance; public int Line; }
        private struct Row { public int First, Count; public float Width; }

        private static Letter[] _letters = new Letter[256];
        private static readonly List<Row> Rows = new List<Row>();
        private static int[] _out = new int[256 * LetterStride];
        private static Color32[] _shades = new Color32[1024];
        private static int _count;

        private string _text = "";
        private float _size = 36f;
        private FontStyles _style;
        private TMP_FontAsset _font;
        private TextAlignmentOptions _alignment = TextAlignmentOptions.TopLeft;
        private TextWrappingModes _wrapping = TextWrappingModes.Normal;
        private TextOverflowModes _overflow;
        private bool _rich = true;
        private TMP_TextInfo _info;
        private bool _infoStale = true;
        private Rect _infoAt;

        public event Action<TMP_TextInfo> OnPreRenderText;

        public virtual string text { get => _text; set { value ??= ""; if (_text == value) return; _text = value; Changed(); } }
        public float fontSize { get => _size; set { if (_size == value) return; _size = value; Changed(); } }
        public FontStyles fontStyle { get => _style; set { if (_style == value) return; _style = value; Changed(); } }
        public TMP_FontAsset font { get => _font ?? TMP_Settings.defaultFontAsset; set { if (_font == value) return; _font = value; Changed(); } }
        public TextAlignmentOptions alignment { get => _alignment; set { if (_alignment == value) return; _alignment = value; Changed(); } }
        public TextWrappingModes textWrappingMode { get => _wrapping; set { if (_wrapping == value) return; _wrapping = value; Changed(); } }
        public TextOverflowModes overflowMode { get => _overflow; set { if (_overflow == value) return; _overflow = value; Changed(); } }
        public bool richText { get => _rich; set { if (_rich == value) return; _rich = value; Changed(); } }
        public float alpha { get => color.a; set { Color c = color; c.a = value; color = c; } }

        private void Changed()
        {
            _infoStale = true;
            SetVerticesDirty();
        }

        public void SetText(string to) => text = to;

        /// <summary>Text from a buffer that is used again; the same letters as before are no change and make nothing.</summary>
        public void SetCharArray(char[] from, int start, int count)
        {
            if (_text.AsSpan().SequenceEqual(from.AsSpan(start, count)))
                return;
            _text = new string(from, start, count);
            Changed();
        }

        public void ForceMeshUpdate(bool ignoreActive = false, bool force = false) => _infoStale = true;

        private Font Face
        {
            get
            {
                TMP_FontAsset asset = font;
                return asset == null ? null : (_style & FontStyles.Bold) != 0 && asset.Bold != null ? asset.Bold : asset.sourceFontFile;
            }
        }

        // ---- laying out ----

        private static void Put(in Letter letter)
        {
            if (_count == _letters.Length)
                Array.Resize(ref _letters, _count * 2);
            _letters[_count++] = letter;
        }

        /// <summary>Reads the text into letters, taking its colour marks out where it may have them.</summary>
        private void ReadLetters(string from)
        {
            _count = 0;
            var ink = default(Color32);
            bool tinted = false;
            for (int i = 0; i < from.Length; i++)
            {
                char c = from[i];
                if (_rich && c == '<')
                {
                    int end = from.IndexOf('>', i);
                    if (end > 0 && string.CompareOrdinal(from, i, "</color>", 0, 8) == 0)
                    {
                        tinted = false;
                        i = end;
                        continue;
                    }
                    if (end > 0 && string.CompareOrdinal(from, i, "<color=#", 0, 8) == 0
                        && uint.TryParse(from.AsSpan(i + 8, end - i - 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hex))
                    {
                        if (end - i - 8 == 6)
                            hex = (hex << 8) | 0xFF;
                        ink = new Color32((byte)(hex >> 24), (byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
                        tinted = true;
                        i = end;
                        continue;
                    }
                }
                if (c == '\r')
                    continue;
                Put(new Letter { C = c, Index = i, Ink = ink, Tinted = tinted });
            }
        }

        /// <summary>Lays the letters read out in lines no wider than <paramref name="width"/>, where this wraps.</summary>
        private void Lay(Font face, float width)
        {
            Rows.Clear();
            bool wraps = _wrapping == TextWrappingModes.Normal && width < float.PositiveInfinity && width > 0f;
            int first = 0, space = -1;
            float pen = 0f, ink = 0f;
            void End(int next, float wide)
            {
                Rows.Add(new Row { First = first, Count = next - first, Width = wide });
                first = next;
                space = -1;
                pen = ink = 0f;
            }

            for (int i = 0; i < _count; i++)
            {
                ref Letter l = ref _letters[i];
                l.Advance = l.C == '\t' ? face.Advance(' ') * _size * 4f : face.Advance(l.C) * _size;
                l.X = pen;
                l.Line = Rows.Count;
                pen += l.Advance;
                if (l.C == '\n')
                {
                    End(i + 1, ink);
                    continue;
                }
                if (l.C == ' ')
                {
                    space = i;
                    continue;
                }
                if (wraps && pen > width + 0.01f && i > first)
                {
                    int cut = space >= first ? space + 1 : i;
                    float wide = 0f;
                    for (int k = first; k < cut; k++)
                        if (_letters[k].C != ' ')
                            wide = _letters[k].X + _letters[k].Advance;
                    End(cut, wide);
                    i = cut - 1;
                    continue;
                }
                ink = pen;
            }
            Rows.Add(new Row { First = first, Count = _count - first, Width = ink });

            if (_overflow != TextOverflowModes.Ellipsis || _wrapping == TextWrappingModes.Normal || width <= 0f)
                return;
            for (int r = Rows.Count - 1; r >= 0; r--)
            {
                Row row = Rows[r];
                if (row.Width <= width + 0.01f)
                    continue;
                float dots = face.Advance('\u2026') * _size;
                int keep = row.Count;
                while (keep > 0 && _letters[row.First + keep - 1].X + _letters[row.First + keep - 1].Advance + dots > width)
                    keep--;
                if (keep == row.Count)
                    continue;
                ref Letter mark = ref _letters[row.First + keep];   // the first letter that does not fit gives its place to the mark
                mark.C = '\u2026';
                mark.Advance = dots;
                row.Width = mark.X + dots;
                row.Count = keep + 1;
                Rows[r] = row;
            }
        }

        private Vector2 Size(string of, float width)
        {
            Font face = Face;
            if (face == null || string.IsNullOrEmpty(of))
                return Vector2.zero;
            ReadLetters(of);
            TextOverflowModes was = _overflow;
            _overflow = TextOverflowModes.Overflow;
            Lay(face, width);
            _overflow = was;
            float wide = 0f;
            foreach (Row row in Rows)
                wide = Math.Max(wide, row.Width);
            return new Vector2(wide, ((Rows.Count - 1) * face.LineHeight + face.Ascent - face.Descent) * _size);
        }

        public Vector2 GetPreferredValues(string of, float width, float height) => Size(of, width <= 0f ? float.PositiveInfinity : width);
        public Vector2 GetPreferredValues(string of) => Size(of, float.PositiveInfinity);
        public Vector2 GetPreferredValues() => Size(_text, float.PositiveInfinity);
        public float preferredWidth => Size(_text, float.PositiveInfinity).x;
        public float preferredHeight => Size(_text, rectTransform.rect.width).y;

        /// <summary>Where the first line's baseline is, and how far across a line of a width starts.</summary>
        private float FirstBaseline(Font face, Rect rect)
        {
            float up = face.Ascent * _size, step = face.LineHeight * _size, tall = (Rows.Count - 1) * step;
            switch ((int)_alignment >> 8)
            {
                case 1: return rect.yMax - up;
                case 4: return rect.yMin + tall - face.Descent * _size;
                case 8: return rect.center.y;
                case 2: return rect.center.y - (up + face.Descent * _size - tall) / 2f;
                default:
                    // By the ink itself, as a midline is: a line of short letters stands in the middle, not on it.
                    float low = float.MaxValue, high = float.MinValue;
                    for (int r = 0; r < Rows.Count; r++)
                        for (int i = Rows[r].First; i < Rows[r].First + Rows[r].Count; i++)
                            if (face.Ink(_letters[i].C, out float bottom, out float top))
                            {
                                low = Math.Min(low, bottom * _size - r * step);
                                high = Math.Max(high, top * _size - r * step);
                            }
                    return high < low ? rect.center.y : rect.center.y - (high + low) / 2f;
            }
        }

        private float StartOf(in Row row, Rect rect)
        {
            switch ((int)_alignment & 0xFF)
            {
                case 2: return rect.xMin + (rect.width - row.Width) / 2f;
                case 4: return rect.xMax - row.Width;
                default: return rect.xMin;
            }
        }

        private static bool Inked(char c) => c > ' ' && c != '\u00A0' && c != '\u200B';

        protected override void UpdateGeometry()
        {
            Font face = Face;
            if (face == null || _text.Length == 0)
            {
                canvasRenderer.Clear();
                if (_info != null)
                    _infoStale = true;
                return;
            }

            Rect rect = rectTransform.rect;
            ReadLetters(_text);
            Lay(face, rect.width);
            float baseline = FirstBaseline(face, rect), step = face.LineHeight * _size;
            Color32 own = color;
            int drawn = 0;
            if (_shades.Length < _count * 4)
                _shades = new Color32[_count * 8];
            if (OnPreRenderText != null)
            {
                FillInfo(face, rect, baseline, step);
                for (int i = 0; i < _count * 4; i++)
                    _shades[i] = own;
                _info.meshInfo[0].colors32 = _shades;
                OnPreRenderText(_info);
            }
            if (_out.Length < _count * LetterStride)
                _out = new int[_count * 2 * LetterStride];
            for (int r = 0; r < Rows.Count; r++)
            {
                Row row = Rows[r];
                float start = StartOf(row, rect);
                for (int i = row.First; i < row.First + row.Count; i++)
                {
                    ref Letter l = ref _letters[i];
                    if (!Inked(l.C))
                        continue;
                    Color32 ink = OnPreRenderText != null ? _shades[drawn * 4] : l.Tinted ? l.Ink : own;
                    if (l.Tinted)
                        ink.a = (byte)(ink.a * own.a / 255);
                    int at = drawn++ * LetterStride;
                    _out[at] = l.C;
                    _out[at + 1] = BitConverter.SingleToInt32Bits(start + l.X);
                    _out[at + 2] = BitConverter.SingleToInt32Bits(baseline - r * step);
                    _out[at + 3] = BitConverter.SingleToInt32Bits(_size);
                    _out[at + 4] = ink.r | (ink.g << 8) | (ink.b << 16) | (ink.a << 24);
                    _out[at + 5] = face.Number;
                }
            }
            canvasRenderer.SetLetters(_out.AsSpan(0, drawn * LetterStride));
        }

        // ---- what the view asks of the letters laid out ----

        public TMP_TextInfo textInfo
        {
            get
            {
                Rect rect = rectTransform.rect;
                if (_info != null && !_infoStale && _infoAt == rect)
                    return _info;
                Font face = Face;
                if (face == null)
                    return _info ??= new TMP_TextInfo();
                ReadLetters(_text);
                Lay(face, rect.width);
                FillInfo(face, rect, FirstBaseline(face, rect), face.LineHeight * _size);
                return _info;
            }
        }

        private void FillInfo(Font face, Rect rect, float baseline, float step)
        {
            _info ??= new TMP_TextInfo();
            _infoStale = false;
            _infoAt = rect;
            if (_info.characterInfo.Length < _count)
                _info.characterInfo = new TMP_CharacterInfo[_count * 2];
            if (_info.lineInfo.Length < Rows.Count)
                _info.lineInfo = new TMP_LineInfo[Rows.Count * 2];
            _info.characterCount = _count;
            _info.lineCount = Rows.Count;
            int vertex = 0;
            for (int r = 0; r < Rows.Count; r++)
            {
                Row row = Rows[r];
                float start = StartOf(row, rect), at = baseline - r * step;
                _info.lineInfo[r] = new TMP_LineInfo
                {
                    firstCharacterIndex = row.First, characterCount = row.Count, width = row.Width, baseline = at,
                    ascender = at + face.Ascent * _size, descender = at + face.Descent * _size,
                };
                for (int i = row.First; i < row.First + row.Count; i++)
                {
                    ref Letter l = ref _letters[i];
                    bool seen = Inked(l.C);
                    _info.characterInfo[i] = new TMP_CharacterInfo
                    {
                        character = l.C, index = l.Index, lineNumber = r, isVisible = seen, vertexIndex = vertex,
                        origin = start + l.X, xAdvance = start + l.X + l.Advance,
                    };
                    if (seen)
                        vertex += 4;
                }
            }
        }
    }

    public sealed class TextMeshProUGUI : TMP_Text { }

    public static class TMP_TextUtilities
    {
        /// <summary>The line whose own height a point of the window is in, -1 for none.</summary>
        public static int FindIntersectingLine(TMP_Text text, Vector3 point, Camera camera)
        {
            Vector2 local = text.rectTransform.InverseTransformPoint(point);
            TMP_TextInfo info = text.textInfo;
            for (int i = 0; i < info.lineCount; i++)
                if (local.y < info.lineInfo[i].ascender && local.y > info.lineInfo[i].descender)
                    return i;
            return -1;
        }
    }

    /// <summary>
    /// Text to be read, chosen from and copied: what the CODE tab shows its listing in. The page's own editor is where code is
    /// typed, so nothing typed reaches this one.
    /// </summary>
    public sealed class TMP_InputField : Selectable, IPointerClickHandler, IDragHandler, IScrollHandler, IDeselectHandler
    {
        public enum LineType { SingleLine, MultiLineSubmit, MultiLineNewline }

        private string _text = "";
        private int _anchor, _focus;
        private float _scroll;
        private bool _selecting;
        private readonly List<Image> _bands = new List<Image>();

        public RectTransform textViewport { get; set; }
        public TMP_Text textComponent { get; set; }
        public LineType lineType { get; set; }
        public bool readOnly { get; set; }
        public bool richText { get; set; }
        public bool onFocusSelectAll { get; set; } = true;
        public bool resetOnDeActivation { get; set; } = true;
        public bool restoreOriginalTextOnEscape { get; set; } = true;
        public float scrollSensitivity { get; set; } = 1f;
        public Color caretColor { get; set; }
        public bool customCaretColor { get; set; }
        public int caretWidth { get; set; } = 1;
        public Color selectionColor { get; set; }
        public Func<string, int, char, char> onValidateInput { get; set; }
        public UnityEvent<string> onValueChanged { get; } = new UnityEvent<string>();
        public UnityEvent<string> onEndEdit { get; } = new UnityEvent<string>();
        public bool isFocused { get; private set; }
        public bool wasCanceled { get; private set; }

        public string text { get => _text; set { SetTextWithoutNotify(value); onValueChanged.Invoke(_text); } }
        public int stringPosition { get => _focus; set => _anchor = _focus = Mathf.Clamp(value, 0, _text.Length); }
        public int selectionStringAnchorPosition { get => _anchor; set => _anchor = Mathf.Clamp(value, 0, _text.Length); }
        public int selectionStringFocusPosition { get => _focus; set => _focus = Mathf.Clamp(value, 0, _text.Length); }

        public void SetTextWithoutNotify(string to)
        {
            _text = to ?? "";
            _anchor = Math.Min(_anchor, _text.Length);
            _focus = Math.Min(_focus, _text.Length);
            if (textComponent != null)
                textComponent.text = _text;
        }

        public void ActivateInputField() { isFocused = true; wasCanceled = false; }

        public void DeactivateInputField()
        {
            if (!isFocused)
                return;
            isFocused = false;
            _selecting = false;
            onEndEdit.Invoke(_text);
        }

        public void OnDeselect(BaseEventData e) => DeactivateInputField();

        private int LetterAt(Vector2 screen)
        {
            Vector2 at = textComponent.rectTransform.InverseTransformPoint(screen);
            TMP_TextInfo info = textComponent.textInfo;
            if (info.lineCount == 0)
                return 0;
            int line = 0;
            while (line < info.lineCount - 1 && at.y < info.lineInfo[line].descender)
                line++;
            TMP_LineInfo row = info.lineInfo[line];
            for (int i = row.firstCharacterIndex; i < row.firstCharacterIndex + row.characterCount; i++)
            {
                TMP_CharacterInfo c = info.characterInfo[i];
                if (c.character == '\n' || at.x < (c.origin + c.xAdvance) / 2f)
                    return c.index;
            }
            return line == info.lineCount - 1 ? _text.Length : row.firstCharacterIndex;
        }

        public override void OnPointerDown(PointerEventData e)
        {
            base.OnPointerDown(e);
            if (e.button != PointerEventData.InputButton.Left)
                return;
            ActivateInputField();
            _anchor = _focus = LetterAt(e.position);
            _selecting = true;
            if (e.clickCount == 2)
            {
                bool Word(int i) => i >= 0 && i < _text.Length && (char.IsLetterOrDigit(_text[i]) || _text[i] == '_' || _text[i] == '$');
                while (Word(_anchor - 1))
                    _anchor--;
                while (Word(_focus))
                    _focus++;
                _selecting = false;
            }
        }

        public void OnPointerClick(PointerEventData e) { }

        public void OnDrag(PointerEventData e)
        {
            if (_selecting && e.button == PointerEventData.InputButton.Left)
                _focus = LetterAt(e.position);
        }

        public void OnScroll(PointerEventData e)
        {
            float whole = textComponent.preferredHeight, view = textViewport.rect.height;
            if (whole <= view)
                return;
            _scroll = Mathf.Clamp01(_scroll - e.scrollDelta.y * scrollSensitivity / Math.Max(1, textComponent.textInfo.lineCount));
            PlaceText(whole, view);
        }

        private void PlaceText(float whole, float view)
        {
            RectTransform rect = textComponent.rectTransform;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, Math.Max(0f, whole - view) * _scroll);
        }

        private void Update()
        {
            if (isFocused)
            {
                UnityEngine.InputSystem.Keyboard keys = UnityEngine.InputSystem.Keyboard.current;
                bool command = keys.ctrlKey.isPressed || keys.leftMetaKey.isPressed || keys.rightMetaKey.isPressed;
                if (keys.escapeKey.wasPressedThisFrame)
                {
                    wasCanceled = true;
                    DeactivateInputField();
                }
                else if (command && keys[UnityEngine.InputSystem.Key.A].wasPressedThisFrame)
                {
                    _anchor = 0;
                    _focus = _text.Length;
                }
                else if (command && keys[UnityEngine.InputSystem.Key.C].wasPressedThisFrame && _anchor != _focus)
                {
                    Engine.Host.Copy(_text.Substring(Math.Min(_anchor, _focus), Math.Abs(_anchor - _focus)));
                }
            }
        }

        private void LateUpdate()
        {
            float whole = textComponent.preferredHeight, view = textViewport.rect.height;
            PlaceText(whole, view);
            ShowSelection();
        }

        private void ShowSelection()
        {
            int shown = 0;
            if (isFocused && _anchor != _focus)
            {
                int from = Math.Min(_anchor, _focus), to = Math.Max(_anchor, _focus);
                TMP_TextInfo info = textComponent.textInfo;
                for (int r = 0; r < info.lineCount; r++)
                {
                    TMP_LineInfo row = info.lineInfo[r];
                    float left = float.NaN, right = 0f;
                    for (int i = row.firstCharacterIndex; i < row.firstCharacterIndex + row.characterCount; i++)
                    {
                        TMP_CharacterInfo c = info.characterInfo[i];
                        if (c.index < from || c.index >= to)
                            continue;
                        if (float.IsNaN(left))
                            left = c.origin;
                        right = Math.Max(c.xAdvance, left + 4f);
                    }
                    if (float.IsNaN(left))
                        continue;
                    if (shown == _bands.Count)
                    {
                        var made = new GameObject("selection", typeof(RectTransform)).AddComponent<Image>();
                        made.transform.SetParent(textComponent.transform.parent, false);
                        made.transform.SetSiblingIndex(textComponent.transform.GetSiblingIndex());
                        made.raycastTarget = false;
                        _bands.Add(made);
                    }
                    Image band = _bands[shown++];
                    band.color = selectionColor;
                    RectTransform text = textComponent.rectTransform, place = band.rectTransform;
                    place.anchorMin = place.anchorMax = new Vector2(0f, 1f);
                    place.pivot = new Vector2(0f, 1f);
                    Vector2 corner = new Vector2(text.rect.xMin, text.rect.yMax);
                    place.anchoredPosition = new Vector2(left - corner.x, row.ascender - corner.y + text.anchoredPosition.y);
                    place.sizeDelta = new Vector2(right - left, row.ascender - row.descender);
                    band.gameObject.SetActive(true);
                }
            }
            for (int i = shown; i < _bands.Count; i++)
                _bands[i].gameObject.SetActive(false);
        }
    }
}
