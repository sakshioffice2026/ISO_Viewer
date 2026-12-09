using System.Text.Json;
using ISO_Viewer.Business.Contracts;

namespace ISO_Viewer.Business.Services
{
    public class GlbModelReader : IModelReader
    {
        private const uint GlbMagic = 0x46546C67;     // "glTF"
        private const uint JsonChunkType = 0x4E4F534A; // "JSON"

        public List<string> GetGroupNames(string physicalPath)
        {
            var names = new List<string>();

            if (Path.GetExtension(physicalPath).Equals(".fbx", StringComparison.OrdinalIgnoreCase))
                return GetFbxGroupNames(physicalPath);

            using var stream = File.OpenRead(physicalPath);
            using var reader = new BinaryReader(stream);

            if (reader.ReadUInt32() != GlbMagic)
                throw new InvalidDataException("Not a valid GLB file.");

            reader.ReadUInt32(); // version
            reader.ReadUInt32(); // total length

            var chunkLength = reader.ReadInt32();
            if (reader.ReadUInt32() != JsonChunkType)
                throw new InvalidDataException("GLB JSON chunk not found.");

            var json = reader.ReadBytes(chunkLength);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("scenes", out var scenes) || !root.TryGetProperty("nodes", out var nodes))
                return names;

            var sceneIndex = root.TryGetProperty("scene", out var s) ? s.GetInt32() : 0;
            var scene = scenes[sceneIndex];

            if (!scene.TryGetProperty("nodes", out var topNodes))
                return names;

            foreach (var index in topNodes.EnumerateArray())
            {
                var node = nodes[index.GetInt32()];

                if (!node.TryGetProperty("mesh", out _))
                    continue;

                if (!node.TryGetProperty("name", out var nameElement))
                    continue;

                var name = nameElement.GetString()?.Trim();
                if (!string.IsNullOrEmpty(name) && !names.Contains(name))
                    names.Add(name);
            }

            return names;
        }

        private sealed class FbxNode
        {
            public string Name = string.Empty;
            public List<object?> Props = new();
            public List<FbxNode> Children = new();
        }

        private static List<string> GetFbxGroupNames(string physicalPath)
        {
            var names = new List<string>();

            using var stream = File.OpenRead(physicalPath);
            using var reader = new BinaryReader(stream);

            var header = reader.ReadBytes(23);
            if (header.Length < 23 || System.Text.Encoding.ASCII.GetString(header, 0, 18) != "Kaydara FBX Binary")
                throw new InvalidDataException("Only binary FBX files are supported.");

            var wide = reader.ReadUInt32() >= 7500;

            var modelNames = new Dictionary<long, string>();
            var modelOrder = new List<long>();
            var rootChildren = new HashSet<long>();

            while (stream.Position < stream.Length)
            {
                var node = ReadFbxNode(reader, wide);
                if (node == null) break;

                if (node.Name == "Objects")
                {
                    foreach (var model in node.Children.Where(c => c.Name == "Model" && c.Props.Count >= 2))
                    {
                        if (model.Props[0] is not long id || model.Props[1] is not string raw) continue;

                        var name = raw.Split('\0')[0].Trim();
                        if (string.IsNullOrEmpty(name)) continue;

                        modelNames[id] = name;
                        modelOrder.Add(id);
                    }
                }
                else if (node.Name == "Connections")
                {
                    foreach (var c in node.Children.Where(c => c.Name == "C" && c.Props.Count >= 3))
                    {
                        if (c.Props[0] is string kind && kind == "OO" &&
                            c.Props[1] is long child && c.Props[2] is long parent && parent == 0)
                        {
                            rootChildren.Add(child);
                        }
                    }
                }
            }

            foreach (var id in modelOrder)
            {
                if (!rootChildren.Contains(id)) continue;
                var name = modelNames[id];
                if (!names.Contains(name))
                    names.Add(name);
            }

            return names;
        }

        private static FbxNode? ReadFbxNode(BinaryReader reader, bool wide)
        {
            long endOffset = wide ? reader.ReadInt64() : reader.ReadUInt32();
            long propertyCount = wide ? reader.ReadInt64() : reader.ReadUInt32();
            if (wide) reader.ReadInt64(); else reader.ReadUInt32(); // property list length
            int nameLength = reader.ReadByte();

            if (endOffset == 0) return null;

            var node = new FbxNode
            {
                Name = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(nameLength))
            };

            for (long i = 0; i < propertyCount; i++)
                node.Props.Add(ReadFbxProperty(reader));

            while (reader.BaseStream.Position < endOffset)
            {
                var child = ReadFbxNode(reader, wide);
                if (child == null) break;
                node.Children.Add(child);
            }

            reader.BaseStream.Position = endOffset;
            return node;
        }

        private static object? ReadFbxProperty(BinaryReader reader)
        {
            var type = (char)reader.ReadByte();
            switch (type)
            {
                case 'Y': return reader.ReadInt16();
                case 'C': return reader.ReadByte() != 0;
                case 'I': return reader.ReadInt32();
                case 'F': return reader.ReadSingle();
                case 'D': return reader.ReadDouble();
                case 'L': return reader.ReadInt64();
                case 'S':
                    {
                        var length = reader.ReadInt32();
                        return System.Text.Encoding.UTF8.GetString(reader.ReadBytes(length));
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
                        reader.ReadUInt32(); // array length
                        reader.ReadUInt32(); // encoding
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