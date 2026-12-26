using System;
using System.Collections.Generic;
using BitSorter.SystemVerilog.Syntax;

namespace BitSorter.Board
{
    /// <summary>
    /// A drawn module: its parts, the wires between them, and beside them how they are drawn. Its ports
    /// are its <see cref="PortPart"/>s, inputs first, as the course writes a header. Or a written one
    /// (Part 12d): its <see cref="Source"/>, and nothing drawn.
    /// </summary>
    public sealed record Module
    {
        public string Name { get; init; }
        public string Comment { get; init; }

        /// <summary>
        /// The module written as SystemVerilog, or null for a drawn one (Part 12d). A written module has no parts and no
        /// wires: a block of it takes its pins from its header (<see cref="WrittenModules"/>), and it is compiled as written.
        /// </summary>
        public string Source { get; init; }

        public bool IsWritten => Source != null;

        /// <summary>
        /// The course's homework file the module was imported from (Part 13e), when it said where the student's code goes:
        /// EXPORT FOR SUBMISSION hands it back as given, the student's code between its markers. Null for none.
        /// </summary>
        public ModuleTemplate Template { get; init; }
        public IReadOnlyList<Part> Parts { get; init; } = Array.Empty<Part>();
        public IReadOnlyList<Wire> Wires { get; init; } = Array.Empty<Wire>();
        public Layout Layout { get; init; } = Layout.Empty;

        /// <summary>The next id to give a part or a wire: they share one count, and an id is never given twice.</summary>
        public int NextId { get; init; } = 1;

        /// <summary>
        /// For a written module, where parts of the drawing of its code were put by hand (Part 15h-4f): each part's placement
        /// by a key that names it as the code does -- <c>port:a</c>, <c>inst:u</c>, <c>reg:state</c>, <c>sig:next</c> -- or,
        /// for one the code names nothing, by its kind and its place among them (<c>cell:OperatorPart:3</c>). The code is
        /// untouched; the drawing puts these parts here and lays out the rest round them. Empty for none.
        /// </summary>
        public IReadOnlyDictionary<string, Placement> Arrangement { get; init; } = NoArrangement;

        private static readonly IReadOnlyDictionary<string, Placement> NoArrangement = new Dictionary<string, Placement>();

        /// <summary>The code <see cref="Arrangement"/> was made against: its numbered keys are dropped once the code is other.</summary>
        public string ArrangedFor { get; init; }

        // The lookups below are asked many times a frame, and walk their lists by index: foreach over the interface is an
        // enumerator Mono and IL2CPP make on the heap, 32 to 40 bytes a lookup (Part 16e, LookupCostTests).

        public Part FindPart(int id)
        {
            IReadOnlyList<Part> parts = Parts;
            if (parts.Count > Few)
            {
                if (!ReferenceEquals(_byId.Of, parts))
                    _byId = new PartsById(parts);
                return _byId.Find(id);
            }
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].Id == id)
                    return parts[i];
            return null;
        }

        private const int Few = 32;

        private PartsById _byId;

        /// <summary>
        /// A big module's parts by their ids, made when first asked: every wire of a drawing asks for the parts at its ends, and
        /// walking the list for each was 0.9 s of opening 6,400 gates in a browser (2026-12-26). It is no part of the module:
        /// any two are equal, so two modules are as they were.
        /// </summary>
        private readonly struct PartsById : IEquatable<PartsById>
        {
            public readonly IReadOnlyList<Part> Of;
            private readonly Dictionary<int, Part> _parts;

            public PartsById(IReadOnlyList<Part> parts)
            {
                Of = parts;
                _parts = new Dictionary<int, Part>(parts.Count);
                for (int i = parts.Count - 1; i >= 0; i--)
                    _parts[parts[i].Id] = parts[i];   // of two under one id, which a damaged save can have, the first
            }

            public Part Find(int id) => _parts.TryGetValue(id, out Part part) ? part : null;

            public bool Equals(PartsById other) => true;
            public override bool Equals(object obj) => obj is PartsById;
            public override int GetHashCode() => 0;
        }

        public Part FindPart(string name)
        {
            IReadOnlyList<Part> parts = Parts;
            for (int i = 0; i < parts.Count; i++)
                if (string.Equals(parts[i].Name, name, StringComparison.Ordinal))
                    return parts[i];
            return null;
        }

        public Wire FindWire(int id)
        {
            IReadOnlyList<Wire> wires = Wires;
            for (int i = 0; i < wires.Count; i++)
                if (wires[i].Id == id)
                    return wires[i];
            return null;
        }

        /// <summary>The ports, inputs first and then outputs, each in the order they were placed.</summary>
        public IReadOnlyList<PortPart> Ports
        {
            get
            {
                var ports = new List<PortPart>();
                foreach (PortDirection direction in new[] { PortDirection.Input, PortDirection.Output })
                    foreach (Part part in Parts)
                        if (part is PortPart port && port.Direction == direction)
                            ports.Add(port);
                return ports;
            }
        }
    }

    /// <summary>A course template a module came from (Part 13e): the file's bare name, and every character of it as given.</summary>
    public sealed record ModuleTemplate
    {
        public string File { get; init; }
        public string Text { get; init; } = "";

        /// <summary>
        /// The module's own text as the import first made it of the file (<see cref="Module.Source"/>), the student's code
        /// checked against outside the markers: the import moves an include and drops a <c>`timescale</c>, as it does again
        /// nowhere, so the file's own text is not what the module was given.
        /// </summary>
        public string Given { get; init; } = "";
    }

    /// <summary>One of a project's other files: an include or a memory image, by a bare name, and its text.</summary>
    public sealed record ProjectFile
    {
        public string Name { get; init; }
        public string Text { get; init; } = "";
    }

    public sealed record ProjectSettings
    {
        /// <summary>
        /// The unit time is counted in, one of <see cref="SystemVerilog.TimeUnits.All"/>; time itself is a
        /// whole number of them (invariant 7), so changing it relabels time and rescales nothing.
        /// </summary>
        public string TimeUnit { get; init; } = SystemVerilog.TimeUnits.Default;

        /// <summary>
        /// The rise and fall a newly placed gate takes, as the course's cells default to -- under a gate library
        /// (<see cref="Library"/>), its cell's instead -- and what COURSE CELLS starts every cell at.
        /// </summary>
        public long DefaultGateDelay { get; init; } = 1;

        /// <summary>
        /// The gate library the design is held to (Part 14d): the gates it may be built of and their delays, constants or
        /// none, and a budget of gates. Null for none: any gate, at any delay.
        /// </summary>
        public GateLibrary Library { get; init; }

        /// <summary>
        /// The exercise this document answers, by its id, or null for a circuit of the student's own (Part 15d). Its test,
        /// its library, its top and the blocks it stocks are then the exercise's, and no edit changes them
        /// (<see cref="BoardEditor"/>).
        /// </summary>
        public string Exercise { get; init; }

        /// <summary>What a register placed starts at: an exercise's <c>registerStart</c>, or null for x (Part 15d).</summary>
        public SystemVerilog.LogicVec? RegisterStart { get; init; }

        /// <summary>
        /// What the testbench's own parameters are given, by name (Part 15h-6c): a processor's PROGRAM, an enum member as the
        /// code names it -- <c>FIBONACCI</c> -- or a number, as a simulator's command line gives one. Null for none, each
        /// taking what its declaration gives it. Kept with the project, so it opens on the program last chosen
        /// (<see cref="BenchChoices"/>).
        /// </summary>
        public IReadOnlyDictionary<string, string> BenchParameters { get; init; }
    }

    /// <summary>
    /// A whole document: its modules, which one is the design, and the stimulus its testbench is made
    /// from. Immutable, like everything under it: <see cref="BoardEditor"/> makes a new one for every
    /// edit, sharing whatever the edit did not touch.
    /// </summary>
    public sealed record Project
    {
        public string Name { get; init; }
        public IReadOnlyList<Module> Modules { get; init; } = Array.Empty<Module>();

        /// <summary>The module that is the design; the testbench, when there is a stimulus, instantiates it.</summary>
        public string Top { get; init; }

        /// <summary>What drives the top module's inputs, or null for none.</summary>
        public Stimulus Stimulus { get; init; }

        /// <summary>
        /// A written module that is the testbench (Part 13b): the course's own, imported, run as written instead of one
        /// made from <see cref="Stimulus"/>. It instantiates <see cref="Top"/>; null when the stimulus drives the design.
        /// While there is one, the stimulus holds only its <see cref="Stimulus.End"/> -- where the run is shown to -- and
        /// no tracks: the bench drives the inputs.
        /// </summary>
        public string Bench { get; init; }

        public ProjectSettings Settings { get; init; } = new ProjectSettings();

        /// <summary>
        /// The project's other files (Part 13b): what a written module <c>`include</c>s and the memory images
        /// <c>$readmemh</c> reads, each by a bare name, as the course keeps them beside its sources.
        /// </summary>
        public IReadOnlyList<ProjectFile> Files { get; init; } = Array.Empty<ProjectFile>();

        /// <summary>
        /// The module called <paramref name="name"/>, or null. Asked dozens of times a frame -- the module shown, whether it is
        /// written -- so it walks the list by index, never through an enumerator Mono and IL2CPP would make on the heap.
        /// </summary>
        public Module Find(string name)
        {
            IReadOnlyList<Module> modules = Modules;
            for (int i = 0; i < modules.Count; i++)
                if (string.Equals(modules[i].Name, name, StringComparison.Ordinal))
                    return modules[i];
            return null;
        }

        public Module TopModule => Find(Top);

        /// <summary>The project with <paramref name="module"/> in place of the module of the same name, or added at the end.</summary>
        public Project WithModule(Module module)
        {
            var modules = new List<Module>(Modules.Count + 1);
            bool replaced = false;
            foreach (Module m in Modules)
            {
                if (!replaced && string.Equals(m.Name, module.Name, StringComparison.Ordinal))
                {
                    modules.Add(module);
                    replaced = true;
                }
                else
                {
                    modules.Add(m);
                }
            }

            if (!replaced)
                modules.Add(module);

            return this with { Modules = modules };
        }

        /// <summary>A new project: one empty module of the same name, which is the top.</summary>
        public static Project New(string name) => new Project
        {
            Name = name,
            Modules = new[] { new Module { Name = name } },
            Top = name,
        };
    }
}
