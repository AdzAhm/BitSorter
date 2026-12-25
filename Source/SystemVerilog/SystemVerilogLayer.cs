namespace BitSorter.SystemVerilog
{
    /// <summary>
    /// The SystemVerilog layer of BitSorter 5.0: the language's 4-state values, and its lexer, parser,
    /// syntax tree and printer.
    /// </summary>
    /// <remarks>
    /// The bottom of four pure layers -- SystemVerilog, then <c>BitSorter.Sim</c>, <c>BitSorter.Board</c>
    /// and <c>BitSorter.ViewModel</c> -- and nothing here may refer to any of the other three. That
    /// direction, and the rest of the rules below, are written out in Docs/architecture-5.md and held
    /// by Tools/ci/Repo.Tests.
    ///
    /// Pure C# 9 with no engine references, no reflection, no threads and no file access of its own,
    /// so it runs unchanged under .NET on a computer and as WebAssembly in a browser. Tools/ci builds it
    /// against netstandard2.1, which keeps out what a browser build could not have.
    /// </remarks>
    public static class SystemVerilogLayer
    {
        /// <summary>The layer's name, as Docs/architecture-5.md uses it.</summary>
        public const string Name = "SystemVerilog";
    }
}
