using System;
using System.Collections.Generic;
using BitSorter.Board;
using BitSorter.SystemVerilog;

namespace BitSorter.ViewModel
{
    /// <summary>
    /// A document as a small picture shows it: its drawing, and the value every wire of it holds at one moment of its run. The
    /// start page's sample cards are drawn from it, so what a card shows is what opening the sample shows.
    /// </summary>
    public sealed class SamplePicture
    {
        private SamplePicture(SchematicLayout layout, LogicVec[] values)
        {
            Layout = layout;
            Values = values;
        }

        public SchematicLayout Layout { get; }

        /// <summary>The value of each of <see cref="SchematicLayout.Nets"/>, in their order.</summary>
        public IReadOnlyList<LogicVec> Values { get; }

        /// <summary>
        /// How far through the run the moment is: past the middle, where a clocked design is out of reset and has moved on from
        /// where it starts.
        /// </summary>
        private const double Moment = 0.6;

        /// <summary>The picture of <paramref name="project"/>, its whole run made for it: no work for a processor's run, in a frame.</summary>
        public static SamplePicture Of(Project project)
        {
            var session = new WorkbenchSession(project ?? throw new ArgumentNullException(nameof(project)), () => 0);
            session.Finish();
            WorkbenchModel model = session.Run.Model;
            model.Seek(Math.Floor(model.End * Moment));
            var values = new LogicVec[model.Layout.Nets.Count];
            for (int net = 0; net < values.Length; net++)
                values[net] = model.NetValue(net);
            return new SamplePicture(model.Layout, values);
        }
    }
}
