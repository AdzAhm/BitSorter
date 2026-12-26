using System.Collections.Generic;
using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// SAMPLES on the start page (2026-12-26): a card each, the sample's own circuit drawn small on it in the values its run
    /// gives its wires, over its name. It was ten names in a column, which said nothing of what any of them is.
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>The name of a card's drawing.</summary>
        public const string SamplePictureName = "picture";

        /// <summary>Each sample's picture by its name, made once: a change of look draws it again in the look's colours.</summary>
        private static readonly Dictionary<string, SamplePicture> SamplePictures = new Dictionary<string, SamplePicture>();

        private readonly List<(int Sample, DrawnSheet Picture)> _sampleCards = new List<(int, DrawnSheet)>();

        /// <summary>The room between two cards, and in a card round its drawing.</summary>
        private const float SampleGap = 12f, SamplePad = 12f;

        private void BuildStartSamples(VisualElement column, SchematicPalette palette)
        {
            _sampleCards.Clear();
            VisualElement row = null;
            int across = _homeLook.SamplesAcross;
            float width = (_homeLook.SamplesWidth - (across - 1) * SampleGap) / across;
            float words = UiTheme.SizeOf(_homeLook.CardWords) * 1.7f;
            for (int i = 0; i < WorkbenchSamples.All.Count; i++)
            {
                if (IsProcessor(WorkbenchSamples.All[i].Name))
                    continue;   // a card of its own, under RISC-V PROCESSORS (Part 15h-6c)
                int place = _sampleCards.Count % across;
                if (place == 0)
                {
                    row = new VisualElement { name = "row", pickingMode = PickingMode.Ignore };
                    row.style.flexDirection = FlexDirection.Row;
                    row.style.flexShrink = 0f;
                    row.style.marginBottom = SampleGap;
                    column.Add(row);
                }
                int chip = i + 1;
                string name = WorkbenchSamples.All[i].Name;
                ShellButton card = ShellTheme.Button(SampleItem(i), "", palette, () => ShowSample(chip));
                card.text = UiTheme.Shortened(name.ToUpperInvariant(), width - 2f * SamplePad, _homeLook.CardWords);
                ShellTheme.Text(card, _homeLook.CardWords, palette.Text, TextAnchor.LowerCenter);
                card.style.width = width;
                card.style.height = _homeLook.CardHeight;
                card.style.flexShrink = 0f;
                card.style.paddingBottom = 6f;
                card.style.marginLeft = place == 0 ? 0f : SampleGap;

                var picture = new DrawnSheet(SamplePictureName, (painter, wide, tall) =>
                {
                    if (SamplePictures.TryGetValue(name, out SamplePicture made))
                        CircuitPainter.Circuit(painter, wide, tall, made.Layout, made.Values, palette);
                });
                picture.style.left = picture.style.right = picture.style.top = SamplePad;
                picture.style.bottom = words + 6f;
                card.Add(picture);
                row.Add(card);
                _sampleCards.Add((i, picture));
            }
        }

        /// <summary>The next sample with no picture yet, one a frame while the start page is up: all ten at once held a browser's page up.</summary>
        private void TickSamplePictures()
        {
            foreach ((int sample, DrawnSheet picture) in _sampleCards)
            {
                string name = WorkbenchSamples.All[sample].Name;
                if (SamplePictures.ContainsKey(name))
                    continue;
                SamplePictures[name] = SamplePicture.Of(WorkbenchSamples.All[sample].Build());
                picture.MarkDirtyRepaint();
                return;
            }
        }
    }
}
