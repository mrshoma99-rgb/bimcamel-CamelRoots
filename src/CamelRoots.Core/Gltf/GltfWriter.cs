#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CamelRoots.Core.Gltf
{
    public sealed class GltfMaterial
    {
        public string Name { get; set; } = "";
        public float R { get; set; } = 0.8f;
        public float G { get; set; } = 0.8f;
        public float B { get; set; } = 0.8f;
        public float A { get; set; } = 1f;
    }

    public sealed class GltfMesh
    {
        public string Name { get; set; } = "";
        public long ElementId { get; set; }
        public string Category { get; set; } = "";
        /// <summary>Index into the material list; out of range = no material.</summary>
        public int Material { get; set; }
        /// <summary>x,y,z triples in metres, Y-up.</summary>
        public List<float> Positions { get; set; } = new List<float>();
        public List<float>? Normals { get; set; }
        public List<int> Indices { get; set; } = new List<int>();
        public Dictionary<string, string> Extras { get; set; } = new Dictionary<string, string>();
    }

    public enum GltfGrouping { ByElement, ByMaterial }

    public sealed class GltfOptions
    {
        public GltfGrouping Grouping { get; set; } = GltfGrouping.ByElement;
        /// <summary>Write a GLB container (also chosen by a .glb file extension).</summary>
        public bool Binary { get; set; }
        public bool Normals { get; set; }
        /// <summary>0 = 8-bit normalised, 1 = 16-bit normalised, 2 = float.</summary>
        public int NormalPrecision { get; set; } = 2;
    }

    public sealed class GltfResult
    {
        public string Json { get; set; } = "";
        /// <summary>The binary buffer (without padding beyond 4-byte alignment).</summary>
        public byte[] Bin { get; set; } = new byte[0];
        public bool Binary { get; set; }
        /// <summary>The full GLB container for this result.</summary>
        public byte[] ToGlb() => GltfWriter.PackGlb(Json, Bin);
    }

    public static class GltfWriter
    {
        private const int ArrayBuffer = 34962, ElementArrayBuffer = 34963;
        private const int CtByte = 5120, CtUByte = 5121, CtShort = 5122, CtUShort = 5123, CtUInt = 5125, CtFloat = 5126;

        public static void Write(IReadOnlyList<GltfMesh> meshes, IReadOnlyList<GltfMaterial> materials, GltfOptions options, string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            var ext = Path.GetExtension(path).ToLowerInvariant();
            bool glb = ext == ".glb" || (ext != ".gltf" && options.Binary);
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir!);
            var binName = Path.GetFileNameWithoutExtension(path) + ".bin";
            var r = Build(meshes, materials, options, glb, binName);
            if (glb) File.WriteAllBytes(path, r.ToGlb());
            else
            {
                File.WriteAllText(path, r.Json, new UTF8Encoding(false));
                if (r.Bin.Length > 0) File.WriteAllBytes(Path.Combine(dir ?? "", binName), r.Bin);
            }
        }

        public static GltfResult Build(IReadOnlyList<GltfMesh> meshes, IReadOnlyList<GltfMaterial> materials, GltfOptions options)
            => Build(meshes, materials, options, options.Binary, "model.bin");

        public static GltfResult Build(IReadOnlyList<GltfMesh> meshes, IReadOnlyList<GltfMaterial> materials, GltfOptions options, bool binary, string binUri)
        {
            var bin = new MemoryStream();
            var views = new List<string>();
            var accessors = new List<string>();
            var meshJson = new List<string>();
            var nodeJson = new List<string>();
            bool quant = false;

            // Work items: (name, extras, list of sources, material)
            var groups = new List<Group>();
            if (options.Grouping == GltfGrouping.ByMaterial)
            {
                var byMat = new SortedDictionary<int, Group>();
                foreach (var m in meshes)
                {
                    if (!Valid(m)) continue;
                    int mi = m.Material >= 0 && m.Material < materials.Count ? m.Material : -1;
                    if (!byMat.TryGetValue(mi, out var g))
                    {
                        g = new Group { Material = mi, Name = mi >= 0 ? materials[mi].Name : "Default" };
                        byMat[mi] = g;
                    }
                    g.Sources.Add(m);
                }
                groups.AddRange(byMat.Values);
            }
            else
            {
                foreach (var m in meshes)
                {
                    if (!Valid(m)) continue;
                    var g = new Group { Name = m.Name, Material = m.Material >= 0 && m.Material < materials.Count ? m.Material : -1, Element = m };
                    g.Sources.Add(m);
                    groups.Add(g);
                }
            }

            foreach (var g in groups)
            {
                var pos = new List<float>();
                var nrm = new List<float>();
                var idx = new List<int>();
                bool allNormals = options.Normals;
                foreach (var m in g.Sources)
                    if (m.Normals == null || m.Normals.Count != m.Positions.Count) allNormals = false;
                foreach (var m in g.Sources)
                {
                    int baseV = pos.Count / 3;
                    pos.AddRange(m.Positions);
                    if (allNormals) nrm.AddRange(m.Normals!);
                    foreach (var i in m.Indices) idx.Add(i + baseV);
                }

                var attrs = new StringBuilder();
                int posAcc = AddPositions(bin, views, accessors, pos);
                attrs.Append("\"POSITION\":").Append(posAcc);
                if (allNormals)
                {
                    int nAcc = AddNormals(bin, views, accessors, nrm, options.NormalPrecision);
                    if (options.NormalPrecision < 2) quant = true;
                    attrs.Append(",\"NORMAL\":").Append(nAcc);
                }
                int iAcc = AddIndices(bin, views, accessors, idx, pos.Count / 3);

                var prim = new StringBuilder();
                prim.Append("{\"attributes\":{").Append(attrs).Append("},\"indices\":").Append(iAcc).Append(",\"mode\":4");
                if (g.Material >= 0) prim.Append(",\"material\":").Append(g.Material);
                prim.Append('}');

                int meshIdx = meshJson.Count;
                meshJson.Add("{\"name\":" + Str(g.Name) + ",\"primitives\":[" + prim + "]}");

                var node = new StringBuilder();
                node.Append("{\"name\":").Append(Str(g.Name)).Append(",\"mesh\":").Append(meshIdx);
                var extras = new List<KeyValuePair<string, string>>();
                if (g.Element != null)
                {
                    foreach (var kv in g.Element.Extras) extras.Add(kv);
                }
                node.Append(",\"extras\":{");
                bool first = true;
                if (g.Element != null)
                {
                    foreach (var kv in extras)
                    {
                        if (kv.Key == "elementId" || kv.Key == "category") continue;
                        if (!first) node.Append(',');
                        node.Append(Str(kv.Key)).Append(':').Append(Str(kv.Value));
                        first = false;
                    }
                    if (!first) node.Append(',');
                    node.Append("\"elementId\":").Append(g.Element.ElementId.ToString(CultureInfo.InvariantCulture));
                    node.Append(",\"category\":").Append(Str(g.Element.Category));
                }
                else
                {
                    node.Append("\"material\":").Append(Str(g.Name)).Append(",\"elementCount\":").Append(g.Sources.Count.ToString(CultureInfo.InvariantCulture));
                }
                node.Append("}}");
                nodeJson.Add(node.ToString());
            }

            var sb = new StringBuilder();
            sb.Append("{\"asset\":{\"version\":\"2.0\",\"generator\":\"CamelRoots\"}");
            if (quant) sb.Append(",\"extensionsUsed\":[\"KHR_mesh_quantization\"],\"extensionsRequired\":[\"KHR_mesh_quantization\"]");
            sb.Append(",\"scene\":0,\"scenes\":[{\"nodes\":[");
            for (int i = 0; i < nodeJson.Count; i++) { if (i > 0) sb.Append(','); sb.Append(i); }
            sb.Append("]}]");
            AppendArray(sb, "nodes", nodeJson);
            AppendArray(sb, "meshes", meshJson);
            if (materials.Count > 0)
            {
                var mats = new List<string>();
                foreach (var m in materials)
                {
                    var s = "{\"name\":" + Str(m.Name) + ",\"pbrMetallicRoughness\":{\"baseColorFactor\":[" +
                        F(m.R) + "," + F(m.G) + "," + F(m.B) + "," + F(m.A) + "],\"metallicFactor\":0,\"roughnessFactor\":1}" +
                        (m.A < 1f ? ",\"alphaMode\":\"BLEND\"" : "") + ",\"doubleSided\":true}";
                    mats.Add(s);
                }
                AppendArray(sb, "materials", mats);
            }
            if (bin.Length > 0)
            {
                AppendArray(sb, "accessors", accessors);
                AppendArray(sb, "bufferViews", views);
                sb.Append(",\"buffers\":[{\"byteLength\":").Append(bin.Length.ToString(CultureInfo.InvariantCulture));
                if (!binary) sb.Append(",\"uri\":").Append(Str(binUri));
                sb.Append("}]");
            }
            sb.Append('}');
            return new GltfResult { Json = sb.ToString(), Bin = bin.ToArray(), Binary = binary };
        }

        public static byte[] PackGlb(string json, byte[] bin)
        {
            var j = Encoding.UTF8.GetBytes(json);
            int jLen = Pad4(j.Length), bLen = Pad4(bin.Length);
            int total = 12 + 8 + jLen + (bin.Length > 0 ? 8 + bLen : 0);
            var ms = new MemoryStream(total);
            var w = new BinaryWriter(ms);
            w.Write(0x46546C67u); w.Write(2u); w.Write((uint)total);
            w.Write((uint)jLen); w.Write(0x4E4F534Au); w.Write(j);
            for (int i = j.Length; i < jLen; i++) w.Write((byte)0x20);
            if (bin.Length > 0)
            {
                w.Write((uint)bLen); w.Write(0x004E4942u); w.Write(bin);
                for (int i = bin.Length; i < bLen; i++) w.Write((byte)0);
            }
            w.Flush();
            return ms.ToArray();
        }

        // ---- accessors ----

        private sealed class Group
        {
            public string Name = "";
            public int Material = -1;
            public GltfMesh? Element;
            public List<GltfMesh> Sources = new List<GltfMesh>();
        }

        private static bool Valid(GltfMesh m)
            => m.Positions.Count >= 9 && m.Positions.Count % 3 == 0 && m.Indices.Count >= 3 && m.Indices.Count % 3 == 0;

        private static int Pad4(int n) => (n + 3) & ~3;

        private static void Align(MemoryStream bin) { while (bin.Length % 4 != 0) bin.WriteByte(0); }

        private static int AddView(MemoryStream bin, List<string> views, byte[] data, int stride, int target)
        {
            Align(bin);
            long off = bin.Length;
            bin.Write(data, 0, data.Length);
            var s = "{\"buffer\":0,\"byteOffset\":" + off.ToString(CultureInfo.InvariantCulture) +
                ",\"byteLength\":" + data.Length.ToString(CultureInfo.InvariantCulture) +
                (stride > 0 ? ",\"byteStride\":" + stride.ToString(CultureInfo.InvariantCulture) : "") +
                ",\"target\":" + target.ToString(CultureInfo.InvariantCulture) + "}";
            views.Add(s);
            Align(bin);
            return views.Count - 1;
        }

        private static int AddPositions(MemoryStream bin, List<string> views, List<string> accessors, List<float> pos)
        {
            int n = pos.Count / 3;
            var data = new byte[pos.Count * 4];
            float[] min = { float.MaxValue, float.MaxValue, float.MaxValue }, max = { float.MinValue, float.MinValue, float.MinValue };
            for (int i = 0; i < pos.Count; i++)
            {
                float v = Finite(pos[i]);
                Buffer.BlockCopy(BitConverter.GetBytes(v), 0, data, i * 4, 4);
                int c = i % 3;
                if (v < min[c]) min[c] = v;
                if (v > max[c]) max[c] = v;
            }
            int view = AddView(bin, views, data, 12, ArrayBuffer);
            accessors.Add("{\"bufferView\":" + view + ",\"componentType\":" + CtFloat + ",\"count\":" + n +
                ",\"type\":\"VEC3\",\"min\":[" + F(min[0]) + "," + F(min[1]) + "," + F(min[2]) + "],\"max\":[" + F(max[0]) + "," + F(max[1]) + "," + F(max[2]) + "]}");
            return accessors.Count - 1;
        }

        private static int AddNormals(MemoryStream bin, List<string> views, List<string> accessors, List<float> nrm, int precision)
        {
            int n = nrm.Count / 3;
            int stride, ct;
            byte[] data;
            if (precision <= 0)
            {
                stride = 4; ct = CtByte; data = new byte[n * 4];
                for (int i = 0; i < n; i++)
                    for (int c = 0; c < 3; c++) data[i * 4 + c] = unchecked((byte)(sbyte)Math.Round(Clamp1(nrm[i * 3 + c]) * 127.0));
            }
            else if (precision == 1)
            {
                stride = 8; ct = CtShort; data = new byte[n * 8];
                for (int i = 0; i < n; i++)
                    for (int c = 0; c < 3; c++)
                        Buffer.BlockCopy(BitConverter.GetBytes((short)Math.Round(Clamp1(nrm[i * 3 + c]) * 32767.0)), 0, data, i * 8 + c * 2, 2);
            }
            else
            {
                stride = 12; ct = CtFloat; data = new byte[n * 12];
                for (int i = 0; i < nrm.Count; i++) Buffer.BlockCopy(BitConverter.GetBytes(Finite(nrm[i])), 0, data, i * 4, 4);
            }
            int view = AddView(bin, views, data, stride, ArrayBuffer);
            accessors.Add("{\"bufferView\":" + view + ",\"componentType\":" + ct + (ct == CtFloat ? "" : ",\"normalized\":true") +
                ",\"count\":" + n + ",\"type\":\"VEC3\"}");
            return accessors.Count - 1;
        }

        private static int AddIndices(MemoryStream bin, List<string> views, List<string> accessors, List<int> idx, int vertexCount)
        {
            int maxI = 0;
            foreach (var i in idx) if (i > maxI) maxI = i;
            bool small = maxI < 65536;
            var data = new byte[idx.Count * (small ? 2 : 4)];
            for (int i = 0; i < idx.Count; i++)
            {
                if (small) Buffer.BlockCopy(BitConverter.GetBytes((ushort)idx[i]), 0, data, i * 2, 2);
                else Buffer.BlockCopy(BitConverter.GetBytes((uint)idx[i]), 0, data, i * 4, 4);
            }
            int view = AddView(bin, views, data, 0, ElementArrayBuffer);
            accessors.Add("{\"bufferView\":" + view + ",\"componentType\":" + (small ? CtUShort : CtUInt) + ",\"count\":" + idx.Count +
                ",\"type\":\"SCALAR\",\"min\":[0],\"max\":[" + maxI.ToString(CultureInfo.InvariantCulture) + "]}");
            return accessors.Count - 1;
        }

        // ---- tiny JSON helpers ----

        private static float Finite(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : v;
        private static double Clamp1(float v) => Math.Max(-1.0, Math.Min(1.0, Finite(v)));

        private static string F(float v) => Finite(v).ToString("R", CultureInfo.InvariantCulture);

        private static void AppendArray(StringBuilder sb, string key, List<string> items)
        {
            sb.Append(",\"").Append(key).Append("\":[");
            for (int i = 0; i < items.Count; i++) { if (i > 0) sb.Append(','); sb.Append(items[i]); }
            sb.Append(']');
        }

        private static string Str(string? s)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in s ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
