using OpenMetaverse;
using OpenMetaverse.Rendering;

namespace Heimdall.SceneRenderer;

/// <summary>
/// HB-16 spike mesher: an ORIGINAL implementation of the IRendering contract
/// surface (same input/output types the pinned LibreMetaverse 2.6.4 package
/// declares) for the standard prim shapes. The pinned NuGet package ships the
/// IRendering interface and FacetedMesh types but NO concrete mesher (the
/// upstream Meshmerizer/PrimMesher projects are not in the package), so this
/// class produces FacetedMesh geometry from Primitive.PrimData directly.
/// Supported subset (honest): profiles Square/Circle/IsoTriangle/EqualTriangle/
/// RightTriangle extruded along a Line path, HalfCircle revolved (sphere);
/// path taper (via PathBeginScale/PathEndScale), twist, shear applied.
/// NOT in the spike subset: profile/path cuts, hollow, path skew/radius offset,
/// Circle/Circle2 paths (torus/tube), sculpts, LL mesh assets. Scale is baked
/// into vertices; the caller applies Rotation + Position.
/// Face order: extrusion sides first (box 0-3, prism 0-2, cylinder side = 0),
/// then top cap, then bottom cap; sphere = single face 0.
/// </summary>
public static class HouseMesher
{
    const int CircleSegments = 24;
    const int PathSteps = 8;

    public static FacetedMesh GenerateFacetedMesh(Primitive prim)
    {
        var pd = prim.PrimData;
        var mesh = new FacetedMesh { Prim = prim };
        if (pd.ProfileCurve == ProfileCurve.HalfCircle && pd.PathCurve == PathCurve.Line)
        {
            mesh.Faces.Add(RevolveSphere(prim));
            return mesh;
        }
        var profile = ProfilePoints(pd.ProfileCurve);
        bool wrap = pd.ProfileCurve == ProfileCurve.Circle;
        // Rings along the path (Z axis), bottom (PathBegin) to top (PathEnd).
        var rings = new List<(float x, float y, float z)[]>();
        float z0 = -0.5f + pd.PathBegin, z1 = -0.5f + pd.PathEnd;
        for (int k = 0; k <= PathSteps; k++)
        {
            float t = (float)k / PathSteps;
            float z = z0 + (z1 - z0) * t;
            float sx = pd.PathBeginScale.X + (pd.PathEndScale.X - pd.PathBeginScale.X) * t;
            float sy = pd.PathBeginScale.Y + (pd.PathEndScale.Y - pd.PathBeginScale.Y) * t;
            double twist = pd.PathTwistBegin + (pd.PathTwist - pd.PathTwistBegin) * t;
            double ct = Math.Cos(twist), st = Math.Sin(twist);
            var ring = new (float, float, float)[profile.Count];
            for (int i = 0; i < profile.Count; i++)
            {
                float px = profile[i].x * sx, py = profile[i].y * sy;
                float rx = (float)(px * ct - py * st), ry = (float)(px * st + py * ct);
                ring[i] = (rx + pd.PathShearX * t, ry + pd.PathShearY * t, z);
            }
            rings.Add(ring);
        }
        int n = profile.Count;
        int edgeCount = wrap ? n : n - 1;
        var sideFaces = new List<Face>();
        if (wrap)
        {
            sideFaces.Add(NewFace()); // whole cylinder side = face 0
        }
        else
        {
            for (int e = 0; e < edgeCount; e++) sideFaces.Add(NewFace());
        }
        for (int e = 0; e < edgeCount; e++)
        {
            int a = e, b = (e + 1) % n;
            var face = wrap ? sideFaces[0] : sideFaces[e];
            int vbase = face.Vertices.Count;
            // one quad strip per edge across all rings
            for (int k = 0; k <= PathSteps; k++)
            {
                float v = (float)k / PathSteps;
                float u0 = wrap ? (float)e / edgeCount : 0f;
                float u1 = wrap ? (float)(e + 1) / edgeCount : 1f;
                face.Vertices.Add(MkVertex(rings[k][a], prim.Scale, u0, v));
                face.Vertices.Add(MkVertex(rings[k][b], prim.Scale, u1, v));
            }
            for (int k = 0; k < PathSteps; k++)
            {
                int i0 = vbase + k * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                AddIdx(face, i0, i1, i2, i1, i3, i2);
            }
        }
        foreach (var f in sideFaces) mesh.Faces.Add(f);
        // Caps (top then bottom) as triangle fans.
        mesh.Faces.Add(Cap(rings[PathSteps], prim, top: true));
        mesh.Faces.Add(Cap(rings[0], prim, top: false));
        // Assign texture faces + ids.
        for (int i = 0; i < mesh.Faces.Count; i++)
        {
            var f = mesh.Faces[i]; // Face is a struct: mutate a copy, store it back
            f.ID = i;
            f.TextureFace = prim.Textures?.GetFace((uint)i) ?? prim.Textures?.DefaultTexture;
            mesh.Faces[i] = f;
        }
        return mesh;
    }

    static Face Cap((float x, float y, float z)[] ring, Primitive prim, bool top)
    {
        var face = NewFace();
        float z = ring[0].z;
        face.Vertices.Add(MkVertex((0f, 0f, z), prim.Scale, 0.5f, 0.5f));
        for (int i = 0; i < ring.Length; i++)
            face.Vertices.Add(MkVertex(ring[i], prim.Scale, ring[i].x + 0.5f, ring[i].y + 0.5f));
        for (int i = 0; i < ring.Length; i++)
        {
            int a = 1 + i, b = 1 + (i + 1) % ring.Length;
            if (top) AddIdx(face, 0, a, b);
            else AddIdx(face, 0, b, a);
        }
        return face;
    }

    static Face RevolveSphere(Primitive prim)
    {
        var face = NewFace();
        const int latSteps = 12, lonSteps = 24;
        for (int i = 0; i <= latSteps; i++)
        {
            double phi = -Math.PI / 2 + Math.PI * i / latSteps; // -90..90 deg
            float r = (float)(0.5 * Math.Cos(phi));
            float z = (float)(0.5 * Math.Sin(phi));
            for (int j = 0; j <= lonSteps; j++)
            {
                double th = 2 * Math.PI * j / lonSteps;
                var p = ((float)(r * Math.Cos(th)), (float)(r * Math.Sin(th)), z);
                face.Vertices.Add(MkVertex(p, prim.Scale, (float)j / lonSteps, (float)i / latSteps));
            }
        }
        for (int i = 0; i < latSteps; i++)
        for (int j = 0; j < lonSteps; j++)
        {
            int a = i * (lonSteps + 1) + j, b = a + 1, c = a + lonSteps + 1, d = c + 1;
            AddIdx(face, a, b, c, b, d, c);
        }
        face.ID = 0;
        face.TextureFace = prim.Textures?.DefaultTexture;
        return face;
    }

    static Face NewFace() => new Face { Vertices = new List<Vertex>(), Indices = new List<ushort>() };

    static void AddIdx(Face face, params int[] idx)
    {
        foreach (var i in idx) face.Indices.Add((ushort)i);
    }

    static Vertex MkVertex((float x, float y, float z) p, Vector3 scale, float u, float v)
        => new Vertex { Position = new Vector3(p.x * scale.X, p.y * scale.Y, p.z * scale.Z), TexCoord = new Vector2(u, v) };

    static List<(float x, float y)> ProfilePoints(ProfileCurve curve)
    {
        switch (curve)
        {
            case ProfileCurve.Square:
                return new() { (-0.5f, -0.5f), (0.5f, -0.5f), (0.5f, 0.5f), (-0.5f, 0.5f) };
            case ProfileCurve.Circle:
                var pts = new List<(float, float)>();
                for (int i = 0; i < CircleSegments; i++)
                {
                    double a = 2 * Math.PI * i / CircleSegments;
                    pts.Add(((float)(0.5 * Math.Cos(a)), (float)(0.5 * Math.Sin(a))));
                }
                return pts;
            case ProfileCurve.IsoTriangle:
                return new() { (-0.5f, -0.5f), (0.5f, -0.5f), (0f, 0.5f) };
            case ProfileCurve.EqualTriangle:
                return new() { (-0.5f, -0.433f), (0.5f, -0.433f), (0f, 0.433f) };
            case ProfileCurve.RightTriangle:
                return new() { (-0.5f, -0.5f), (0.5f, -0.5f), (-0.5f, 0.5f) };
            default:
                throw new NotSupportedException("profile curve not in spike subset: " + curve);
        }
    }
}
