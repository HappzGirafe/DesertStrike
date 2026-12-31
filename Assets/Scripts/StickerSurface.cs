using System.Collections.Generic;
using UnityEngine;

/// <summary>Pick any visible face and clip a sticker to the nearby weapon surface.</summary>
sealed class StickerSurface
{
    readonly List<StickerSearch.Part> parts;
    public Bounds Bounds { get; }

    public StickerSurface(Transform root)
    {
        parts = StickerSpots.PartsOf(root);
        var bounds = new Bounds();
        bool first = true;
        foreach (var part in parts)
            foreach (var point in part.Points)
            {
                if (first) bounds = new Bounds(point, Vector3.zero);
                else bounds.Encapsulate(point);
                first = false;
            }
        Bounds = bounds;
    }

    public bool Pick(Ray ray, out WeaponStickers.Placement hit)
    {
        hit = default;
        if (!Raycast(ray, float.MaxValue, out var point, out var normal)) return false;
        hit = new WeaponStickers.Placement
        {
            Anchor = new Vector3(Mathf.InverseLerp(Bounds.min.x, Bounds.max.x, point.x),
                                 Mathf.InverseLerp(Bounds.min.y, Bounds.max.y, point.y),
                                 Mathf.InverseLerp(Bounds.min.z, Bounds.max.z, point.z)),
            Normal = normal, OnSurface = true, Size = 1f,
        };
        return true;
    }

    bool Raycast(Ray ray, float limit, out Vector3 point, out Vector3 normal)
    {
        point = normal = Vector3.zero;
        bool found = false;
        foreach (var part in parts)
            for (int i = 0; i < part.Triangles.Length; i += 3)
            {
                Vector3 a = part.Points[part.Triangles[i]], b = part.Points[part.Triangles[i + 1]], c = part.Points[part.Triangles[i + 2]];
                Vector3 ab = b - a, ac = c - a;
                Vector3 cross = Vector3.Cross(ray.direction, ac);
                float det = Vector3.Dot(ab, cross);
                if (det <= 1e-10f) continue;
                Vector3 start = ray.origin - a;
                float u = Vector3.Dot(start, cross) / det;
                if (u < 0f || u > 1f) continue;
                Vector3 across = Vector3.Cross(start, ab);
                float v = Vector3.Dot(ray.direction, across) / det;
                if (v < 0f || u + v > 1f) continue;
                float distance = Vector3.Dot(ac, across) / det;
                if (distance < 0f || distance >= limit) continue;
                point = ray.GetPoint(distance);
                normal = Vector3.Cross(ab, ac).normalized;
                limit = distance;
                found = true;
            }
        return found;
    }

    /// <summary>How a letter that is not turned lies on a face: its right and its top. Up, or on top of the gun and
    /// underneath to the muzzle.</summary>
    public static (Vector3 Right, Vector3 Up) Axes(Vector3 normal)
    {
        Vector3 up = Mathf.Abs(normal.y) > 0.92f ? Vector3.forward : Vector3.up;
        Vector3 right = Vector3.Cross(normal, up).normalized;
        return (right, Vector3.Cross(right, normal));
    }

    public Mesh Project(WeaponStickers.Placement placement, Mesh original, bool longGun)
    {
        Vector3 normal = placement.OnSurface ? placement.Normal : Vector3.left;
        if (!placement.OnSurface && original == null) return null;
        Vector3 point = placement.OnSurface ? Bounds.min + Vector3.Scale(Bounds.size, placement.Anchor) : original.bounds.center;
        float size = placement.OnSurface ? (longGun ? 0.066f : 0.046f)
            : Mathf.Max(original.bounds.size.y, original.bounds.size.z);
        size *= placement.Size > 0f ? placement.Size : 1f;
        float depth = Mathf.Max(0.018f, size * 0.36f);
        if (!Raycast(new Ray(point + normal * depth, -normal), depth * 2f, out point, out normal)) return null;

        var (right, up) = Axes(normal);
        if (placement.Turn != 0f)
        {
            float sin = Mathf.Sin(placement.Turn * Mathf.Deg2Rad), cos = Mathf.Cos(placement.Turn * Mathf.Deg2Rad);
            (right, up) = (right * cos - up * sin, up * cos + right * sin);
        }
        float half = size * 0.5f;
        var verts = new List<Vector3>();
        var uv = new List<Vector2>();
        var indices = new List<int>();
        var poly = new List<Vector3>(9);
        var scratch = new List<Vector3>(9);

        Vector3 Local(Vector3 p)
        {
            p -= point;
            return new Vector3(Vector3.Dot(p, right), Vector3.Dot(p, up), Vector3.Dot(p, normal));
        }

        foreach (var part in parts)
            for (int i = 0; i < part.Triangles.Length; i += 3)
            {
                Vector3 a = part.Points[part.Triangles[i]], b = part.Points[part.Triangles[i + 1]], c = part.Points[part.Triangles[i + 2]];
                Vector3 face = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(face, normal) < 0.35f) continue;
                poly.Clear();
                poly.Add(Local(a)); poly.Add(Local(b)); poly.Add(Local(c));
                for (int axis = 0; axis < 3 && poly.Count >= 3; axis++)
                {
                    float limit = axis == 2 ? depth : half;
                    Clip(poly, scratch, axis, 1f, limit);
                    Clip(scratch, poly, axis, -1f, limit);
                }
                if (poly.Count < 3) continue;
                int first = verts.Count;
                foreach (var p in poly)
                {
                    verts.Add(point + p.x * right + p.y * up + p.z * normal + face * StickerSearch.Lift);
                    uv.Add(new Vector2(p.x / size + 0.5f, p.y / size + 0.5f));
                }
                for (int j = 1; j < poly.Count - 1; j++)
                {
                    indices.Add(first); indices.Add(first + j); indices.Add(first + j + 1);
                }
            }
        if (indices.Count == 0) return null;
        var mesh = new Mesh { name = "Placed sticker" };
        if (verts.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        return mesh;
    }

    static void Clip(List<Vector3> from, List<Vector3> result, int axis, float sign, float limit)
    {
        result.Clear();
        if (from.Count == 0) return;
        Vector3 previous = from[from.Count - 1];
        float oldDistance = limit - previous[axis] * sign;
        foreach (var next in from)
        {
            float distance = limit - next[axis] * sign;
            if ((oldDistance >= 0f) != (distance >= 0f))
                result.Add(Vector3.LerpUnclamped(previous, next, oldDistance / (oldDistance - distance)));
            if (distance >= 0f) result.Add(next);
            previous = next;
            oldDistance = distance;
        }
    }
}
