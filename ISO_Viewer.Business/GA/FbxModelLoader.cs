
using Assimp;
using Assimp.Configs;
using System.Diagnostics;
using System.Text;

namespace ISO_Viewer.Business.GA
{
    /// <summary>
    /// Loads an FBX piping model and returns piping lines.
    ///
    /// Rules:
    ///  * A top-level group is a PIPING LINE when at least half of its direct children
    ///    are ACPPPIPE / ACPPPIPEINLINEASSET / ACPPCONNECTOR objects, or when its name
    ///    starts with "CIP-" (and it is not a supports group).
    ///  * A top-level group whose name ends with "_Supports" / "_Support" is a SUPPORT
    ///    group, attached to the line with the same name (without the suffix).
    ///  * The catch-all group "0" is NOT a line. Its parts go to LoadedModel.UnassignedParts.
    ///  * The groups "PIPE RACK" and "A-COLS" are loaded as pseudo lines "PIPE RACK" and "COLUMNS".
    ///  * The floor slab (largest thin solid of group "0") is loaded as pseudo line "FLOOR".
    ///  * Everything else is skipped.
    ///
    /// All vertices are returned in WORLD space, in the file's own units (LoadedModel.UnitMeters).
    /// </summary>
    public sealed class FbxModelLoader
    {
        private static readonly string[] SupportSuffixes = { "_supports", "_support" };
        private static readonly string[] PipeComponentPrefixes = { "acpppipe", "acppconnector" };
        private const string SupportComponentPrefix = "acppsupport";
        private static readonly string[] UnassignedGroupNames = { "0" };

        private static readonly Dictionary<string, string> StructureGroups = new()
        {
            ["pipe rack"] = "PIPE RACK",
            ["a-cols"] = "COLUMNS"
        };

        private const string FloorLineName = "FLOOR";
        private const double FloorMaxThicknessM = 1.0;
        private const double FloorMinFootprintM2 = 100.0;
        private const double MinPipeChildRatio = 0.5;
        private const double DefaultUnitMeters = 0.01;

        private sealed class NodeRec
        {
            public Node Node = null!;
            public string Name = string.Empty;
            public double[] World = null!;
            public List<NodeRec> Kids = new();
        }

        // ------------------------------------------------------------------
        // name rules
        // ------------------------------------------------------------------
        public static bool IsSupportGroupName(string name)
        {
            var lower = name.ToLowerInvariant();
            return SupportSuffixes.Any(s => lower.EndsWith(s, StringComparison.Ordinal));
        }

        public static string SupportBaseName(string name)
        {
            var lower = name.ToLowerInvariant();
            foreach (var suffix in SupportSuffixes)
            {
                if (lower.EndsWith(suffix, StringComparison.Ordinal))
                    return name.Substring(0, name.Length - suffix.Length);
            }
            return name;
        }

        public static bool IsPipeComponentName(string name)
        {
            var lower = name.ToLowerInvariant();
            return PipeComponentPrefixes.Any(p => lower.StartsWith(p, StringComparison.Ordinal));
        }

        public static bool IsSupportComponentName(string name)
        {
            var lower = name.ToLowerInvariant();
            return lower.StartsWith(SupportComponentPrefix, StringComparison.Ordinal)
                   || IsSupportGroupName(name);
        }

        // ------------------------------------------------------------------
        // load
        // ------------------------------------------------------------------
        public LoadedModel Load(string filePath, Action<string, double>? progress = null)
        {
            ValidateFile(filePath);

            var watch = Stopwatch.StartNew();

            void Report(string message, double fraction) => progress?.Invoke(message, fraction);

            Report("Reading FBX file...", 0.0);

            Scene scene;
            using (var context = new AssimpContext())
            {
                context.SetConfig(new FBXPreservePivotsConfig(false));
                try
                {
                    scene = context.ImportFile(filePath, PostProcessSteps.None);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("Unable to load FBX file: " + ex.Message, ex);
                }
            }

            if (scene == null || scene.RootNode == null)
                throw new InvalidOperationException("Unable to load FBX file: no scene found.");

            var model = new LoadedModel
            {
                File = Path.GetFileName(filePath),
                UnitMeters = ReadUnitMeters(filePath)
            };

            Report("Reading hierarchy...", 0.02);

            var root = BuildTree(scene.RootNode, Identity());
            var tops = root.Kids;

            var linesByName = new Dictionary<string, PipingLine>();
            var supportGroups = new List<(string BaseName, string GroupName, List<MeshPart> Parts)>();

            var total = Math.Max(tops.Count, 1);

            for (var n = 0; n < tops.Count; n++)
            {
                var top = tops[n];
                var name = top.Name;

                Report("Reading group: " + name, 0.05 + 0.9 * n / total);

                var childNames = top.Kids.Select(k => k.Name).ToList();

                if (UnassignedGroupNames.Contains(name))
                {
                    model.UnassignedParts.AddRange(CollectParts(scene, top, "UNASSIGNED"));
                    continue;
                }

                if (IsSupportGroupName(name))
                {
                    var parts = CollectParts(scene, top, "ACPPSUPPORT");
                    supportGroups.Add((SupportBaseName(name), name, parts));
                    continue;
                }

                if (StructureGroups.TryGetValue(name.ToLowerInvariant(), out var structName))
                {
                    if (!linesByName.TryGetValue(structName, out var structure))
                    {
                        structure = new PipingLine { Name = structName };
                        linesByName[structName] = structure;
                        model.Lines.Add(structure);
                    }
                    structure.Parts.AddRange(CollectParts(scene, top, "ACPPSTRUCTUREBEAM"));
                    continue;
                }

                var pipeKids = childNames.Count(IsPipeComponentName);
                var mostlyPipe = childNames.Count > 0 && (double)pipeKids / childNames.Count >= MinPipeChildRatio;

                if (mostlyPipe || name.ToLowerInvariant().StartsWith("cip-", StringComparison.Ordinal))
                {
                    if (!linesByName.TryGetValue(name, out var line))
                    {
                        line = new PipingLine { Name = name };
                        linesByName[name] = line;
                        model.Lines.Add(line);
                    }

                    foreach (var part in CollectParts(scene, top, "ACPPPIPE"))
                    {
                        if (IsSupportComponentName(part.Component))
                            line.SupportParts.Add(part);
                        else
                            line.Parts.Add(part);
                    }
                    continue;
                }

                model.SkippedGroups.Add(new SkippedGroup
                {
                    Name = name,
                    ChildCount = childNames.Count,
                    PipeChildCount = pipeKids
                });
            }

            foreach (var (baseName, groupName, parts) in supportGroups)
            {
                if (linesByName.TryGetValue(baseName, out var line))
                    line.SupportParts.AddRange(parts);
                else
                    model.OrphanSupports.Add(new OrphanSupport { GroupName = groupName, Parts = parts });
            }

            ExtractFloor(model);

            watch.Stop();
            model.LoadSeconds = watch.Elapsed.TotalSeconds;

            Report("Done.", 1.0);
            return model;
        }

        private static void ValidateFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("No FBX file selected.");
            if (!File.Exists(filePath))
                throw new FileNotFoundException("FBX file does not exist.");
            if (!filePath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Selected file is not an FBX file.");
        }

        // ------------------------------------------------------------------
        // floor
        // ------------------------------------------------------------------
        private static void ExtractFloor(LoadedModel model)
        {
            MeshPart? best = null;
            var bestArea = 0.0;
            var k = model.UnitMeters;

            foreach (var part in model.UnassignedParts)
            {
                if (part.Vertices.Length == 0)
                    continue;

                double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
                double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;

                foreach (var v in part.Vertices)
                {
                    if (v.X < minX) minX = v.X;
                    if (v.Y < minY) minY = v.Y;
                    if (v.Z < minZ) minZ = v.Z;
                    if (v.X > maxX) maxX = v.X;
                    if (v.Y > maxY) maxY = v.Y;
                    if (v.Z > maxZ) maxZ = v.Z;
                }

                var sizeX = (maxX - minX) * k;
                var sizeY = (maxY - minY) * k;
                var sizeZ = (maxZ - minZ) * k;
                var area = sizeX * sizeY;

                if (sizeZ <= FloorMaxThicknessM && area >= FloorMinFootprintM2 && area > bestArea)
                {
                    best = part;
                    bestArea = area;
                }
            }

            if (best == null)
                return;

            model.UnassignedParts = model.UnassignedParts.Where(p => !ReferenceEquals(p, best)).ToList();

            var floor = new PipingLine { Name = FloorLineName };
            floor.Parts.Add(best);
            model.Lines.Add(floor);
        }

        // ------------------------------------------------------------------
        // tree and mesh collection
        // ------------------------------------------------------------------
        private static NodeRec BuildTree(Node node, double[] parentWorld)
        {
            var world = Multiply(parentWorld, ToArray(node.Transform));

            var rec = new NodeRec
            {
                Node = node,
                Name = node.Name ?? string.Empty,
                World = world
            };

            foreach (var child in node.Children)
                rec.Kids.Add(BuildTree(child, world));

            return rec;
        }

        private static List<MeshPart> CollectParts(Scene scene, NodeRec group, string defaultComponent)
        {
            var parts = new List<MeshPart>();
            Visit(group, null, true);
            return parts;

            void Visit(NodeRec rec, string? component, bool isGroup)
            {
                // the first level under the group names the component type (ACPPPIPE...)
                if (!isGroup && component == null)
                    component = rec.Name;

                foreach (var meshIndex in rec.Node.MeshIndices)
                {
                    var part = BuildPart(scene.Meshes[meshIndex], rec, component ?? defaultComponent);
                    if (part != null)
                        parts.Add(part);
                }

                foreach (var kid in rec.Kids)
                    Visit(kid, component, false);
            }
        }

        private static MeshPart? BuildPart(Mesh mesh, NodeRec rec, string component)
        {
            if (mesh.VertexCount <= 0)
                return null;

            // weld identical positions so that neighbouring triangles share vertices
            var map = new Dictionary<(float, float, float), int>();
            var remap = new int[mesh.VertexCount];
            var vertices = new List<Vec3>();
            var world = rec.World;

            for (var i = 0; i < mesh.VertexCount; i++)
            {
                var v = mesh.Vertices[i];
                var key = (v.X, v.Y, v.Z);

                if (!map.TryGetValue(key, out var index))
                {
                    index = vertices.Count;
                    map[key] = index;
                    vertices.Add(TransformPoint(world, v.X, v.Y, v.Z));
                }

                remap[i] = index;
            }

            var triangles = new List<int>();

            foreach (var face in mesh.Faces)
            {
                var indices = face.Indices;
                if (indices.Count < 3)
                    continue;

                for (var k = 1; k < indices.Count - 1; k++)
                {
                    triangles.Add(remap[indices[0]]);
                    triangles.Add(remap[indices[k]]);
                    triangles.Add(remap[indices[k + 1]]);
                }
            }

            return new MeshPart
            {
                Name = rec.Name,
                Component = component,
                Vertices = vertices.ToArray(),
                Triangles = triangles.ToArray()
            };
        }

        // ------------------------------------------------------------------
        // matrices (row-major 4x4, column-vector convention)
        // ------------------------------------------------------------------
        private static double[] Identity()
        {
            return new double[]
            {
                1, 0, 0, 0,
                0, 1, 0, 0,
                0, 0, 1, 0,
                0, 0, 0, 1
            };
        }

        private static double[] ToArray(Matrix4x4 m)
        {
            return new double[]
            {
                m.A1, m.A2, m.A3, m.A4,
                m.B1, m.B2, m.B3, m.B4,
                m.C1, m.C2, m.C3, m.C4,
                m.D1, m.D2, m.D3, m.D4
            };
        }

        private static double[] Multiply(double[] a, double[] b)
        {
            var r = new double[16];

            for (var row = 0; row < 4; row++)
            {
                for (var col = 0; col < 4; col++)
                {
                    double sum = 0;
                    for (var k = 0; k < 4; k++)
                        sum += a[row * 4 + k] * b[k * 4 + col];
                    r[row * 4 + col] = sum;
                }
            }

            return r;
        }

        private static Vec3 TransformPoint(double[] m, double x, double y, double z)
        {
            return new Vec3(
                m[0] * x + m[1] * y + m[2] * z + m[3],
                m[4] * x + m[5] * y + m[6] * z + m[7],
                m[8] * x + m[9] * y + m[10] * z + m[11]);
        }

        // ------------------------------------------------------------------
        // unit scale (read from the binary FBX GlobalSettings block)
        // ------------------------------------------------------------------
        private static double ReadUnitMeters(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                using var reader = new BinaryReader(stream);

                var header = reader.ReadBytes(23);
                if (header.Length < 23 || Encoding.ASCII.GetString(header, 0, 18) != "Kaydara FBX Binary")
                    return DefaultUnitMeters;

                var wide = reader.ReadUInt32() >= 7500;

                while (stream.Position < stream.Length)
                {
                    if (!ReadHeader(reader, wide, out var end, out _, out var propLength, out var name))
                        break;

                    if (name == "GlobalSettings")
                    {
                        stream.Position += propLength;
                        var factor = FindUnitScaleFactor(reader, wide, end);
                        return factor.HasValue ? factor.Value * 0.01 : DefaultUnitMeters;
                    }

                    stream.Position = end;
                }
            }
            catch
            {
                // fall through to the default
            }

            return DefaultUnitMeters;
        }

        private static double? FindUnitScaleFactor(BinaryReader reader, bool wide, long settingsEnd)
        {
            var stream = reader.BaseStream;

            while (stream.Position < settingsEnd)
            {
                if (!ReadHeader(reader, wide, out var end, out _, out var propLength, out var name))
                    break;

                if (name == "Properties70")
                {
                    stream.Position += propLength;

                    while (stream.Position < end)
                    {
                        if (!ReadHeader(reader, wide, out var pEnd, out var pCount, out _, out var pName))
                            break;

                        if (pName == "P")
                        {
                            var props = new List<object?>();
                            for (long i = 0; i < pCount; i++)
                                props.Add(ReadProperty(reader));

                            if (props.Count >= 5 &&
                                props[0] is string key &&
                                key == "UnitScaleFactor" &&
                                props[4] is double value)
                            {
                                return value;
                            }
                        }

                        stream.Position = pEnd;
                    }
                }

                stream.Position = end;
            }

            return null;
        }

        private static bool ReadHeader(
            BinaryReader reader,
            bool wide,
            out long endOffset,
            out long propCount,
            out long propLength,
            out string name)
        {
            endOffset = wide ? reader.ReadInt64() : reader.ReadUInt32();
            propCount = wide ? reader.ReadInt64() : reader.ReadUInt32();
            propLength = wide ? reader.ReadInt64() : reader.ReadUInt32();
            int nameLength = reader.ReadByte();

            if (endOffset == 0)
            {
                name = string.Empty;
                return false;
            }

            name = Encoding.ASCII.GetString(reader.ReadBytes(nameLength));
            return true;
        }

        private static object? ReadProperty(BinaryReader reader)
        {
            var type = (char)reader.ReadByte();

            switch (type)
            {
                case 'Y': return reader.ReadInt16();
                case 'C': return reader.ReadByte() != 0;
                case 'I': return reader.ReadInt32();
                case 'F': return (double)reader.ReadSingle();
                case 'D': return reader.ReadDouble();
                case 'L': return reader.ReadInt64();
                case 'S':
                    {
                        var length = reader.ReadInt32();
                        return Encoding.UTF8.GetString(reader.ReadBytes(length));
                    }
                case 'R':
                    {
                        var length = reader.ReadInt32();
                        reader.BaseStream.Seek(length, SeekOrigin.Current);
                        return null;
                    }
                case 'f':
                case 'd':
                case 'l':
                case 'i':
                case 'b':
                    {
                        reader.ReadUInt32();
                        reader.ReadUInt32();
                        var compressedLength = reader.ReadInt32();
                        reader.BaseStream.Seek(compressedLength, SeekOrigin.Current);
                        return null;
                    }
                default:
                    throw new InvalidDataException("Unsupported FBX property type: " + type);
            }
        }
    }
}