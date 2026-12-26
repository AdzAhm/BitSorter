using System;
using System.Collections.Generic;
using BitSorter.SystemVerilog.Syntax;

namespace BitSorter.Board
{
    /// <summary>
    /// TIDY on a drawn circuit (Part 15h-4f, asked 2026-10-29: "will it also have auto tidy up button?"): its parts laid out
    /// as the drawing of code is (<see cref="LayeredLayout"/>) -- the inputs on the left, each part a column past what feeds
    /// it, the outputs on the right, a register after the logic that gives it its next value -- every part unturned, every
    /// wire's bends dropped back to its automatic route, and the whole kept where the circuit was. Layout only, so what the
    /// circuit does cannot change (ADR-7).
    /// </summary>
    /// <remarks>
    /// The middle of the parts' places is kept, moved by whole quarter cells, so a tidy circuit tidied again is the same --
    /// which is how <see cref="Same"/> can say there is nothing to tidy.
    /// </remarks>
    public static class Tidying
    {
        /// <summary>The layout TIDY gives <paramref name="module"/>, a drawn one, in <paramref name="project"/>.</summary>
        public static Layout Of(Project project, Module module)
        {
            IReadOnlyList<Part> parts = module.Parts;
            var index = new Dictionary<int, int>();
            var first = new HashSet<int>();
            var last = new HashSet<int>();
            var registers = new HashSet<int>();
            for (int i = 0; i < parts.Count; i++)
            {
                index[parts[i].Id] = i;
                if (parts[i] is PortPart port)
                    (port.Direction == PortDirection.Input ? first : last).Add(i);
                else if (parts[i] is RegisterPart)
                    registers.Add(i);
            }

            // What feeds what: every pin that drives a net, to every part reading it.
            var links = new List<LayoutLink>();
            var linkOf = new Dictionary<(PinRef, PinRef), int>();
            int which = -1;
            foreach (Net net in Netlist.Of(project, module).Nets)
            {
                which++;
                foreach (PinRef driver in net.Drivers)
                {
                    if (!index.TryGetValue(driver.Part, out int from))
                        continue;
                    foreach (PinRef pin in net.Pins)
                    {
                        if (pin.Part == driver.Part || !index.TryGetValue(pin.Part, out int to))
                            continue;
                        if (Drives(net, pin) && !net.IsInOut(pin))
                            continue;   // another driver of a bus, not a reader of it
                        linkOf[(driver, pin)] = links.Count;
                        links.Add(new LayoutLink(from, to, which, driver.Pin, pin.Pin));
                    }
                }
            }

            Placement[] placed = LayeredLayout.Arrange(project, parts, links, first, last, registers, out Point[][] ways);

            // Kept where the circuit was: the middle of the new places on the middle of the old.
            (double oldX, double oldY) = Middle(parts.Count, i => module.Layout.PlacementOf(parts[i].Id).Position);
            (double newX, double newY) = Middle(parts.Count, i => placed[i].Position);
            double dx = Snap(oldX - newX), dy = Snap(oldY - newY);
            var at = new Dictionary<int, Placement>();
            for (int i = 0; i < parts.Count; i++)
                at[parts[i].Id] = new Placement(new Point(placed[i].Position.X + dx, placed[i].Position.Y + dy));

            // Every wire on the way the layout left it, or its automatic route; a tap keeps where along the tapped wire it joins.
            var routes = new Dictionary<int, Route>();
            foreach (Wire wire in module.Wires)
                if (!wire.From.IsTap && !wire.To.IsTap)
                {
                    bool back = false;
                    if (!linkOf.TryGetValue((wire.From.Pin, wire.To.Pin), out int link))
                    {
                        back = linkOf.TryGetValue((wire.To.Pin, wire.From.Pin), out link);
                        if (!back)
                            continue;
                    }
                    if (ways[link] == null)
                        continue;
                    var way = new Point[ways[link].Length];
                    for (int i = 0; i < way.Length; i++)
                    {
                        Point p = ways[link][back ? way.Length - 1 - i : i];
                        way[i] = new Point(p.X + dx, p.Y + dy);
                    }
                    routes[wire.Id] = new Route { Laid = way };
                }
                else if ((wire.From.IsTap || wire.To.IsTap) && module.Layout.Routes.TryGetValue(wire.Id, out Route route))
                    routes[wire.Id] = new Route { TapAt = route.TapAt };

            return module.Layout with { Parts = at, Routes = routes };
        }

        /// <summary>
        /// Whether <paramref name="module"/> stands as TIDY would have it. One of more than <see cref="Many"/> parts is asked only
        /// whether every wire still lies as a layout gave it: laying out thousands of parts after each edit, to say whether a
        /// button shows, held every edit up.
        /// </summary>
        public static bool Is(Project project, Module module)
        {
            if (module.Parts.Count <= Many)
                return Same(Of(project, module), module.Layout);
            Dictionary<int, IReadOnlyList<Point>> laid = WireGeometry.LaidWays(project, module);
            foreach (Wire wire in module.Wires)
                if (!wire.From.IsTap && !wire.To.IsTap && !laid.ContainsKey(wire.Id))
                    return false;
            return true;
        }

        private const int Many = 1000;

        /// <summary>The route a wire with none of its own is drawn on: the automatic one.</summary>
        private static readonly Route Automatic = new Route();

        /// <summary>
        /// Whether two layouts put every part and wire in the same place -- the view's pan and zoom aside. A wire with no route
        /// kept is on the automatic route, as one whose route of no bends was kept by ROUTE AGAIN is: counted as two layouts,
        /// a tidy circuit routed again was untidy (the 16d sweep).
        /// </summary>
        public static bool Same(Layout a, Layout b)
        {
            if (a.Parts.Count != b.Parts.Count)
                return false;
            foreach (KeyValuePair<int, Placement> part in a.Parts)
                if (!b.Parts.TryGetValue(part.Key, out Placement other) || !other.Equals(part.Value))
                    return false;
            foreach (KeyValuePair<int, Route> route in a.Routes)
                if (!SameRoute(route.Value, b.Routes.TryGetValue(route.Key, out Route other) ? other : Automatic))
                    return false;
            foreach (KeyValuePair<int, Route> route in b.Routes)
                if (!a.Routes.ContainsKey(route.Key) && !SameRoute(route.Value, Automatic))
                    return false;
            return true;
        }

        private static bool SameRoute(Route a, Route b)
        {
            if (a.Smooth != b.Smooth || !a.TapAt.Equals(b.TapAt) || a.Bends.Count != b.Bends.Count)
                return false;
            for (int i = 0; i < a.Bends.Count; i++)
                if (!a.Bends[i].Equals(b.Bends[i]))
                    return false;
            return true;
        }

        private static bool Drives(Net net, PinRef pin)
        {
            foreach (PinRef driver in net.Drivers)
                if (driver.Equals(pin))
                    return true;
            return false;
        }

        /// <summary>The middle of the box round <paramref name="count"/> places.</summary>
        private static (double X, double Y) Middle(int count, Func<int, Point> place)
        {
            if (count == 0)
                return (0, 0);
            double left = double.MaxValue, right = double.MinValue, bottom = double.MaxValue, top = double.MinValue;
            for (int i = 0; i < count; i++)
            {
                Point p = place(i);
                left = Math.Min(left, p.X);
                right = Math.Max(right, p.X);
                bottom = Math.Min(bottom, p.Y);
                top = Math.Max(top, p.Y);
            }
            return ((left + right) / 2, (bottom + top) / 2);
        }

        private static double Snap(double value) => Math.Round(value * 4) / 4;
    }
}
