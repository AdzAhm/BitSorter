using System;
using BitSorter.ViewModel;
using UnityEngine;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// What the header's name of what is open lists: the student's circuit, their others, and every sample, the one shown
    /// marked. S still steps through the same, one a press.
    /// </summary>
    public sealed class SampleMenu : WaveMenu
    {
        /// <summary>The menu's name, and OPEN ANOTHER CIRCUIT's; an item's is <see cref="ItemName"/>.</summary>
        public const string RootName = "Workbench sample menu", OtherItem = RootName + " other";

        private const float ItemWidth = 340f;

        private readonly ShellButton[] _items = new ShellButton[WorkbenchSamples.Chip.Count];

        /// <summary>The name of the item showing <paramref name="sample"/>, a place in <see cref="WorkbenchSamples.Chip"/>.</summary>
        public static string ItemName(int sample) => RootName + " " + sample.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The menu, shut: a sample chosen calls <paramref name="show"/> with its place, OPEN ANOTHER CIRCUIT <paramref name="other"/>.</summary>
        public static SampleMenu Build(ShellPanel shell, Transform owner, SchematicPalette palette, Action<int> show, Action other)
        {
            SampleMenu menu = Make<SampleMenu>(shell, owner, RootName, palette, ItemWidth);
            for (int i = 0; i < menu._items.Length; i++)
            {
                int sample = i;
                menu._items[i] = menu.Item(ItemName(i), "", () => show(sample), breakBefore: i == 1);
                if (i == 0)
                    menu.Item(OtherItem, "OPEN ANOTHER CIRCUIT", other);
            }
            return menu;
        }

        /// <summary>Puts it up at <paramref name="screenPoint"/>: <paramref name="own"/> the circuit's name, <paramref name="shown"/> what is on screen.</summary>
        public void Open(Vector2 screenPoint, string own, int shown)
        {
            for (int i = 0; i < _items.Length; i++)
            {
                _items[i].text = i == 0 ? own : "SAMPLE: " + WorkbenchSamples.Chip[i].Name.ToUpperInvariant();
                ShellTheme.MarkChosen(_items[i], i == shown, Palette);
            }
            Show(screenPoint);
        }
    }
}
