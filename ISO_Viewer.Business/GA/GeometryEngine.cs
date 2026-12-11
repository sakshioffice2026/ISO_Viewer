namespace ISO_Viewer.Business.GA
{
    /// <summary>
    /// Port of geometry_engine.py.
    /// Converts a LoadedModel into clean drawing edges per piping line.
    /// Only FEATURE edges are kept (boundary edges, non-manifold edges and
    /// shared edges whose adjacent triangles differ by more than the feature angle).
    /// Steel members (ACPPSTRUCTUREBEAM) are reduced to one centre-line.
    /// </summary>
    public sealed class GeometryEngine
    {
        public const double DefaultFeatureAngleDeg = 30.0;
        public const string StructureComponent = "ACPPSTRUCTUREBEAM";

        private readonly double _featureAngleDeg;

        public Dictionary<string, LineGeometry> LineGeometry { get; private set; } = new();
        public List<string> Errors { get; } = new();

        public GeometryEngine(double featureAngleDeg = DefaultFeatureAngleDeg)
        {
            _featureAngleDeg = featureAngleDeg;
        }

        // ------------------------------------------------------------------
        // public API
        // ------------------------------------------------------------------
        public Dictionary<string, LineGeometry> Extract(LoadedModel model)
        {
            LineGeometry = new Dictionary<string, LineGeometry>();
            Errors.Clear();

            foreach (var line in model.Lines)
            {
                var (vertices, edges) = Collect(line.Parts);
                var (supVertices, supEdges) = Collect(line.SupportParts);

                LineGeometry[line.Name] = new LineGeometry
                {
                    LineNumber = line.Name,
                    Vertices = vertices,
                    Edges = edges,
                    SupportVertices = supVertices,
                    SupportEdges = supEdges,
                    Bounds = CalculateBounds(vertices)
                };
            }

            return LineGeometry;
        }

        public static Bounds3? CalculateBounds(List<Vec3> vertices)
        {
            if (vertices == null || vertices.Count == 0)
                return null;

            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;

            foreach (var v in vertices)
            {
                if (v.X < minX) minX = v.X;
                if (v.Y < minY) minY = v.Y;
                if (v.Z < minZ) minZ = v.Z;
                if (v.X > maxX) maxX = v.X;
                if (v.Y > maxY) maxY = v.Y;
                if (v.Z > maxZ) maxZ = v.Z;
            }

            return new Bounds3
            {
                Min = new Vec3(minX, minY, minZ),
                Max = new Vec3(maxX, maxY, maxZ)
            };
        }

        // ------------------------------------------------------------------
        // merge all parts of one group into one vertex / edge set
        // ------------------------------------------------------------------
        private (List<Vec3> Vertices, List<(int A, int B)> Edges) Collect(List<MeshPart> parts)
        {
            var allVertices = new List<Vec3>();
            var allEdges = new List<(int A, int B)>();

            foreach (var part in parts)
            {
                try
                {
                    int offset = allVertices.Count;

                    if (part.Component == StructureComponent)
                    {
                        if (!TryCentreline(part.Vertices, out var start, out var end))
                            continue;

                        allVertices.Add(start);
                        allVertices.Add(end);
                        allEdges.Add((offset, offset + 1));
                        continue;
                    }

                    var edges = FeatureEdges(part.Vertices, part.Triangles, _featureAngleDeg);
                    if (edges.Count == 0)
                        continue;

                    var remap = new int[part.Vertices.Length];
                    Array.Fill(remap, -1);

                    int used = 0;
                    var newVertices = new List<Vec3>();

                    foreach (var (a, b) in edges)
                    {
                        if (remap[a] < 0)
                        {
                            remap[a] = used++;
                            newVertices.Add(part.Vertices[a]);
                        }

                        if (remap[b] < 0)
                        {
                            remap[b] = used++;
                            newVertices.Add(part.Vertices[b]);
                        }
                    }

                    allVertices.AddRange(newVertices);

                    foreach (var (a, b) in edges)
                        allEdges.Add((remap[a] + offset, remap[b] + offset));
                }
                catch (Exception ex)
                {
                    Errors.Add($"{part.Name}: {ex.Message}");
                }
            }

            return (allVertices, allEdges);
        }

        // ------------------------------------------------------------------
        // feature edge detection
        // ------------------------------------------------------------------
        public static List<(int A, int B)> FeatureEdges(Vec3[] vertices, int[] triangles, double angleDeg)
        {
            var result = new List<(int A, int B)>();

            if (vertices == null || triangles == null || vertices.Length == 0 || triangles.Length < 3)
                return result;

            int faceCount = triangles.Length / 3;
            long vertexCount = vertices.Length;

            // face normals
            var normals = new Vec3[faceCount];
            for (int f = 0; f < faceCount; f++)
            {
                var v0 = vertices[triangles[3 * f]];
                var v1 = vertices[triangles[3 * f + 1]];
                var v2 = vertices[triangles[3 * f + 2]];

                var n = (v1 - v0).Cross(v2 - v0);
                double len = n.Length;
                normals[f] = len > 1e-12 ? n * (1.0 / len) : new Vec3(0, 0, 0);
            }

            // edge records
            var keys = new long[3 * faceCount];
            var faces = new int[3 * faceCount];
            int count = 0;

            for (int f = 0; f < faceCount; f++)
            {
                for (int e = 0; e < 3; e++)
                {
                    int a = triangles[3 * f + e];
                    int b = triangles[3 * f + (e + 1) % 3];

                    if (a == b)
                        continue;

                    int lo = Math.Min(a, b);
                    int hi = Math.Max(a, b);

                    keys[count] = lo * vertexCount + hi;
                    faces[count] = f;
                    count++;
                }
            }

            if (count == 0)
                return result;

            Array.Sort(keys, faces, 0, count);

            double cosLimit = Math.Cos(angleDeg * Math.PI / 180.0);

            int i = 0;
            while (i < count)
            {
                int j = i + 1;
                while (j < count && keys[j] == keys[i])
                    j++;

                int runLength = j - i;
                int va = (int)(keys[i] / vertexCount);
                int vb = (int)(keys[i] % vertexCount);

                if (runLength == 1 || runLength > 2)
                {
                    result.Add((va, vb));
                }
                else
                {
                    double dot = normals[faces[i]].Dot(normals[faces[i + 1]]);
                    if (dot < cosLimit)
                        result.Add((va, vb));
                }

                i = j;
            }

            return result;
        }

        // ------------------------------------------------------------------
        // steel member axis (principal axis of the vertex cloud)
        // ------------------------------------------------------------------
        private static bool TryCentreline(Vec3[] vertices, out Vec3 start, out Vec3 end)
        {
            start = new Vec3(0, 0, 0);
            end = new Vec3(0, 0, 0);

            if (vertices == null || vertices.Length < 2)
                return false;

            int n = vertices.Length;

            double cx = 0, cy = 0, cz = 0;
            foreach (var v in vertices)
            {
                cx += v.X;
                cy += v.Y;
                cz += v.Z;
            }
            cx /= n;
            cy /= n;
            cz /= n;

            // covariance matrix
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var v in vertices)
            {
                double dx = v.X - cx;
                double dy = v.Y - cy;
                double dz = v.Z - cz;

                xx += dx * dx;
                xy += dx * dy;
                xz += dx * dz;
                yy += dy * dy;
                yz += dy * dz;
                zz += dz * dz;
            }

            // start vector: covariance column with the largest diagonal
            double ax, ay, az;
            if (xx >= yy && xx >= zz)
            {
                ax = xx; ay = xy; az = xz;
            }
            else if (yy >= zz)
            {
                ax = xy; ay = yy; az = yz;
            }
            else
            {
                ax = xz; ay = yz; az = zz;
            }

            double len = Math.Sqrt(ax * ax + ay * ay + az * az);
            if (len < 1e-18)
                return false;

            ax /= len;
            ay /= len;
            az /= len;

            // power iteration for the dominant eigenvector
            for (int iter = 0; iter < 60; iter++)
            {
                double bx = xx * ax + xy * ay + xz * az;
                double by = xy * ax + yy * ay + yz * az;
                double bz = xz * ax + yz * ay + zz * az;

                double bl = Math.Sqrt(bx * bx + by * by + bz * bz);
                if (bl < 1e-18)
                    break;

                bx /= bl;
                by /= bl;
                bz /= bl;

                double diff = Math.Abs(bx - ax) + Math.Abs(by - ay) + Math.Abs(bz - az);

                ax = bx;
                ay = by;
                az = bz;

                if (diff < 1e-12)
                    break;
            }

            double tMin = double.PositiveInfinity;
            double tMax = double.NegativeInfinity;

            foreach (var v in vertices)
            {
                double t = (v.X - cx) * ax + (v.Y - cy) * ay + (v.Z - cz) * az;
                if (t < tMin) tMin = t;
                if (t > tMax) tMax = t;
            }

            start = new Vec3(cx + ax * tMin, cy + ay * tMin, cz + az * tMin);
            end = new Vec3(cx + ax * tMax, cy + ay * tMax, cz + az * tMax);

            return (end - start).Length >= 1e-6;
        }
    }
}