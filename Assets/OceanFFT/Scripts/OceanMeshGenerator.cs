using UnityEngine;
using UnityEngine.Rendering;

namespace OceanFFT
{
    /// <summary>
    /// Generates parametric planar meshes for ocean tiles with automatic UInt32 index format switching
    /// and conservative wave bounds for frustum culling.
    /// </summary>
    public static class OceanMeshGenerator
    {
        public const int Max16BitVertices = 65535;

        public static Mesh BuildTileMesh(int meshResolution, float patchSize, float maxWaveHeight, float maxHorizontalDisplacement, Mesh targetMesh = null)
        {
            int res = Mathf.Clamp(meshResolution, 4, 512);
            int stride = res + 1;
            int vertexCount = stride * stride;
            int quadCount = res * res;
            int indexCount = quadCount * 6;

            Mesh mesh = targetMesh != null ? targetMesh : new Mesh();
            mesh.Clear();
            mesh.name = $"OceanTile_{res}x{res}";
            mesh.indexFormat = vertexCount > Max16BitVertices ? IndexFormat.UInt32 : IndexFormat.UInt16;

            Vector3[] vertices = new Vector3[vertexCount];
            Vector3[] normals = new Vector3[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];

            float halfSize = patchSize * 0.5f;
            float invRes = 1f / res;

            int vIdx = 0;
            for (int z = 0; z < stride; z++)
            {
                float tz = z * invRes;
                float posZ = tz * patchSize - halfSize;

                for (int x = 0; x < stride; x++)
                {
                    float tx = x * invRes;
                    float posX = tx * patchSize - halfSize;

                    vertices[vIdx] = new Vector3(posX, 0f, posZ);
                    normals[vIdx] = Vector3.up;
                    uvs[vIdx] = new Vector2(tx, tz);
                    vIdx++;
                }
            }

            int[] triangles = new int[indexCount];
            int tIdx = 0;
            for (int z = 0; z < res; z++)
            {
                int row = z * stride;
                int nextRow = (z + 1) * stride;

                for (int x = 0; x < res; x++)
                {
                    int i0 = row + x;
                    int i1 = nextRow + x;
                    int i2 = row + x + 1;
                    int i3 = nextRow + x + 1;

                    // Clockwise winding from +Y top-down view
                    triangles[tIdx++] = i0;
                    triangles[tIdx++] = i1;
                    triangles[tIdx++] = i2;

                    triangles[tIdx++] = i1;
                    triangles[tIdx++] = i3;
                    triangles[tIdx++] = i2;
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0, false);

            UpdateMeshBounds(mesh, patchSize, maxWaveHeight, maxHorizontalDisplacement);
            return mesh;
        }

        public static void UpdateMeshBounds(Mesh mesh, float patchSize, float maxWaveHeight, float maxHorizontalDisplacement)
        {
            if (mesh == null)
                return;

            float safeHeight = Mathf.Max(maxWaveHeight, 2f) * 2f + 2f;
            float safeHoriz = Mathf.Max(maxHorizontalDisplacement, 1f) * 2f;
            mesh.bounds = new Bounds(
                Vector3.zero,
                new Vector3(patchSize + safeHoriz, safeHeight, patchSize + safeHoriz)
            );
        }
    }
}
