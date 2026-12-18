using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.View.Skin
{
    /// <summary>
    /// Builds a round 3D tube along a polyline that lies in the XY plane (the grid plane),
    /// with rounded corners and closed ends. Used for the arrow body.
    /// </summary>
    public static class TubeMeshBuilder
    {
        private static readonly List<Vector3> Clean = new List<Vector3>();
        private static readonly List<Vector3> Center = new List<Vector3>();
        private static readonly List<Vector3> Verts = new List<Vector3>();
        private static readonly List<Vector3> Normals = new List<Vector3>();
        private static readonly List<Vector2> Uvs = new List<Vector2>();
        private static readonly List<int> Tris = new List<int>();

        // Rings are built around the tangent using this "toward the camera" axis, so tubes never twist.
        private static readonly Vector3 Up = Vector3.back;

        /// <param name="tailCapRadius">
        /// 0 = flat end at the start of the polyline (the tail). Above 0 = a round ball of this radius
        /// centered on the tail point instead; equal to <paramref name="radius"/> it reads as a smooth rounded end.
        /// </param>
        public static void Build(Mesh mesh, IReadOnlyList<Vector3> polyline, float radius,
                                 float cornerRadius, int cornerSegments, int sides, float tailCapRadius = 0f)
        {
            mesh.Clear();
            RoundCorners(polyline, cornerRadius, cornerSegments, Center);
            if (Center.Count < 2) return;

            sides = Mathf.Max(3, sides);
            int ring = sides + 1; // one extra vertex per ring so the UV seam closes
            Verts.Clear(); Normals.Clear(); Uvs.Clear(); Tris.Clear();

            // Side of the tube
            float distance = 0f;
            for (int i = 0; i < Center.Count; i++)
            {
                if (i > 0) distance += Vector3.Distance(Center[i - 1], Center[i]);
                AddRing(Center[i], Tangent(i), radius, sides, distance, useRingNormals: true, capNormal: Vector3.zero);
            }
            for (int i = 0; i < Center.Count - 1; i++)
            for (int k = 0; k < sides; k++)
            {
                int v00 = i * ring + k, v01 = v00 + 1, v10 = v00 + ring, v11 = v10 + 1;
                Tris.Add(v00); Tris.Add(v01); Tris.Add(v11);
                Tris.Add(v00); Tris.Add(v11); Tris.Add(v10);
            }

            // Tail end: round ball or flat cap. Head end: flat (the head model sits there).
            if (tailCapRadius > 0f) AddSphere(Center[0], tailCapRadius, sides);
            else AddCap(0, faceForward: false, radius, sides);
            AddCap(Center.Count - 1, faceForward: true, radius, sides);

            mesh.SetVertices(Verts);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, Uvs);
            mesh.SetTriangles(Tris, 0);
            mesh.RecalculateBounds();
        }

        private static void AddRing(Vector3 p, Vector3 tangent, float radius, int sides, float v,
                                    bool useRingNormals, Vector3 capNormal)
        {
            Vector3 side = Vector3.Cross(Up, tangent).normalized;
            for (int k = 0; k <= sides; k++)
            {
                float angle = k / (float)sides * Mathf.PI * 2f;
                Vector3 dir = Mathf.Cos(angle) * side + Mathf.Sin(angle) * Up;
                Verts.Add(p + dir * radius);
                Normals.Add(useRingNormals ? dir : capNormal);
                Uvs.Add(new Vector2(k / (float)sides, v));
            }
        }

        private static void AddCap(int index, bool faceForward, float radius, int sides)
        {
            Vector3 t = Tangent(index);
            Vector3 normal = faceForward ? t : -t;

            int center = Verts.Count;
            Verts.Add(Center[index]);
            Normals.Add(normal);
            Uvs.Add(new Vector2(0.5f, 0.5f));
            AddRing(Center[index], t, radius, sides, 0f, useRingNormals: false, capNormal: normal);

            for (int k = 0; k < sides; k++)
            {
                int a = center + 1 + k, b = a + 1;
                if (faceForward) { Tris.Add(center); Tris.Add(a); Tris.Add(b); }
                else { Tris.Add(center); Tris.Add(b); Tris.Add(a); }
            }
        }

        /// <summary>A UV sphere. Where it overlaps the tube the tube hides it, so only the rounded end shows.</summary>
        private static void AddSphere(Vector3 center, float radius, int sides)
        {
            int slices = sides;                      // around
            int stacks = Mathf.Max(3, sides / 2);    // pole to pole
            int start = Verts.Count;

            for (int i = 0; i <= stacks; i++)
            {
                float phi = Mathf.PI * i / stacks;   // 0 at the top pole, PI at the bottom
                float y = Mathf.Cos(phi), r = Mathf.Sin(phi);
                for (int k = 0; k <= slices; k++)
                {
                    float theta = Mathf.PI * 2f * k / slices;
                    var n = new Vector3(r * Mathf.Cos(theta), y, r * Mathf.Sin(theta));
                    Verts.Add(center + n * radius);
                    Normals.Add(n);
                    Uvs.Add(new Vector2(k / (float)slices, i / (float)stacks));
                }
            }

            int row = slices + 1;
            for (int i = 0; i < stacks; i++)
            for (int k = 0; k < slices; k++)
            {
                int a = start + i * row + k, b = a + 1, c = a + row, d = c + 1;
                // Clockwise seen from outside, so the faces point outward.
                Tris.Add(a); Tris.Add(b); Tris.Add(d);
                Tris.Add(a); Tris.Add(d); Tris.Add(c);
            }
        }

        private static Vector3 Tangent(int i)
        {
            int last = Center.Count - 1;
            Vector3 t = i == 0 ? Center[1] - Center[0]
                      : i == last ? Center[last] - Center[last - 1]
                      : Center[i + 1] - Center[i - 1];
            return t.sqrMagnitude > 1e-10f ? t.normalized : Vector3.right;
        }

        /// <summary>Copies the polyline, replacing each bend with a smooth curve of the given radius.</summary>
        private static void RoundCorners(IReadOnlyList<Vector3> input, float cornerRadius, int segments, List<Vector3> output)
        {
            Clean.Clear();
            output.Clear();
            foreach (var p in input) AddUnique(Clean, p);
            if (Clean.Count < 2) { output.AddRange(Clean); return; }

            output.Add(Clean[0]);
            for (int i = 1; i < Clean.Count - 1; i++)
            {
                Vector3 p0 = Clean[i - 1], p1 = Clean[i], p2 = Clean[i + 1];
                Vector3 d1 = p1 - p0, d2 = p2 - p1;
                float l1 = d1.magnitude, l2 = d2.magnitude;
                d1 /= l1; d2 /= l2;

                bool straight = Vector3.Cross(d1, d2).sqrMagnitude < 1e-6f;
                float r = Mathf.Min(cornerRadius, l1 * 0.5f, l2 * 0.5f);
                if (straight || r < 1e-4f || segments < 1) { AddUnique(output, p1); continue; }

                Vector3 a = p1 - d1 * r, b = p1 + d2 * r;
                for (int s = 0; s <= segments; s++)
                {
                    float t = s / (float)segments;
                    float u = 1f - t;
                    AddUnique(output, u * u * a + 2f * u * t * p1 + t * t * b); // quadratic Bezier through the corner
                }
            }
            AddUnique(output, Clean[Clean.Count - 1]);
        }

        private static void AddUnique(List<Vector3> list, Vector3 p)
        {
            if (list.Count == 0 || (list[list.Count - 1] - p).sqrMagnitude > 1e-8f) list.Add(p);
        }
    }
}
