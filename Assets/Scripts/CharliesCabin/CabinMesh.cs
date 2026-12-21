using UnityEngine;

namespace CharliesCabin
{
    internal static class CabinMesh
    {
        private const int FondantRings = 23;
        private const int FondantSides = 10;
        private static readonly Vector2[] Circle = MakeCircle();
        private static readonly Vector2[] FondantUv = MakeFondantUv();
        private static readonly int[] FondantTriangles = MakeFondantTriangles();

        // Vertices belong to the ingredient, while topology is immutable and shared.
        // A reshape must not allocate three arrays or clear/re-upload the index buffer.
        internal sealed class FondantBuffer
        {
            internal readonly Vector3[] Vertices = new Vector3[FondantRings * FondantSides + 2];
            internal bool Initialized;
        }

        private static readonly Vector3[] FaceNormals =
        {
            Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
        };

        public static Mesh RoundedBlock(Vector3 size, float radius, int resolution)
        {
            resolution = Mathf.Clamp(resolution, 1, 64);
            size = new Vector3(Mathf.Max(.001f, size.x), Mathf.Max(.001f, size.y), Mathf.Max(.001f, size.z));
            var half = size * 0.5f;
            radius = Mathf.Clamp(radius, 0f, Mathf.Min(half.x, half.y, half.z));
            var inner = half - Vector3.one * radius;
            int stride = resolution + 1;
            var vertices = new Vector3[6 * stride * stride];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[6 * resolution * resolution * 6];
            int next = 0;
            for (int face = 0; face < FaceNormals.Length; face++)
            {
                Vector3 normal = FaceNormals[face];
                Vector3 u = Mathf.Abs(normal.y) > 0.5f ? Vector3.right : Vector3.Cross(Vector3.up, normal);
                Vector3 v = Vector3.Cross(normal, u);
                int offset = face * stride * stride;
                for (int row = 0; row < stride; row++)
                {
                    for (int column = 0; column < stride; column++)
                    {
                        int index = offset + row * stride + column;
                        uv[index] = new Vector2((float)column / resolution, (float)row / resolution);
                        Vector3 cube = normal + u * (2f * column / resolution - 1f) + v * (2f * row / resolution - 1f);
                        Vector3 point = Vector3.Scale(cube, half);
                        Vector3 core = new Vector3(Mathf.Clamp(point.x, -inner.x, inner.x),
                            Mathf.Clamp(point.y, -inner.y, inner.y), Mathf.Clamp(point.z, -inner.z, inner.z));
                        vertices[index] = core + (point - core).normalized * radius;
                        if (row == resolution || column == resolution)
                            continue;
                        triangles[next++] = index;
                        triangles[next++] = index + 1;
                        triangles[next++] = index + stride;
                        triangles[next++] = index + 1;
                        triangles[next++] = index + stride + 1;
                        triangles[next++] = index + stride;
                    }
                }
            }
            var mesh = new Mesh { name = "Rounded block", vertices = vertices, triangles = triangles, uv = uv };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static void UpdateFondant(Mesh mesh, Vector3[] points, float radius, FondantBuffer buffer)
        {
            Vector3[] vertices = buffer.Vertices;
            Vector3 previousTangent = (points[3] - points[0]).normalized;
            if (previousTangent.sqrMagnitude < .5f) previousTangent = Vector3.right;
            Vector3 right = Vector3.zero;
            for (int ring = 0; ring < FondantRings; ring++)
            {
                float t = (float)ring / (FondantRings - 1);
                Vector3 center = PointOnCurve(points, t);
                Vector3 tangent = TangentOnCurve(points, t).normalized;
                if (tangent.sqrMagnitude < .5f) tangent = previousTangent;
                // Parallel transport keeps adjacent rings continuous when the curve
                // passes through vertical. Switching reference axes per ring twists it.
                right = Vector3.ProjectOnPlane(right, tangent);
                if (right.sqrMagnitude < .0001f)
                    right = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < .92f ? Vector3.up : Vector3.forward);
                right.Normalize();
                Vector3 up = Vector3.Cross(tangent, right);
                previousTangent = tangent;
                for (int side = 0; side < FondantSides; side++)
                {
                    vertices[ring * FondantSides + side] = center + radius * (right * Circle[side].x + up * Circle[side].y);
                }
            }
            int startCenter = vertices.Length - 2;
            int endCenter = vertices.Length - 1;
            vertices[startCenter] = points[0];
            vertices[endCenter] = points[3];

            mesh.vertices = vertices;
            if (!buffer.Initialized)
            {
                mesh.triangles = FondantTriangles;
                mesh.uv = FondantUv;
                buffer.Initialized = true;
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        public static Vector3 PointOnCurve(Vector3[] points, float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return u * u * u * points[0] + 3f * u * u * t * points[1] +
                3f * u * t * t * points[2] + t * t * t * points[3];
        }

        internal static Vector3 TangentOnCurve(Vector3[] points, float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return 3f * (u * u * (points[1] - points[0]) + 2f * u * t * (points[2] - points[1]) +
                t * t * (points[3] - points[2]));
        }

        private static Vector2[] MakeCircle()
        {
            var circle = new Vector2[FondantSides];
            for (int side = 0; side < circle.Length; side++)
            {
                float angle = side * Mathf.PI * 2f / FondantSides;
                circle[side] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return circle;
        }

        private static Vector2[] MakeFondantUv()
        {
            var uv = new Vector2[FondantRings * FondantSides + 2];
            for (int ring = 0; ring < FondantRings; ring++)
                for (int side = 0; side < FondantSides; side++)
                    uv[ring * FondantSides + side] = new Vector2((float)ring / (FondantRings - 1), (float)side / FondantSides);
            return uv;
        }

        private static int[] MakeFondantTriangles()
        {
            var triangles = new int[(FondantRings - 1) * FondantSides * 6 + FondantSides * 6];
            int next = 0;
            for (int ring = 0; ring < FondantRings - 1; ring++)
                for (int side = 0; side < FondantSides; side++)
                {
                    int index = ring * FondantSides + side;
                    int adjacent = ring * FondantSides + (side + 1) % FondantSides;
                    triangles[next++] = index;
                    triangles[next++] = adjacent;
                    triangles[next++] = index + FondantSides;
                    triangles[next++] = adjacent;
                    triangles[next++] = adjacent + FondantSides;
                    triangles[next++] = index + FondantSides;
                }
            int startCenter = FondantRings * FondantSides;
            int lastRing = (FondantRings - 1) * FondantSides;
            for (int side = 0; side < FondantSides; side++)
            {
                int adjacent = (side + 1) % FondantSides;
                triangles[next++] = startCenter;
                triangles[next++] = adjacent;
                triangles[next++] = side;
                triangles[next++] = startCenter + 1;
                triangles[next++] = lastRing + side;
                triangles[next++] = lastRing + adjacent;
            }
            return triangles;
        }
    }
}
