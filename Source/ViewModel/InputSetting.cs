using System;
using BitSorter.Board;
using BitSorter.SystemVerilog;
using BitSorter.SystemVerilog.Syntax;

namespace BitSorter.ViewModel
{
    /// <summary>
    /// What an input selected on the circuit is given at the moment shown, to be set there and then: a value holds over a
    /// stretch, from when the input last changed to when it changes next, and setting it sets the whole stretch. An input that
    /// never changes is set for the whole run, so a first circuit answers at once, wherever the playhead is.
    /// </summary>
    /// <remarks>
    /// The waves are for reading, not for changing an input (Ahmad's choice, 2026-11-11), and INPUTS, a table of every moment,
    /// is under the circuit; this is the one value, beside the input itself.
    /// </remarks>
    public sealed class InputSetting
    {
        private InputSetting(string port, int width, LogicVec? value, long from, long until)
        {
            Port = port;
            Width = width;
            Value = value;
            From = from;
            Until = until;
        }

        public string Port { get; }
        public int Width { get; }

        /// <summary>What it is given over the stretch; null, x, before anything is.</summary>
        public LogicVec? Value { get; }

        /// <summary>The stretch: from here, until <see cref="Until"/> -- <see cref="long.MaxValue"/> when it does not change again.</summary>
        public long From { get; }

        /// <inheritdoc cref="From"/>
        public long Until { get; }

        /// <summary>Whether <paramref name="time"/> is still in the stretch.</summary>
        public bool Holds(double time) => time >= From && time < Until;

        /// <summary>The value as it would be typed, as 4'b0101; empty for x from never being given one.</summary>
        public string Text => Inspector.Value(Value);

        /// <summary>Whether it is one bit, set to <paramref name="bit"/> now.</summary>
        public bool Is(bool bit) => Width == 1 && Value.HasValue && Value.Value[0] == (bit ? Logic4.One : Logic4.Zero);

        /// <summary>When the value holds, in words.</summary>
        public string When(string unit) =>
            From == 0 && Until == long.MaxValue ? "for the whole run"
            : Until == long.MaxValue ? "from " + Inspector.Time(From, unit) + " on"
            : "from " + Inspector.Time(From, unit) + " to " + Inspector.Time(Until, unit);

        /// <summary>
        /// The input <paramref name="part"/> is, at <paramref name="time"/>; null for a part that is no input of the top module,
        /// for a clock, whose values are its period's, and where the stimulus drives nothing: in an exercise, or under a
        /// written testbench.
        /// </summary>
        public static InputSetting Of(Project project, string module, int part, double time)
        {
            if (project?.Stimulus == null || project.Bench != null || project.Settings?.Exercise != null || module != project.Top)
                return null;
            if (!(project.Find(module)?.FindPart(part) is PortPart port) || port.Direction != PortDirection.Input ||
                Inspector.ClockOf(project.Stimulus, port.Name) != null)
                return null;

            long at = time > 0.0 ? (long)Math.Floor(time) : 0L;
            (long from, long until) = StimulusEdits.StretchAt(project.Stimulus, port.Name, at);
            return new InputSetting(port.Name, port.Width, StimulusEdits.ValueAt(project.Stimulus, port.Name, at), from, until);
        }

        /// <summary>The value typed for it, as 4'b0101, 8'hFF or 5; null, with why, for no value of its width.</summary>
        public LogicVec? Read(string text, out string refusal) =>
            Breakpoints.TryParseValue(text, Width, out LogicVec value, out refusal) ? value : (LogicVec?)null;
    }
}
