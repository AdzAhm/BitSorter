using BitSorter.ViewModel;
using UnityEngine;
using UnityEngine.UIElements;
using ShellButton = UnityEngine.UIElements.Button;

namespace BitSorter.View
{
    /// <summary>
    /// An input selected on the circuit is set beside it: 0 and 1 for a bit, a field for a bus, over the stretch of time the
    /// playhead is in (<see cref="InputSetting"/>). A new student had nowhere to look for it: the inspector sent them to the
    /// waves, which are for reading, and the INPUTS table asks for a moment and a row first (the council, 2026-12-25).
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>The control's pieces' names, which the tests look for.</summary>
        public const string InputZeroName = "Workbench input to 0", InputOneName = "Workbench input to 1",
            InputValueName = "Workbench input value", InputWhenName = "Workbench input when";

        private const float InputControlHeight = FieldLabelHeight + FieldHeight;

        private InputSetting _setting;
        private VisualElement _settingControl;
        private Label _settingWhen;
        private ShellButton _settingZero, _settingOne;
        private TextField _settingValue;

        /// <summary>The input the inspector offers to set now; null with none.</summary>
        public InputSetting InputSetting => _setting;

        /// <summary>The control for the part inspected, <paramref name="width"/> wide and <see cref="InputControlHeight"/> tall; null when it is no input to set.</summary>
        private VisualElement InputControl(int part, float width)
        {
            _setting = InputSetting.Of(_session.Project, _session.Module, part, _model.Time);
            _settingZero = _settingOne = null;
            _settingValue = null;
            if (_setting == null)
                return null;

            SchematicPalette palette = SchematicPalette.Current;
            var control = new VisualElement { name = "input value", pickingMode = PickingMode.Ignore };
            _settingWhen = ShellTheme.Label(InputWhenName, "", UiType.Micro, palette.TextDim);
            ShellTheme.Ellipsis(_settingWhen);
            ShellTheme.Place(_settingWhen, 0f, 0f, width, FieldLabelHeight);
            control.Add(_settingWhen);
            if (_setting.Width == 1)
            {
                float each = (width - FieldGap) * 0.5f;
                _settingZero = ShellTheme.Button(InputZeroName, "0", palette, () => SetSelectedInput("0"), UiType.Caption);
                _settingOne = ShellTheme.Button(InputOneName, "1", palette, () => SetSelectedInput("1"), UiType.Caption);
                ShellTheme.Place(_settingZero, 0f, FieldLabelHeight, each, FieldHeight);
                ShellTheme.Place(_settingOne, each + FieldGap, FieldLabelHeight, each, FieldHeight);
                control.Add(_settingZero);
                control.Add(_settingOne);
            }
            else
            {
                _settingValue = ShellTheme.Field(InputValueName, "a value, as 4'b0101 or 5", palette, SetSelectedInput, type: UiType.Caption);
                ShellTheme.Place(_settingValue, 0f, FieldLabelHeight, width, FieldHeight);
                control.Add(_settingValue);
            }

            ShowInputSetting();
            return control;
        }

        private void ShowInputSetting()
        {
            SchematicPalette palette = SchematicPalette.Current;
            string unit = _session.Project.Settings?.TimeUnit ?? BitSorter.SystemVerilog.TimeUnits.Default;
            _settingWhen.text = "VALUE " + _setting.When(unit).ToUpperInvariant().Replace(unit.ToUpperInvariant(), unit);
            if (_settingValue != null)
            {
                _settingValue.SetValueWithoutNotify(_setting.Text);
                return;
            }
            ShellTheme.MarkChosen(_settingZero, _setting.Is(false), palette);
            ShellTheme.MarkChosen(_settingOne, _setting.Is(true), palette);
        }

        /// <summary>The control kept to the playhead: read again only as it leaves the stretch shown, so a run playing makes nothing each frame.</summary>
        private void TickInputSetting()
        {
            if (_setting == null || _inspection == null || _model == null || _setting.Holds(_model.Time))
                return;
            if (_settingValue != null && ShellPanel.Typing)
                return;   // what is being typed is not taken away
            InputSetting now = InputSetting.Of(_session.Project, _session.Module, _inspection.Part, _model.Time);
            if (now == null)
                return;
            _setting = now;
            ShowInputSetting();
        }

        /// <summary>The input selected given what is typed or pressed, over the stretch its control shows.</summary>
        public void SetSelectedInput(string text)
        {
            if (_setting == null || _session == null || (_settingValue != null && text == _setting.Text))
                return;
            if (!(_setting.Read(text, out string refusal) is BitSorter.SystemVerilog.LogicVec value))
            {
                Notice(refusal);
                return;
            }
            Said(_session.SetInput(_setting, value));
        }
    }
}
