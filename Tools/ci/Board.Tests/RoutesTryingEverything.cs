using System;
using System.Collections.Generic;

namespace BitSorter.Board.Tests
{
    /// <summary>
    /// <see cref="WireGeometry.Avoiding"/> as it was until it asked how far a route could reach (2026-12-24): every column and
    /// every height tried, all of them sorted, and the first that is clear taken. Kept to hold the search that replaced it to the
    /// same route (<see cref="RouteSearchTests"/>).
    /// </summary>
    internal static class RoutesTryingEverything
    {
        public static List<Point> Avoiding(Point a, Facing? fa, Point b, Facing? fb, WireObstacles around, ICollection<int> own) =>
            Avoiding(a, fa, b, fb, around.RunsAlongAnother, around.Clear, own);

        public static List<Point> Avoiding(Point a, Facing? fa, Point b, Facing? fb, Func<IReadOnlyList<Point>, ICollection<int>, bool> runsAlongAnother,
            Func<IReadOnlyList<Point>, ICollection<int>, bool> clear, ICollection<int> own)
        {
            List<Point> route = WireGeometry.Orthogonal(a, fa, b, fb);
            if (!runsAlongAnother(route, own))
                return route;

            Point s = Out(a, fa), e = Out(b, fb);
            var tries = new List<(bool Across, double At, int Corners, double Length, double Off)>();
            double middle = Snap((s.X + e.X) / 2);
            for (double m = Snap(Math.Min(s.X, e.X) - WireGeometry.SearchReach); m <= Math.Max(s.X, e.X) + WireGeometry.SearchReach + 1e-9; m += 0.25)
                Try(true, m, Math.Abs(m - middle));
            middle = Snap((s.Y + e.Y) / 2);
            for (double m = Snap(Math.Min(s.Y, e.Y) - WireGeometry.SearchReach); m <= Math.Max(s.Y, e.Y) + WireGeometry.SearchReach + 1e-9; m += 0.25)
                Try(false, m, Math.Abs(m - middle));

            tries.Sort((p, q) =>
            {
                int byCorners = p.Corners.CompareTo(q.Corners);
                if (byCorners != 0)
                    return byCorners;
                int byLength = p.Length.CompareTo(q.Length);
                return byLength != 0 ? byLength : p.Off.CompareTo(q.Off);
            });
            foreach ((bool Across, double At, int Corners, double Length, double Off) tried in tries)
            {
                List<Point> tidy = Made(tried.Across, tried.At);
                if (clear(tidy, own))
                    return tidy;
            }
            return route;

            List<Point> Made(bool across, double at) => WireGeometry.Tidy(new List<Point>
            {
                a, s, across ? new Point(at, s.Y) : new Point(s.X, at), across ? new Point(at, e.Y) : new Point(e.X, at), e, b,
            });

            void Try(bool across, double at, double off)
            {
                List<Point> tidy = Made(across, at);
                if (tidy.Count >= 2 && Ends(tidy[0], tidy[1], fa) && Ends(tidy[tidy.Count - 1], tidy[tidy.Count - 2], fb))
                    tries.Add((across, at, tidy.Count - 2, WireGeometry.Length(tidy), off));
            }
        }

        private static Point Out(Point pin, Facing? facing)
        {
            if (facing == null)
                return pin;
            Point step = PartGeometry.Step(facing.Value);
            return new Point(pin.X + step.X * WireGeometry.Stub, pin.Y + step.Y * WireGeometry.Stub);
        }

        private static bool Ends(Point end, Point next, Facing? facing)
        {
            double dx = next.X - end.X, dy = next.Y - end.Y;
            if (facing == null)
                return Math.Abs(dx) < 1e-9;
            Point step = PartGeometry.Step(facing.Value);
            return dx * step.X + dy * step.Y > 1e-9 && Math.Abs(dx * step.Y - dy * step.X) < 1e-9;
        }

        private static double Snap(double value) => Math.Round(value * 4) / 4;
    }
}
