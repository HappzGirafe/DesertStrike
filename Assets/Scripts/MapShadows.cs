using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A map's shadows, cast by meshes of their own. The parts are flat-shaded: nearly every triangle has corners of its own, and
/// the sun draws each part up to four times a frame, once for every shadow cascade. For a shadow only the shape counts, so
/// here a corner that several triangles share is kept once, and everything on a square of <see cref="Side"/> metres is one mesh.
/// The parts themselves then cast none; what is see-through or has holes in its picture (tape, wire mesh) goes on casting its
/// own. On Intel graphics this takes away most of what a map's shadows cost.
/// </summary>
public static class MapShadows
{
    const float Side = 12f;
    public const string Name = "Shadows";

    // -ds-part-shadows: every part casts its own, as until 1.22.17 (to compare); so with -ds-hide, which measures parts.
    static readonly bool Off = Array.Exists(Environment.GetCommandLineArgs(), a => a == "-ds-part-shadows" || a == "-ds-hide");

    /// <summary>Call it before the map's meshes are merged for drawing (they cannot be read any more after that).</summary>
    public static void Build(Transform root)
    {
        if (Off || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var squares = new Dictionary<(int, int), Square>();
        var corners = new List<Vector3>();
        var normals = new List<Vector3>();
        var triangles = new List<int>();
        int parts = 0, before = 0, after = 0;
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            var mesh = filter.sharedMesh;
            if (renderer == null || !renderer.enabled || renderer.shadowCastingMode != ShadowCastingMode.On || mesh == null || !mesh.isReadable) continue;
            if (renderer.sharedMaterial == null || renderer.sharedMaterial.renderQueue >= (int)RenderQueue.AlphaTest) continue;
            mesh.GetVertices(corners);
            mesh.GetNormals(normals);
            if (normals.Count != corners.Count) continue;
            var place = filter.transform.localToWorldMatrix;
            bool mirrored = place.determinant < 0f;
            for (int i = 0; i < corners.Count; i++)
            {
                corners[i] = place.MultiplyPoint3x4(corners[i]);
                normals[i] = place.MultiplyVector(normals[i]).normalized;
            }
            Bounds box = renderer.bounds;
            bool wide = Mathf.Max(box.size.x, box.size.z) > Side;   // a fence, a road: each square gets its own piece of it
            Square square = null;
            if (!wide) (square = At(squares, box.center)).NextPart();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(triangles, sub);
                for (int i = 0; i < triangles.Count; i += 3)
                {
                    int a = triangles[i], b = triangles[mirrored ? i + 2 : i + 1], c = triangles[mirrored ? i + 1 : i + 2];
                    if (wide) square = At(squares, (corners[a] + corners[b] + corners[c]) / 3f);
                    square.Add(corners[a], normals[a]);
                    square.Add(corners[b], normals[b]);
                    square.Add(corners[c], normals[c]);
                }
            }
            before += corners.Count;
            parts++;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        var parent = new GameObject(Name).transform;
        parent.SetParent(root, false);
        parent.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // the corners are where they are in the world
        foreach (var square in squares) after += square.Value.Show(parent, $"{Name} {square.Key.Item1} {square.Key.Item2}");
        Debug.Log($"[Map] The shadows of {parts} parts are {squares.Count} meshes: {before} corners are {after} ({watch.ElapsedMilliseconds} ms)");
    }

    static Square At(Dictionary<(int, int), Square> squares, Vector3 point)
    {
        var key = (Mathf.FloorToInt(point.x / Side), Mathf.FloorToInt(point.z / Side));
        if (!squares.TryGetValue(key, out var square)) squares[key] = square = new Square();
        return square;
    }

    class Square
    {
        readonly List<Vector3> corners = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<int> triangles = new List<int>(), next = new List<int>();
        int[] first = new int[256];   // which corner a place's list starts with, plus one (0: none); next goes on from there

        /// <summary>Corners are shared within a part only: two boxes that touch each keep their shape.</summary>
        public void NextPart() => from = corners.Count;
        int from;

        public void Add(Vector3 corner, Vector3 normal)
        {
            int place = Place(corner);
            for (int i = first[place] - 1; i >= from; i = next[i])
                if (corners[i].x == corner.x && corners[i].y == corner.y && corners[i].z == corner.z)
                {
                    normals[i] += normal;
                    triangles.Add(i);
                    return;
                }
            if (corners.Count >= first.Length)
            {
                first = new int[first.Length * 4];
                for (int i = 0; i < corners.Count; i++)
                {
                    int p = Place(corners[i]);
                    next[i] = first[p] - 1;
                    first[p] = i + 1;
                }
                place = Place(corner);
            }
            triangles.Add(corners.Count);
            next.Add(first[place] - 1);
            first[place] = corners.Count + 1;
            corners.Add(corner);
            normals.Add(normal);
        }

        int Place(Vector3 v)
        {
            int hash = v.x.GetHashCode() * 73856093 ^ v.y.GetHashCode() * 19349663 ^ v.z.GetHashCode() * 83492791;
            return (hash ^ (hash >> 15)) & (first.Length - 1);
        }

        public int Show(Transform parent, string name)
        {
            for (int i = 0; i < normals.Count; i++) normals[i] = normals[i].normalized;
            var mesh = new Mesh { name = name, indexFormat = corners.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(corners);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.UploadMeshData(true);
            var piece = new GameObject(name);
            piece.transform.SetParent(parent, false);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Effects.Mat(Color.white);
            renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return corners.Count;
        }
    }
}
