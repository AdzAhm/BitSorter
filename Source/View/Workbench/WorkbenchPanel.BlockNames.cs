using System;
using System.Collections.Generic;
using BitSorter.Board;
using BitSorter.ViewModel;
using TMPro;
using UnityEngine;

namespace BitSorter.View
{
    /// <summary>
    /// A block seen from afar: once its pins' names are too small to read, they and the name over it give way to one name
    /// inside it, the same size on the screen whatever the zoom. A pipelined processor fitted in a laptop's window had every
    /// word of it two pixels tall.
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>The least height a pin's name may have on the screen, in the interface's units, before the block's own stands for it.</summary>
        private const float LeastWord = 6f;

        private readonly List<(RectTransform Words, TextMeshProUGUI Name, float Room, float Wide)> _blockNames =
            new List<(RectTransform, TextMeshProUGUI, float, float)>();

        /// <summary>Where a block's small words go; its name for afar is made beside them.</summary>
        private RectTransform BlockWords(PartLayout part, SchematicPalette palette)
        {
            RectTransform words = UiTheme.Rect("words", _schematic);
            TopLeft(words, Vector2.zero, Vector2.zero);
            Rect bounds = StageBounds(part);
            TextMeshProUGUI name = StageLabel(_schematic, FarName(part), bounds.center, UiType.Micro, palette.Text, TextAlignmentOptions.Center, bounds.width);
            bool turned = bounds.height > 0f && Mathf.Abs((part.ToStage(1, 0) - part.ToStage(0, 0)).x) < 0.5f * part.Cell;
            float room = turned ? bounds.width : (float)(2 * SymbolGeometry.BlockBodyHalf(part)) * part.Cell;
            _blockNames.Add((words, name, room, name.preferredWidth));
            return words;
        }

        /// <summary>
        /// What a block is called from afar: its module, without the beginning every module drawn here shares -- pcpu_decode is
        /// decode -- or, for a module used more than once, which of them it is.
        /// </summary>
        private string FarName(PartLayout part)
        {
            string shared = null;
            int same = 0;
            foreach (PartLayout other in _model.Layout.Parts)
            {
                if (other.Symbol != PartSymbol.Block)
                    continue;
                if (other.Name == part.Name)
                    same++;
                int n = 0;
                shared ??= other.Name;
                while (n < shared.Length && n < other.Name.Length && shared[n] == other.Name[n])
                    n++;
                shared = shared.Substring(0, n);
            }
            if (same > 1 && part.Part is BlockPart { Name: { Length: > 0 } own })
                return own;
            int cut = shared == null ? 0 : shared.LastIndexOf('_') + 1;
            return cut < part.Name.Length ? part.Name.Substring(cut) : part.Name;
        }

        /// <summary>Each block's words or its one name, as the zoom has them; a name with no room for it leaves the words as they were.</summary>
        private void SizeBlockNames()
        {
            float zoom = _viewState.Zoom;
            bool far = UiTheme.SizeOf(UiType.Micro) * zoom < LeastWord;
            foreach ((RectTransform words, TextMeshProUGUI name, float room, float wide) in _blockNames)
            {
                bool one = far && wide <= room * zoom;
                if (words.gameObject.activeSelf == one)
                    words.gameObject.SetActive(!one);
                if (name.gameObject.activeSelf != one)
                    name.gameObject.SetActive(one);
                if (one)
                    name.rectTransform.localScale = new Vector3(1f / zoom, 1f / zoom, 1f);
            }
        }
    }
}
