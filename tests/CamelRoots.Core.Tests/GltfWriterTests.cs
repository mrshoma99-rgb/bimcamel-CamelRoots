using System.Text.Json;
using CamelRoots.Core.Gltf;
using Xunit;

namespace CamelRoots.Core.Tests;

public class GltfWriterTests
{
    private static GltfMesh Tri(string name = "T", long id = 1, int mat = 0) => new()
    {
        Name = name, ElementId = id, Category = "Walls", Material = mat,
        Positions = new List<float> { 0, 0, 0, 1, 0, 0, 0, 2, 0 },
        Normals = new List<float> { 0, 0, 1, 0, 0, 1, 0, 0, 1 },
        Indices = new List<int> { 0, 1, 2 },
        Extras = new Dictionary<string, string> { ["Mark"] = "A\"1" },
    };

    private static GltfMesh Cube(string name = "C", int mat = 0)
    {
        var p = new List<float>();
        foreach (var z in new[] { 0f, 1f }) foreach (var y in new[] { 0f, 1f }) foreach (var x in new[] { 0f, 1f }) { p.Add(x); p.Add(y); p.Add(z); }
        var idx = new List<int> { 0,2,1, 1,2,3, 4,5,6, 5,7,6, 0,1,5, 0,5,4, 2,6,7, 2,7,3, 0,4,6, 0,6,2, 1,3,7, 1,7,5 };
        return new GltfMesh { Name = name, Material = mat, Positions = p, Indices = idx };
    }

    private static readonly GltfMaterial[] Mats = { new() { Name = "Red", R = 1, A = 1 }, new() { Name = "Glass", B = 1, A = 0.5f } };

    [Fact]
    public void SingleTriangleGlbHeaderAndAlignment()
    {
        var r = GltfWriter.Build(new[] { Tri() }, Mats, new GltfOptions { Binary = true, Normals = true });
        var glb = r.ToGlb();
        Assert.Equal(0x46546C67u, BitConverter.ToUInt32(glb, 0));
        Assert.Equal(2u, BitConverter.ToUInt32(glb, 4));
        Assert.Equal((uint)glb.Length, BitConverter.ToUInt32(glb, 8));
        uint jl = BitConverter.ToUInt32(glb, 12);
        Assert.Equal(0u, jl % 4);
        Assert.Equal(0x4E4F534Au, BitConverter.ToUInt32(glb, 16));
        Assert.Equal((byte)' ', glb[20 + (int)jl - 1] == 0x7D ? (byte)' ' : glb[20 + (int)jl - 1]);
        int o = 20 + (int)jl;
        uint bl = BitConverter.ToUInt32(glb, o);
        Assert.Equal(0u, bl % 4);
        Assert.Equal(0x004E4942u, BitConverter.ToUInt32(glb, o + 4));
        Assert.Equal(glb.Length, o + 8 + (int)bl);
        using var doc = JsonDocument.Parse(r.Json);
        var root = doc.RootElement;
        Assert.Equal("2.0", root.GetProperty("asset").GetProperty("version").GetString());
        var acc = root.GetProperty("accessors");
        Assert.Equal(3, acc[0].GetProperty("count").GetInt32());
        Assert.Equal(5126, acc[0].GetProperty("componentType").GetInt32());
        Assert.Equal(2.0, acc[0].GetProperty("max")[1].GetDouble());
        Assert.Equal(0.0, acc[0].GetProperty("min")[0].GetDouble());
        Assert.Equal(3, acc[2].GetProperty("count").GetInt32());
        Assert.Equal(5123, acc[2].GetProperty("componentType").GetInt32());
        Assert.False(root.GetProperty("buffers")[0].TryGetProperty("uri", out _));
        foreach (var v in root.GetProperty("bufferViews").EnumerateArray()) Assert.Equal(0, v.GetProperty("byteOffset").GetInt32() % 4);
        Assert.Equal(r.Bin.Length, root.GetProperty("buffers")[0].GetProperty("byteLength").GetInt32());
    }

    [Fact]
    public void NodeExtrasAndEscaping()
    {
        var r = GltfWriter.Build(new[] { Tri("Wall \"x\"\n", 42) }, Mats, new GltfOptions());
        using var doc = JsonDocument.Parse(r.Json);
        var n = doc.RootElement.GetProperty("nodes")[0];
        Assert.Equal("Wall \"x\"\n", n.GetProperty("name").GetString());
        var ex = n.GetProperty("extras");
        Assert.Equal(42, ex.GetProperty("elementId").GetInt64());
        Assert.Equal("Walls", ex.GetProperty("category").GetString());
        Assert.Equal("A\"1", ex.GetProperty("Mark").GetString());
        Assert.True(doc.RootElement.GetProperty("buffers")[0].TryGetProperty("uri", out _));
    }

    [Fact]
    public void CubeCountsAndByElementNodes()
    {
        var r = GltfWriter.Build(new[] { Cube("a"), Cube("b", 1) }, Mats, new GltfOptions());
        using var doc = JsonDocument.Parse(r.Json);
        Assert.Equal(2, doc.RootElement.GetProperty("nodes").GetArrayLength());
        Assert.Equal(2, doc.RootElement.GetProperty("meshes").GetArrayLength());
        var acc = doc.RootElement.GetProperty("accessors");
        Assert.Equal(8, acc[0].GetProperty("count").GetInt32());
        Assert.Equal(36, acc[1].GetProperty("count").GetInt32());
        Assert.Equal(7, acc[1].GetProperty("max")[0].GetInt32());
        Assert.Equal("BLEND", doc.RootElement.GetProperty("materials")[1].GetProperty("alphaMode").GetString());
    }

    [Fact]
    public void IndexTypeSwitchesToUnsignedInt()
    {
        var m = new GltfMesh { Name = "big", Positions = new List<float> { 0, 0, 0, 1, 0, 0, 0, 1, 0 }, Indices = new List<int> { 0, 1, 70000 } };
        var r = GltfWriter.Build(new[] { m }, Mats, new GltfOptions());
        using var doc = JsonDocument.Parse(r.Json);
        Assert.Equal(5125, doc.RootElement.GetProperty("accessors")[1].GetProperty("componentType").GetInt32());
        Assert.Equal(12, doc.RootElement.GetProperty("bufferViews")[1].GetProperty("byteLength").GetInt32());
    }

    [Fact]
    public void ByMaterialMergesAndRebasesIndices()
    {
        var r = GltfWriter.Build(new[] { Cube("a"), Cube("b"), Cube("c", 1) }, Mats, new GltfOptions { Grouping = GltfGrouping.ByMaterial });
        using var doc = JsonDocument.Parse(r.Json);
        Assert.Equal(2, doc.RootElement.GetProperty("nodes").GetArrayLength());
        var acc = doc.RootElement.GetProperty("accessors");
        Assert.Equal(16, acc[0].GetProperty("count").GetInt32());
        Assert.Equal(72, acc[1].GetProperty("count").GetInt32());
        Assert.Equal(15, acc[1].GetProperty("max")[0].GetInt32());
        Assert.Equal(8, acc[2].GetProperty("count").GetInt32());
        Assert.Equal("Red", doc.RootElement.GetProperty("nodes")[0].GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(0, 5120, 4)]
    [InlineData(1, 5122, 8)]
    [InlineData(2, 5126, 12)]
    public void NormalPrecision(int precision, int componentType, int stride)
    {
        var r = GltfWriter.Build(new[] { Tri() }, Mats, new GltfOptions { Normals = true, NormalPrecision = precision });
        using var doc = JsonDocument.Parse(r.Json);
        var n = doc.RootElement.GetProperty("accessors")[1];
        Assert.Equal(componentType, n.GetProperty("componentType").GetInt32());
        Assert.Equal(stride, doc.RootElement.GetProperty("bufferViews")[1].GetProperty("byteStride").GetInt32());
        bool quant = precision < 2;
        Assert.Equal(quant, doc.RootElement.TryGetProperty("extensionsRequired", out var req) && req[0].GetString() == "KHR_mesh_quantization");
        Assert.Equal(quant, doc.RootElement.TryGetProperty("extensionsUsed", out _));
        Assert.Equal(quant, n.TryGetProperty("normalized", out var nz) && nz.GetBoolean());
    }

    [Fact]
    public void WritesGltfWithSiblingBinAndGlb()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gltf" + Guid.NewGuid().ToString("N"));
        try
        {
            GltfWriter.Write(new[] { Tri() }, Mats, new GltfOptions(), Path.Combine(dir, "m.gltf"));
            Assert.True(File.Exists(Path.Combine(dir, "m.bin")));
            using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "m.gltf"))))
                Assert.Equal("m.bin", doc.RootElement.GetProperty("buffers")[0].GetProperty("uri").GetString());
            GltfWriter.Write(new[] { Tri() }, Mats, new GltfOptions(), Path.Combine(dir, "m.glb"));
            var b = File.ReadAllBytes(Path.Combine(dir, "m.glb"));
            Assert.Equal(0x46546C67u, BitConverter.ToUInt32(b, 0));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
