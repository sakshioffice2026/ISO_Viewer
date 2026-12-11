namespace ISO_Viewer.Business.GA
{
    /// <summary>
    /// Projects 3D line geometry into PLAN, FRONT, SIDE and ISO views.
    /// </summary>
    public sealed class ProjectionEngine
    {
        private static readonly double Cos30 = Math.Cos(30.0 * Math.PI / 180.0);
        private static readonly double Sin30 = Math.Sin(30.0 * Math.PI / 180.0);

        /// <summary>Isometric projection, Z up. All three axes are drawn at true length.</summary>
        public static Vec2 IsoPoint(Vec3 p)
        {
            var u = (p.X - p.Y) * Cos30;
            var v = p.Z + (p.X + p.Y) * Sin30;
            return new Vec2(u, v);
        }

        private static (int AxisX, int AxisY) AxesOf(GaView view)
        {
            return view switch
            {
                GaView.Plan => (0, 1),
                GaView.Front => (0, 2),
                GaView.Side => (1, 2),
                _ => throw new ArgumentException("Invalid view. Use PLAN, FRONT, SIDE or ISO.")
            };
        }

        public Dictionary<string, ProjectedLine> Project(
            Dictionary<string, LineGeometry> lineGeometry,
            GaView view)
        {
            var result = new Dictionary<string, ProjectedLine>();

            var axes = view == GaView.Iso ? (0, 0) : AxesOf(view);

            foreach (var (lineNumber, data) in lineGeometry)
            {
                var vertices2d = new List<Vec2>(data.Vertices.Count);

                foreach (var p in data.Vertices)
                {
                    if (view == GaView.Iso)
                        vertices2d.Add(IsoPoint(p));
                    else
                        vertices2d.Add(new Vec2(p[axes.Item1], p[axes.Item2]));
                }

                var edges = new List<Edge2>(data.Edges.Count);

                foreach (var (a, b) in data.Edges)
                {
                    if (a < 0 || b < 0 || a >= vertices2d.Count || b >= vertices2d.Count)
                        continue;

                    edges.Add(new Edge2(vertices2d[a], vertices2d[b]));
                }

                result[lineNumber] = new ProjectedLine
                {
                    LineNumber = lineNumber,
                    View = view,
                    Vertices = vertices2d,
                    Edges = edges,
                    Bounds = CalculateBounds(vertices2d)
                };
            }

            return result;
        }

        public static Bounds2? CalculateBounds(List<Vec2> vertices)
        {
            if (vertices == null || vertices.Count == 0)
                return null;

            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;

            foreach (var v in vertices)
            {
                if (v.X < minX) minX = v.X;
                if (v.Y < minY) minY = v.Y;
                if (v.X > maxX) maxX = v.X;
                if (v.Y > maxY) maxY = v.Y;
            }

            return new Bounds2
            {
                MinX = minX,
                MinY = minY,
                MaxX = maxX,
                MaxY = maxY
            };
        }

        public Dictionary<GaView, Dictionary<string, ProjectedLine>> GenerateAllViews(
            Dictionary<string, LineGeometry> lineGeometry)
        {
            return new Dictionary<GaView, Dictionary<string, ProjectedLine>>
            {
                [GaView.Plan] = Project(lineGeometry, GaView.Plan),
                [GaView.Front] = Project(lineGeometry, GaView.Front),
                [GaView.Side] = Project(lineGeometry, GaView.Side),
                [GaView.Iso] = Project(lineGeometry, GaView.Iso)
            };
        }
    }
}