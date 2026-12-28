using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

// Background skirt + LOD bounds-radius checks for the 2026-12-27
// device feedback ("background top is cut off / tunnel walls and
// ceiling do not show"). Kept in its own file with a module
// initializer so it runs with the rest of the validation suite
// without editing Program.cs.
internal static class BackgroundTunnelValidation
{
    [ModuleInitializer]
    internal static void Run()
    {
        TestBackgroundSkirtExtension();
        TestLodBoundsRadiusDistance();
        Console.WriteLine("Background/tunnel validation passed.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(
                "Background/tunnel validation failed: " + message);
    }

    // Hankyu dark_1 / fine panorama: radius 600 m, y -78.54..235.62.
    // The rim elevation atan(235.62/600) = 21.4 degrees is inside the
    // cab camera's 30-degree half-FOV, which showed the clear colour
    // as a blue band above the black underground background.
    private static void TestBackgroundSkirtExtension()
    {
        const int segments = 24;
        var vertices = new List<UnityEngine.Vector3>();
        var uvs = new List<UnityEngine.Vector2>();
        var colors = new List<UnityEngine.Color>();
        var triangles = new List<int>();
        for (int i = 0; i < segments; i++)
        {
            double a0 = i * 2.0 * Math.PI / segments;
            double a1 = (i + 1) * 2.0 * Math.PI / segments;
            float x0 = (float)(600.0 * Math.Sin(a0));
            float z0 = (float)(600.0 * Math.Cos(a0));
            float x1 = (float)(600.0 * Math.Sin(a1));
            float z1 = (float)(600.0 * Math.Cos(a1));
            int first = vertices.Count;
            vertices.Add(new UnityEngine.Vector3(x0, -78.54f, z0));
            vertices.Add(new UnityEngine.Vector3(x0, 235.62f, z0));
            vertices.Add(new UnityEngine.Vector3(x1, 235.62f, z1));
            vertices.Add(new UnityEngine.Vector3(x1, -78.54f, z1));
            uvs.Add(new UnityEngine.Vector2(i / (float)segments, 0f));
            uvs.Add(new UnityEngine.Vector2(i / (float)segments, 1f));
            uvs.Add(new UnityEngine.Vector2((i + 1) / (float)segments, 1f));
            uvs.Add(new UnityEngine.Vector2((i + 1) / (float)segments, 0f));
            for (int k = 0; k < 4; k++)
                colors.Add(UnityEngine.Color.white);
            triangles.Add(first); triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first); triangles.Add(first + 2);
            triangles.Add(first + 3);
        }
        var source = new UnityEngine.Mesh { name = "dark_1" };
        source.SetVertices(vertices);
        source.SetUVs(0, uvs);
        source.SetColors(colors);
        source.subMeshCount = 1;
        source.SetTriangles(triangles, 0, false);

        UnityEngine.Mesh extended;
        Assert(BveBackgroundSceneController.TryBuildExtendedBackgroundMesh(
            source, out extended) && extended != null,
            "panorama cylinder was not extended");
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (UnityEngine.Vector3 v in extended.Vertices)
        {
            minY = Math.Min(minY, v.y);
            maxY = Math.Max(maxY, v.y);
        }
        double topElevation = Math.Atan2(maxY, 600.0) * 180.0 / Math.PI;
        double bottomElevation = Math.Atan2(minY, 600.0) * 180.0 / Math.PI;
        Assert(topElevation > 60.0,
            "skirt top elevation " + topElevation + " deg still inside FOV");
        Assert(bottomElevation < -55.0,
            "skirt bottom elevation " + bottomElevation + " deg too shallow");
        double topDistance = Math.Sqrt(600.0 * 600.0 + (double)maxY * maxY);
        Assert(topDistance < 1500.0,
            "skirt top distance " + topDistance + " beyond max draw distance");
        // Authored vertices/UVs are preserved; only rim texels stretch.
        Assert(extended.Vertices.Count > vertices.Count,
            "skirt added no vertices");
        for (int i = 0; i < vertices.Count; i++)
            Assert(extended.Vertices[i].y == vertices[i].y &&
                extended.Uvs[i].y == uvs[i].y,
                "authored background vertex/UV was mutated at " + i);
        Assert(source.Vertices.Count == vertices.Count,
            "shared template mesh was mutated");

        // A small non-panorama model keeps its authored shape.
        var small = new UnityEngine.Mesh();
        small.SetVertices(new List<UnityEngine.Vector3>
        {
            new UnityEngine.Vector3(0f, 0f, 0f),
            new UnityEngine.Vector3(1f, 2f, 0f),
            new UnityEngine.Vector3(2f, 0f, 0f)
        });
        small.subMeshCount = 1;
        small.SetTriangles(new List<int> { 0, 1, 2 }, 0, false);
        UnityEngine.Mesh notExtended;
        Assert(!BveBackgroundSceneController.TryBuildExtendedBackgroundMesh(
            small, out notExtended),
            "small model was incorrectly treated as a background dome");
    }

    private static void TestLodBoundsRadiusDistance()
    {
        // 25 m tunnel-wall segment bounds (6.15 x 6.35 x 25.05 m):
        // radius ~13.3 m. Centre at 1510 m is past the 1500 m draw
        // distance, but its geometry reaches 1496.7 m and must stay.
        float wallRadius = (float)Math.Sqrt(
            3.075 * 3.075 + 3.175 * 3.175 + 12.525 * 12.525);
        float effective = BveDistanceLodController.EffectiveDistance(
            1510f, wallRadius);
        Assert(Math.Abs(effective - (1510f - wallRadius)) < 0.01f &&
            effective < 1500f,
            "tunnel wall effective distance wrong: " + effective);
        Assert(BveDistanceLodController.EvaluateLevel(effective, 1500f) ==
            BveDistanceLodController.LodLevel.Middle,
            "tunnel wall segment culled by centre distance");
        // Radius contribution is capped; degenerate radii are ignored.
        Assert(BveDistanceLodController.EffectiveDistance(2000f, 900f) ==
            1900f, "bounds radius cap not applied");
        Assert(BveDistanceLodController.EffectiveDistance(100f, float.NaN) ==
            100f, "NaN bounds radius changed the distance");
        Assert(BveDistanceLodController.EffectiveDistance(10f, 50f) == 0f,
            "effective distance went negative");
        // Cell revisit/search ranges grow with the largest bounds.
        Assert(BveDistanceLodController
                .SpatialCellSearchRadiusForDistance(1500f, wallRadius) >=
            BveDistanceLodController
                .SpatialCellSearchRadiusForDistance(1500f),
            "cell search radius did not grow with bounds radius");
        Assert(BveDistanceLodController.ShouldProcessSpatialCell(
                1500f, false, false, 1500f, wallRadius),
            "cell holding a wall segment was not revisited");
    }
}
