using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Until5AM.Editor.ThaiHouseMap
{
    /// <summary>
    /// Generates and caches procedural meshes for the traditional Thai house,
    /// courtyard props, terrain ground, and surrounding tropical forest.
    /// </summary>
    public static class ThaiHouseMeshFactory
    {
        private const string MeshFolder = "Assets/Meshes/ThaiHouse";

        public static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Meshes"))
                AssetDatabase.CreateFolder("Assets", "Meshes");
            if (!AssetDatabase.IsValidFolder(MeshFolder))
                AssetDatabase.CreateFolder("Assets/Meshes", "ThaiHouse");
        }

        private static Mesh SaveOrLoadMesh(string assetName, System.Func<Mesh> creator)
        {
            EnsureFolder();
            string path = $"{MeshFolder}/{assetName}.asset";
            Mesh freshMesh = creator();
            freshMesh.name = assetName;

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(freshMesh, existing);
                existing.name = assetName;
                Object.DestroyImmediate(freshMesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(freshMesh, path);
            return freshMesh;
        }

        /// <summary>
        /// Steep traditional Thai gable roof with slightly flared eaves (หลังคาทรงจั่วสูง).
        /// Length runs along Z, width spans X, peak along Y.
        /// </summary>
        public static Mesh CreateThaiRoofMesh(string assetName, float width, float length, float ridgeHeight, float eaveDrop, float thickness)
        {
            return SaveOrLoadMesh(assetName, () =>
            {
                Mesh mesh = new Mesh();
                List<Vector3> verts = new List<Vector3>();
                List<Vector2> uvs = new List<Vector2>();
                List<int> tris = new List<int>();

                float halfW = width * 0.5f;
                float halfL = length * 0.5f;
                int stepsX = 8; // curve subdivisions per slope for subtle Thai eave flare

                // Build left (-X) and right (+X) roof slopes with thickness
                for (int side = -1; side <= 1; side += 2)
                {
                    int baseTop = verts.Count;
                    for (int i = 0; i <= stepsX; i++)
                    {
                        float t = i / (float)stepsX; // 0 = ridge, 1 = eave
                        float x = side * (t * halfW);
                        // Gentle concave Thai roof curve: steeper near ridge, flares out near eave
                        float y = ridgeHeight * Mathf.Pow(1f - t, 1.25f) - eaveDrop * t * t;

                        verts.Add(new Vector3(x, y, -halfL));
                        uvs.Add(new Vector2(0f, t * 4f));

                        verts.Add(new Vector3(x, y, halfL));
                        uvs.Add(new Vector2(length * 0.45f, t * 4f));
                    }

                    for (int i = 0; i < stepsX; i++)
                    {
                        int a = baseTop + i * 2;
                        int b = a + 1;
                        int c = a + 2;
                        int d = a + 3;

                        if (side > 0)
                        {
                            tris.Add(a); tris.Add(b); tris.Add(c);
                            tris.Add(b); tris.Add(d); tris.Add(c);
                        }
                        else
                        {
                            tris.Add(a); tris.Add(c); tris.Add(b);
                            tris.Add(b); tris.Add(c); tris.Add(d);
                        }
                    }

                    // Underside of roof slope
                    int baseBot = verts.Count;
                    for (int i = 0; i <= stepsX; i++)
                    {
                        float t = i / (float)stepsX;
                        float x = side * (t * halfW);
                        float y = ridgeHeight * Mathf.Pow(1f - t, 1.25f) - eaveDrop * t * t - thickness;

                        verts.Add(new Vector3(x, y, -halfL));
                        uvs.Add(new Vector2(0f, t * 4f));

                        verts.Add(new Vector3(x, y, halfL));
                        uvs.Add(new Vector2(length * 0.45f, t * 4f));
                    }

                    for (int i = 0; i < stepsX; i++)
                    {
                        int a = baseBot + i * 2;
                        int b = a + 1;
                        int c = a + 2;
                        int d = a + 3;

                        if (side > 0)
                        {
                            tris.Add(a); tris.Add(c); tris.Add(b);
                            tris.Add(b); tris.Add(c); tris.Add(d);
                        }
                        else
                        {
                            tris.Add(a); tris.Add(b); tris.Add(c);
                            tris.Add(b); tris.Add(d); tris.Add(c);
                        }
                    }

                    // Front and back gable edge thickness caps
                    for (int endSign = -1; endSign <= 1; endSign += 2)
                    {
                        float z = endSign * halfL;
                        int edgeStart = verts.Count;
                        for (int i = 0; i <= stepsX; i++)
                        {
                            float t = i / (float)stepsX;
                            float x = side * (t * halfW);
                            float yTop = ridgeHeight * Mathf.Pow(1f - t, 1.25f) - eaveDrop * t * t;
                            verts.Add(new Vector3(x, yTop, z));
                            uvs.Add(new Vector2(t, 1f));
                            verts.Add(new Vector3(x, yTop - thickness, z));
                            uvs.Add(new Vector2(t, 0f));
                        }

                        for (int i = 0; i < stepsX; i++)
                        {
                            int a = edgeStart + i * 2;
                            int b = a + 1;
                            int c = a + 2;
                            int d = a + 3;

                            bool flip = (side > 0) ^ (endSign > 0);
                            if (flip)
                            {
                                tris.Add(a); tris.Add(c); tris.Add(b);
                                tris.Add(b); tris.Add(c); tris.Add(d);
                            }
                            else
                            {
                                tris.Add(a); tris.Add(b); tris.Add(c);
                                tris.Add(b); tris.Add(d); tris.Add(c);
                            }
                        }
                    }

                    // Outer eave fascia cap
                    float eaveX = side * halfW;
                    float eaveY = -eaveDrop;
                    int fIdx = verts.Count;
                    verts.Add(new Vector3(eaveX, eaveY, -halfL)); uvs.Add(new Vector2(0f, 1f));
                    verts.Add(new Vector3(eaveX, eaveY, halfL)); uvs.Add(new Vector2(length, 1f));
                    verts.Add(new Vector3(eaveX, eaveY - thickness, -halfL)); uvs.Add(new Vector2(0f, 0f));
                    verts.Add(new Vector3(eaveX, eaveY - thickness, halfL)); uvs.Add(new Vector2(length, 0f));
                    if (side > 0)
                    {
                        tris.Add(fIdx); tris.Add(fIdx + 1); tris.Add(fIdx + 2);
                        tris.Add(fIdx + 1); tris.Add(fIdx + 3); tris.Add(fIdx + 2);
                    }
                    else
                    {
                        tris.Add(fIdx); tris.Add(fIdx + 2); tris.Add(fIdx + 1);
                        tris.Add(fIdx + 1); tris.Add(fIdx + 2); tris.Add(fIdx + 3);
                    }
                }

                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>
        /// Triangular gable wall (หน้าจั่ว) with subtle thickness to close the front/back of the Thai roof.
        /// </summary>
        public static Mesh CreateGableTriangleMesh(string assetName, float baseWidth, float height, float depth)
        {
            return SaveOrLoadMesh(assetName, () =>
            {
                Mesh mesh = new Mesh();
                float hw = baseWidth * 0.5f;
                float hd = depth * 0.5f;

                Vector3[] verts =
                {
                    // Front (+Z)
                    new Vector3(-hw, 0f, hd),
                    new Vector3(hw, 0f, hd),
                    new Vector3(0f, height, hd),
                    // Back (-Z)
                    new Vector3(-hw, 0f, -hd),
                    new Vector3(hw, 0f, -hd),
                    new Vector3(0f, height, -hd),
                    // Left slope
                    new Vector3(-hw, 0f, -hd),
                    new Vector3(-hw, 0f, hd),
                    new Vector3(0f, height, hd),
                    new Vector3(0f, height, -hd),
                    // Right slope
                    new Vector3(hw, 0f, hd),
                    new Vector3(hw, 0f, -hd),
                    new Vector3(0f, height, -hd),
                    new Vector3(0f, height, hd),
                    // Bottom
                    new Vector3(-hw, 0f, -hd),
                    new Vector3(hw, 0f, -hd),
                    new Vector3(hw, 0f, hd),
                    new Vector3(-hw, 0f, hd),
                };

                Vector2[] uvs =
                {
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f),
                    new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0.5f, 1f),
                    new Vector2(0f, 0f), new Vector2(0.2f, 0f), new Vector2(0.2f, 1f), new Vector2(0f, 1f),
                    new Vector2(0f, 0f), new Vector2(0.2f, 0f), new Vector2(0.2f, 1f), new Vector2(0f, 1f),
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0.2f), new Vector2(0f, 0.2f),
                };

                int[] tris =
                {
                    0, 2, 1,
                    3, 4, 5,
                    6, 7, 8, 6, 8, 9,
                    10, 11, 12, 10, 12, 13,
                    14, 15, 16, 14, 16, 17
                };

                mesh.vertices = verts;
                mesh.uv = uvs;
                mesh.triangles = tris;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>
        /// Sculpted ground mesh: flat in the central clearing around the Thai house,
        /// gently rolling hills further out in the surrounding forest.
        /// </summary>
        public static Mesh CreateGroundMesh(string assetName, float mapSize, float clearingRadius, int resolution, int seed)
        {
            return SaveOrLoadMesh(assetName, () =>
            {
                Mesh mesh = new Mesh();
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

                int vertCountPerSide = resolution + 1;
                Vector3[] verts = new Vector3[vertCountPerSide * vertCountPerSide];
                Vector2[] uvs = new Vector2[verts.Length];
                int[] tris = new int[resolution * resolution * 6];

                float half = mapSize * 0.5f;
                float seedOffsetX = (seed % 997) * 0.37f + 13.1f;
                float seedOffsetZ = ((seed * 31) % 991) * 0.41f + 27.7f;

                for (int z = 0; z < vertCountPerSide; z++)
                {
                    float vz = z / (float)resolution;
                    float worldZ = Mathf.Lerp(-half, half, vz);

                    for (int x = 0; x < vertCountPerSide; x++)
                    {
                        float vx = x / (float)resolution;
                        float worldX = Mathf.Lerp(-half, half, vx);
                        float y = SampleGroundHeight(worldX, worldZ, clearingRadius, seedOffsetX, seedOffsetZ);

                        int idx = z * vertCountPerSide + x;
                        verts[idx] = new Vector3(worldX, y, worldZ);
                        uvs[idx] = new Vector2(vx, vz);
                    }
                }

                int t = 0;
                for (int z = 0; z < resolution; z++)
                {
                    for (int x = 0; x < resolution; x++)
                    {
                        int i0 = z * vertCountPerSide + x;
                        int i1 = i0 + 1;
                        int i2 = i0 + vertCountPerSide;
                        int i3 = i2 + 1;

                        tris[t++] = i0;
                        tris[t++] = i2;
                        tris[t++] = i1;

                        tris[t++] = i1;
                        tris[t++] = i2;
                        tris[t++] = i3;
                    }
                }

                mesh.vertices = verts;
                mesh.uv = uvs;
                mesh.triangles = tris;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        public static float SampleGroundHeight(float worldX, float worldZ, float clearingRadius, int seed)
        {
            float seedOffsetX = (seed % 997) * 0.37f + 13.1f;
            float seedOffsetZ = ((seed * 31) % 991) * 0.41f + 27.7f;
            return SampleGroundHeight(worldX, worldZ, clearingRadius, seedOffsetX, seedOffsetZ);
        }

        private static float SampleGroundHeight(float worldX, float worldZ, float clearingRadius, float seedOffsetX, float seedOffsetZ)
        {
            float dist = Mathf.Sqrt(worldX * worldX + worldZ * worldZ);
            if (dist <= clearingRadius)
                return 0f;

            // Smooth blend from flat courtyard into rolling forest terrain
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(clearingRadius, clearingRadius + 16f, dist));
            float n1 = Mathf.PerlinNoise((worldX + seedOffsetX) * 0.032f, (worldZ + seedOffsetZ) * 0.032f);
            float n2 = Mathf.PerlinNoise((worldX - seedOffsetX) * 0.075f, (worldZ + seedOffsetZ) * 0.075f);
            float edgeRise = Mathf.InverseLerp(clearingRadius + 10f, 75f, dist) * 2.4f;
            float height = ((n1 - 0.35f) * 3.4f + (n2 - 0.5f) * 1.1f + edgeRise) * blend;
            return Mathf.Max(-0.35f * blend, height);
        }

        /// <summary>
        /// Traditional Thai earthen water jar (โอ่งน้ำ) mesh via lathe revolution.
        /// </summary>
        public static Mesh CreateWaterJarMesh(string assetName)
        {
            return SaveOrLoadMesh(assetName, () =>
            {
                // Profile points (radius, height)
                Vector2[] profile =
                {
                    new Vector2(0.01f, 0.00f),
                    new Vector2(0.24f, 0.00f),
                    new Vector2(0.36f, 0.18f),
                    new Vector2(0.45f, 0.42f),
                    new Vector2(0.44f, 0.62f),
                    new Vector2(0.32f, 0.78f),
                    new Vector2(0.26f, 0.85f),
                    new Vector2(0.30f, 0.90f),
                    new Vector2(0.27f, 0.92f),
                    new Vector2(0.22f, 0.86f),
                };

                return BuildLatheMesh(profile, 16);
            });
        }

        /// <summary>
        /// Curved drooping tropical banana leaf frond mesh.
        /// </summary>
        public static Mesh CreateBananaLeafMesh(string assetName)
        {
            return SaveOrLoadMesh(assetName, () =>
            {
                Mesh mesh = new Mesh();
                int segs = 7;
                float length = 2.1f;
                float maxWidth = 0.58f;

                List<Vector3> verts = new List<Vector3>();
                List<Vector2> uvs = new List<Vector2>();
                List<int> tris = new List<int>();

                for (int i = 0; i <= segs; i++)
                {
                    float t = i / (float)segs;
                    float z = t * length;
                    // Arch upward then droop downward at tip
                    float y = Mathf.Sin(t * Mathf.PI * 0.85f) * 0.55f - t * t * 0.45f;
                    float halfW = Mathf.Sin(Mathf.Pow(t, 0.7f) * Mathf.PI) * (maxWidth * 0.5f);
                    float centerDip = -0.04f * Mathf.Sin(t * Mathf.PI);

                    verts.Add(new Vector3(-halfW, y, z));
                    verts.Add(new Vector3(0f, y + centerDip, z));
                    verts.Add(new Vector3(halfW, y, z));

                    uvs.Add(new Vector2(0f, t));
                    uvs.Add(new Vector2(0.5f, t));
                    uvs.Add(new Vector2(1f, t));
                }

                // Duplicate vertices for underside so top (+N) and bottom (-N) normals do not cancel to zero
                int bottomOffset = verts.Count;
                for (int i = 0; i < bottomOffset; i++)
                {
                    verts.Add(verts[i]);
                    uvs.Add(uvs[i]);
                }

                // Double-sided so leaf is visible from below with proper separate normals
                for (int i = 0; i < segs; i++)
                {
                    int r0 = i * 3;
                    int r1 = (i + 1) * 3;

                    // Top faces (+Y normal)
                    tris.Add(r0); tris.Add(r1); tris.Add(r0 + 1);
                    tris.Add(r0 + 1); tris.Add(r1); tris.Add(r1 + 1);

                    tris.Add(r0 + 1); tris.Add(r1 + 1); tris.Add(r0 + 2);
                    tris.Add(r0 + 2); tris.Add(r1 + 1); tris.Add(r1 + 2);

                    // Bottom faces (-Y normal on separate vertices)
                    int b0 = bottomOffset + r0;
                    int b1 = bottomOffset + r1;
                    tris.Add(b0); tris.Add(b0 + 1); tris.Add(b1);
                    tris.Add(b0 + 1); tris.Add(b1 + 1); tris.Add(b1);

                    tris.Add(b0 + 1); tris.Add(b0 + 2); tris.Add(b1 + 1);
                    tris.Add(b0 + 2); tris.Add(b1 + 2); tris.Add(b1 + 1);
                }

                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>
        /// Organic low-poly foliage blob mesh for varied tree canopies and bushes.
        /// </summary>
        public static Mesh CreateFoliageClusterMesh(string assetName, int seed)
        {
            return SaveOrLoadMesh(assetName, () =>
            {
                // Start from a subdivided icosphere-like UV sphere and perturb vertices organically
                GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Mesh source = temp.GetComponent<MeshFilter>().sharedMesh;

                Mesh mesh = new Mesh();
                Vector3[] verts = source.vertices;
                Vector2[] uvs = source.uv;
                int[] tris = source.triangles;

                float ox = (seed * 17.3f) % 100f;
                float oy = (seed * 31.7f) % 100f;
                float oz = (seed * 47.1f) % 100f;

                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 v = verts[i];
                    float n = Mathf.PerlinNoise(v.x * 2.1f + ox, v.z * 2.1f + oz) * 0.55f
                            + Mathf.PerlinNoise(v.y * 2.4f + oy, v.x * 2.4f + ox) * 0.45f;
                    float scale = 0.78f + n * 0.44f;
                    // Slightly flatter bottom, fuller crown
                    float yScale = v.y < 0f ? 0.72f : 0.95f;
                    verts[i] = new Vector3(v.x * scale, v.y * scale * yScale, v.z * scale);
                }

                Object.DestroyImmediate(temp);

                mesh.vertices = verts;
                mesh.uv = uvs;
                mesh.triangles = tris;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>
        /// Tapered organic tree trunk with subtle root flare at the base.
        /// </summary>
        public static Mesh CreateTreeTrunkMesh(string assetName, float height, float baseRadius, float topRadius, int sides)
        {
            return SaveOrLoadMesh(assetName, () =>
            {
                Vector2[] profile =
                {
                    new Vector2(baseRadius * 1.45f, 0.00f),
                    new Vector2(baseRadius * 1.10f, height * 0.12f),
                    new Vector2(Mathf.Lerp(baseRadius, topRadius, 0.35f), height * 0.40f),
                    new Vector2(Mathf.Lerp(baseRadius, topRadius, 0.70f), height * 0.72f),
                    new Vector2(topRadius, height),
                };

                return BuildLatheMesh(profile, sides);
            });
        }

        private static Mesh BuildLatheMesh(Vector2[] profile, int sides)
        {
            Mesh mesh = new Mesh();
            int rings = profile.Length;
            List<Vector3> verts = new List<Vector3>(rings * (sides + 1));
            List<Vector2> uvs = new List<Vector2>(rings * (sides + 1));
            List<int> tris = new List<int>((rings - 1) * sides * 6);

            for (int r = 0; r < rings; r++)
            {
                float radius = profile[r].x;
                float y = profile[r].y;
                float v = r / (float)(rings - 1);

                for (int s = 0; s <= sides; s++)
                {
                    float u = s / (float)sides;
                    float angle = u * Mathf.PI * 2f;
                    float x = Mathf.Cos(angle) * radius;
                    float z = Mathf.Sin(angle) * radius;
                    verts.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2(u * 2f, v * 2f));
                }
            }

            int stride = sides + 1;
            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;

                    tris.Add(i0);
                    tris.Add(i2);
                    tris.Add(i1);

                    tris.Add(i1);
                    tris.Add(i2);
                    tris.Add(i3);
                }
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
