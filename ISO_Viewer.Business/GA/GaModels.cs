namespace ISO_Viewer.Business.GA
{
    // ------------------------------------------------------------------
    // basic math types
    // ------------------------------------------------------------------
    public readonly struct Vec3
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public Vec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);

        public double Dot(Vec3 o) => X * o.X + Y * o.Y + Z * o.Z;

        public Vec3 Cross(Vec3 o) => new(
            Y * o.Z - Z * o.Y,
            Z * o.X - X * o.Z,
            X * o.Y - Y * o.X);

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        public double this[int index] => index switch
        {
            0 => X,
            1 => Y,
            _ => Z
        };
    }

    public readonly struct Vec2
    {
        public readonly double X;
        public readonly double Y;

        public Vec2(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    public readonly struct Edge2
    {
        public readonly Vec2 Start;
        public readonly Vec2 End;

        public Edge2(Vec2 start, Vec2 end)
        {
            Start = start;
            End = end;
        }
    }

    public sealed class Bounds3
    {
        public Vec3 Min { get; set; }
        public Vec3 Max { get; set; }
        public Vec3 Size => Max - Min;
    }

    public sealed class Bounds2
    {
        public double MinX { get; set; }
        public double MinY { get; set; }
        public double MaxX { get; set; }
        public double MaxY { get; set; }
        public double Width => MaxX - MinX;
        public double Height => MaxY - MinY;
    }

    // ------------------------------------------------------------------
    // loaded FBX model
    // ------------------------------------------------------------------
    public sealed class MeshPart
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>ACPPPIPE, ACPPCONNECTOR, ACPPSUPPORT, ACPPSTRUCTUREBEAM ...</summary>
        public string Component { get; set; } = string.Empty;

        /// <summary>World space vertices, welded by position.</summary>
        public Vec3[] Vertices { get; set; } = Array.Empty<Vec3>();

        /// <summary>Flat list, 3 indices per triangle, indices into Vertices.</summary>
        public int[] Triangles { get; set; } = Array.Empty<int>();

        public int TriangleCount => Triangles.Length / 3;
    }

    public sealed class PipingLine
    {
        public string Name { get; set; } = string.Empty;
        public List<MeshPart> Parts { get; set; } = new();
        public List<MeshPart> SupportParts { get; set; } = new();
    }

    public sealed class OrphanSupport
    {
        public string GroupName { get; set; } = string.Empty;
        public List<MeshPart> Parts { get; set; } = new();
    }

    public sealed class SkippedGroup
    {
        public string Name { get; set; } = string.Empty;
        public int ChildCount { get; set; }
        public int PipeChildCount { get; set; }
    }

    public sealed class LoadedModel
    {
        public string File { get; set; } = string.Empty;

        /// <summary>Metres per file unit (0.001 = millimetres).</summary>
        public double UnitMeters { get; set; } = 0.001;

        public List<PipingLine> Lines { get; set; } = new();
        public List<OrphanSupport> OrphanSupports { get; set; } = new();
        public List<MeshPart> UnassignedParts { get; set; } = new();
        public List<SkippedGroup> SkippedGroups { get; set; } = new();
        public double LoadSeconds { get; set; }

        public PipingLine? GetLine(string name)
        {
            return Lines.FirstOrDefault(l => l.Name == name);
        }
    }

    // ------------------------------------------------------------------
    // 3D geometry per line (GeometryEngine output)
    // ------------------------------------------------------------------
    public sealed class LineGeometry
    {
        public string LineNumber { get; set; } = string.Empty;

        public List<Vec3> Vertices { get; set; } = new();
        public List<(int A, int B)> Edges { get; set; } = new();

        public List<Vec3> SupportVertices { get; set; } = new();
        public List<(int A, int B)> SupportEdges { get; set; } = new();

        public Bounds3? Bounds { get; set; }

        public int VertexCount => Vertices.Count;
        public int EdgeCount => Edges.Count;
        public int SupportEdgeCount => SupportEdges.Count;
    }

    // ------------------------------------------------------------------
    // 2D projected geometry (ProjectionEngine output)
    // ------------------------------------------------------------------
    public enum GaView
    {
        Plan,
        Front,
        Side,
        Iso
    }

    public sealed class ProjectedLine
    {
        public string LineNumber { get; set; } = string.Empty;
        public GaView View { get; set; }
        public List<Vec2> Vertices { get; set; } = new();
        public List<Edge2> Edges { get; set; } = new();
        public Bounds2? Bounds { get; set; }
    }

    // ------------------------------------------------------------------
    // elevation levels (LevelEngine output)
    // ------------------------------------------------------------------
    public sealed class ElevationLevel
    {
        public string Name { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;

        /// <summary>Elevation in file units.</summary>
        public double Elevation { get; set; }
        public double ElevationM { get; set; }

        public double BandLo { get; set; } = double.NegativeInfinity;
        public double BandHi { get; set; } = double.PositiveInfinity;

        public Dictionary<string, LineGeometry> Geometry { get; set; } = new();
        public int EdgeCount { get; set; }
    }

    // ------------------------------------------------------------------
    // sheet layout (GaLayout output)
    // ------------------------------------------------------------------
    public sealed class ViewArea
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    public sealed class ArrangedEdge
    {
        public string LineNumber { get; set; } = string.Empty;
        public Vec2 Start { get; set; }
        public Vec2 End { get; set; }
    }

    public sealed class ArrangedView
    {
        public string Name { get; set; } = string.Empty;
        public List<ArrangedEdge> Edges { get; set; } = new();
        public double Scale { get; set; } = 1.0;
        public Bounds2? Bounds { get; set; }
        public ViewArea Area { get; set; } = new();
    }

    // ------------------------------------------------------------------
    // annotations (AnnotationEngine output)
    // ------------------------------------------------------------------
    public sealed class LabelBox
    {
        public double MinX { get; set; }
        public double MinY { get; set; }
        public double MaxX { get; set; }
        public double MaxY { get; set; }
    }

    public sealed class Annotation
    {
        public string Label { get; set; } = string.Empty;
        public Vec2 Anchor { get; set; }
        public Vec2 LabelPosition { get; set; }
        public Vec2 LeaderStart { get; set; }
        public Vec2 LeaderEnd { get; set; }
    }

    public sealed class LegendRow
    {
        public string Number { get; set; } = string.Empty;
        public string LineName { get; set; } = string.Empty;
        public string DwgNumber { get; set; } = string.Empty;
        public string DrawingName { get; set; } = string.Empty;
    }

    public sealed class AnnotationResult
    {
        public string ViewName { get; set; } = string.Empty;
        public List<Annotation> Annotations { get; set; } = new();
        public List<(string Number, string LineName)> Legend { get; set; } = new();
        public double TextHeight { get; set; } = 3.0;
    }

    // ------------------------------------------------------------------
    // title block field
    // ------------------------------------------------------------------
    public sealed class TitleField
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;

        public TitleField()
        {
        }

        public TitleField(string label, string value)
        {
            Label = label;
            Value = value;
        }
    }

    // ------------------------------------------------------------------
    // service state shared with the web page
    // ------------------------------------------------------------------
    public static class GaStates
    {
        public const string Idle = "idle";
        public const string Loading = "loading";
        public const string Loaded = "loaded";
        public const string Generating = "generating";
        public const string Done = "done";
        public const string Error = "error";
    }

    public sealed class GaStats
    {
        public int? Lines { get; set; }
        public int? PipeParts { get; set; }
        public int? SupportParts { get; set; }
    }

    public sealed class GaStatus
    {
        public string State { get; set; } = GaStates.Idle;
        public int Progress { get; set; }
        public List<string> Log { get; set; } = new();
        public GaStats Stats { get; set; } = new();
        public List<string> Files { get; set; } = new();
        public string Error { get; set; } = string.Empty;
        public long Preview { get; set; }
    }
}