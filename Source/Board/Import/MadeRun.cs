using System;
using System.Collections.Generic;
using BitSorter.Sim;
using BitSorter.SystemVerilog.Syntax;

namespace BitSorter.Board
{
    /// <summary>
    /// The run an import made to find where its testbench stops, kept so that opening the project shows it rather than
    /// making it a second time.
    /// </summary>
    /// <remarks>
    /// Kept only where it is the run opening would make: standing exactly at the end the project is shown to. A testbench
    /// that ran out of things to do is shown to its last change and a tenth more, and its run stands far past that, so it is
    /// made again. **Shown only for the project it is a run of** (<see cref="IsOf"/>): what opens is read back from the save.
    /// </remarks>
    public sealed class MadeRun
    {
        private readonly CompiledProject _compiled;
        private readonly IReadOnlyList<ProjectFile> _files;

        internal MadeRun(SimSession session, RunStatus ended, CompiledProject compiled, IReadOnlyList<ProjectFile> files)
        {
            Session = session;
            Ended = ended;
            _compiled = compiled;
            _files = files;
        }

        /// <summary>The run, standing at its end.</summary>
        public SimSession Session { get; }

        /// <summary>How it got there: what a run made a slice at a time to the same end would have ended as.</summary>
        public RunStatus Ended { get; }

        /// <summary>
        /// Whether this is the run of <paramref name="project"/>, compiled as <paramref name="compiled"/>, to
        /// <paramref name="end"/>: the same code, the same values for its testbench's parameters, the same files to read.
        /// </summary>
        public bool IsOf(Project project, CompiledProject compiled, long end)
        {
            if (Session.Reached != end || compiled.Top != _compiled.Top || compiled.TopParameters.Count != _compiled.TopParameters.Count
                || project.Files.Count != _files.Count)
                return false;
            foreach (KeyValuePair<string, Expression> given in compiled.TopParameters)
                if (!_compiled.TopParameters.TryGetValue(given.Key, out Expression had) || Printer.Print(given.Value) != Printer.Print(had))
                    return false;
            for (int i = 0; i < _files.Count; i++)
                if (project.Files[i].Name != _files[i].Name || !string.Equals(project.Files[i].Text ?? "", _files[i].Text ?? "", StringComparison.Ordinal))
                    return false;
            return Printer.Print(compiled.Tree) == Printer.Print(_compiled.Tree);
        }
    }
}
