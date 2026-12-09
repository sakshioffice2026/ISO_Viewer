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
    }
}