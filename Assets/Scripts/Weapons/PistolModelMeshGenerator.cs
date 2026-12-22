using System.Collections.Generic;
using UnityEngine;

namespace Until5AM.Weapons
{
    /// <summary>
    /// Pure procedural mesh builders for the 9mm Pistol model and muzzle flash.
    /// Shared by Editor asset/prefab builders and optional runtime fallback builders.
    /// All meshes are authored with +Z forward, +Y up, +X right.
    /// </summary>
    public static class PistolModelMeshGenerator
    {
        /// <summary>
        /// Creates a chamfered octagonal-profile bar extruded along Z (ideal for pistol slide, frame, grip panels).
        /// </summary>
        public static Mesh CreateChamferedBarMesh(
            string meshName,
            float width,
            float height,
            float length,
            float topChamfer,
            float bottomChamfer)
        {
            float hw = width * 0.5f;
            float hh = height * 0.5f;
            float hl = length * 0.5f;
            float tc = Mathf.Clamp(topChamfer, 0.0005f, Mathf.Min(hw, hh) * 0.85f);
            float bc = Mathf.Clamp(bottomChamfer, 0.0005f, Mathf.Min(hw, hh) * 0.85f);

            // 8-point profile in XY plane, ordered counter-clockwise in XY
            Vector2[] profile =
            {
                new Vector2(-hw + bc, -hh),      // 0 bottom-left
                new Vector2(hw - bc, -hh),       // 1 bottom-right
                new Vector2(hw, -hh + bc),       // 2 right-bottom
                new Vector2(hw, hh - tc),        // 3 right-top
                new Vector2(hw - tc, hh),        // 4 top-right
                new Vector2(-hw + tc, hh),       // 5 top-left
                new Vector2(-hw, hh - tc),       // 6 left-top
                new Vector2(-hw, -hh + bc),      // 7 left-bottom
            };

            return CreateExtrudedProfileMesh(meshName, profile, -hl, hl);
        }

        /// <summary>
        /// Creates a smooth-sided tapered octagonal limb/forearm/finger mesh extruded along Z
        /// from -length/2 (back) to +length/2 (front). Ideal for FPS arms, hands, and fingers.
        /// </summary>
        public static Mesh CreateTaperedLimbMesh(
            string meshName,
            float backWidth,
            float backHeight,
            float frontWidth,
            float frontHeight,
            float length,
            float chamferRatio = 0.28f)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            float hl = length * 0.5f;
            float cr = Mathf.Clamp(chamferRatio, 0.05f, 0.45f);

            Vector2[] backProfile = BuildOctagonProfile(backWidth, backHeight, cr);
            Vector2[] frontProfile = BuildOctagonProfile(frontWidth, frontHeight, cr);
            int count = backProfile.Length;

            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                Vector3 b0 = new Vector3(backProfile[i].x, backProfile[i].y, -hl);
                Vector3 b1 = new Vector3(backProfile[next].x, backProfile[next].y, -hl);
                Vector3 f1 = new Vector3(frontProfile[next].x, frontProfile[next].y, hl);
                Vector3 f0 = new Vector3(frontProfile[i].x, frontProfile[i].y, hl);

                Vector2 midEdge = (backProfile[next] - backProfile[i]) + (frontProfile[next] - frontProfile[i]);
                Vector3 approxOutward = new Vector3(midEdge.y, -midEdge.x, 0f);
                if (approxOutward.sqrMagnitude < 1e-6f) approxOutward = Vector3.up;
                Vector3 faceNormal = Vector3.Cross(b1 - b0, f0 - b0).normalized;
                if (Vector3.Dot(faceNormal, approxOutward) < 0f) faceNormal = -faceNormal;

                AddQuad(verts, normals, uvs, tris, b0, b1, f1, f0, faceNormal);
            }

            AddProfileCap(verts, normals, uvs, tris, frontProfile, Vector2.zero, hl, Vector3.forward);
            AddProfileCap(verts, normals, uvs, tris, backProfile, Vector2.zero, -hl, Vector3.back);

            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector2[] BuildOctagonProfile(float width, float height, float chamferRatio)
        {
            float hw = width * 0.5f;
            float hh = height * 0.5f;
            float c = Mathf.Min(hw, hh) * chamferRatio * 2f;
            c = Mathf.Clamp(c, 0.0004f, Mathf.Min(hw, hh) * 0.85f);

            return new[]
            {
                new Vector2(-hw + c, -hh),
                new Vector2(hw - c, -hh),
                new Vector2(hw, -hh + c),
                new Vector2(hw, hh - c),
                new Vector2(hw - c, hh),
                new Vector2(-hw + c, hh),
                new Vector2(-hw, hh - c),
                new Vector2(-hw, -hh + c),
            };
        }

        /// <summary>
        /// Creates a smooth-sided cylinder oriented along the Z axis (ideal for gun barrel & bore).
        /// </summary>
        public static Mesh CreateBarrelCylinderMesh(string meshName, float radius, float length, int segments = 16)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            float hl = length * 0.5f;
            segments = Mathf.Max(6, segments);

            // Side wall (smooth normals radially)
            int sideBase = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float angle = t * Mathf.PI * 2f;
                float cx = Mathf.Cos(angle);
                float cy = Mathf.Sin(angle);
                Vector3 n = new Vector3(cx, cy, 0f);

                verts.Add(new Vector3(cx * radius, cy * radius, -hl));
                normals.Add(n);
                uvs.Add(new Vector2(t, 0f));

                verts.Add(new Vector3(cx * radius, cy * radius, hl));
                normals.Add(n);
                uvs.Add(new Vector2(t, 1f));
            }

            for (int i = 0; i < segments; i++)
            {
                int a = sideBase + i * 2;
                int b = a + 1;
                int c = a + 2;
                int d = a + 3;

                // Ensure outward winding
                Vector3 testN = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                if (Vector3.Dot(testN, normals[a]) >= 0f)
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

            // Front (+Z) and Back (-Z) caps
            AddCircleCap(verts, normals, uvs, tris, radius, hl, segments, Vector3.forward);
            AddCircleCap(verts, normals, uvs, tris, radius, -hl, segments, Vector3.back);

            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Creates a stylized double-sided 3D star muzzle flash mesh pointing along +Z.
        /// </summary>
        public static Mesh CreateMuzzleFlashMesh(string meshName)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            // 3 longitudinal flame fins rotated around Z axis
            for (int i = 0; i < 3; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                Vector3 up = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Vector3 side = Vector3.Cross(Vector3.forward, up).normalized;

                Vector3 pBack = Vector3.zero;
                Vector3 pMidTop = up * 0.048f + Vector3.forward * 0.045f;
                Vector3 pMidBot = -up * 0.048f + Vector3.forward * 0.045f;
                Vector3 pTip = Vector3.forward * 0.165f;

                AddDoubleSidedQuad(verts, normals, uvs, tris, pBack, pMidTop, pTip, pMidBot, side);
            }

            // Cross flare ring perpendicular to Z near the muzzle exit
            float innerR = 0.015f;
            float outerR = 0.068f;
            int spikes = 6;
            for (int i = 0; i < spikes; i++)
            {
                float a0 = (i / (float)spikes) * Mathf.PI * 2f;
                float aMid = ((i + 0.5f) / (float)spikes) * Mathf.PI * 2f;
                float a1 = ((i + 1f) / (float)spikes) * Mathf.PI * 2f;

                Vector3 c = Vector3.forward * 0.012f;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * innerR, Mathf.Sin(a0) * innerR, 0.012f);
                Vector3 pSpike = new Vector3(Mathf.Cos(aMid) * outerR, Mathf.Sin(aMid) * outerR, 0.022f);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * innerR, Mathf.Sin(a1) * innerR, 0.012f);

                AddDoubleSidedQuad(verts, normals, uvs, tris, c, p0, pSpike, p1, Vector3.forward);
            }

            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateExtrudedProfileMesh(string meshName, Vector2[] profile, float zBack, float zFront)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            int count = profile.Length;

            // Side quads (flat shaded per face for crisp metallic highlights)
            for (int i = 0; i < count; i++)
            {
                Vector2 a2 = profile[i];
                Vector2 b2 = profile[(i + 1) % count];
                Vector2 edge = b2 - a2;
                // Outward normal for CCW profile in XY is (edge.y, -edge.x, 0)
                Vector3 outward = new Vector3(edge.y, -edge.x, 0f).normalized;

                Vector3 p0 = new Vector3(a2.x, a2.y, zBack);
                Vector3 p1 = new Vector3(b2.x, b2.y, zBack);
                Vector3 p2 = new Vector3(b2.x, b2.y, zFront);
                Vector3 p3 = new Vector3(a2.x, a2.y, zFront);

                AddQuad(verts, normals, uvs, tris, p0, p1, p2, p3, outward);
            }

            // Compute profile center for convex fan caps
            Vector2 center2 = Vector2.zero;
            for (int i = 0; i < count; i++) center2 += profile[i];
            center2 /= count;

            // Front cap (+Z)
            AddProfileCap(verts, normals, uvs, tris, profile, center2, zFront, Vector3.forward);
            // Back cap (-Z)
            AddProfileCap(verts, normals, uvs, tris, profile, center2, zBack, Vector3.back);

            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddProfileCap(
            List<Vector3> verts,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> tris,
            Vector2[] profile,
            Vector2 center2,
            float z,
            Vector3 expectedNormal)
        {
            int centerIdx = verts.Count;
            verts.Add(new Vector3(center2.x, center2.y, z));
            normals.Add(expectedNormal);
            uvs.Add(new Vector2(0.5f, 0.5f));

            int startIdx = verts.Count;
            for (int i = 0; i < profile.Length; i++)
            {
                verts.Add(new Vector3(profile[i].x, profile[i].y, z));
                normals.Add(expectedNormal);
                uvs.Add(new Vector2(profile[i].x * 4f + 0.5f, profile[i].y * 4f + 0.5f));
            }

            for (int i = 0; i < profile.Length; i++)
            {
                int i0 = centerIdx;
                int i1 = startIdx + i;
                int i2 = startIdx + (i + 1) % profile.Length;

                Vector3 n = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
                if (Vector3.Dot(n, expectedNormal) >= 0f)
                {
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                }
                else
                {
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                }
            }
        }

        private static void AddCircleCap(
            List<Vector3> verts,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> tris,
            float radius,
            float z,
            int segments,
            Vector3 expectedNormal)
        {
            int centerIdx = verts.Count;
            verts.Add(new Vector3(0f, 0f, z));
            normals.Add(expectedNormal);
            uvs.Add(new Vector2(0.5f, 0.5f));

            int startIdx = verts.Count;
            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float cx = Mathf.Cos(angle);
                float cy = Mathf.Sin(angle);
                verts.Add(new Vector3(cx * radius, cy * radius, z));
                normals.Add(expectedNormal);
                uvs.Add(new Vector2(cx * 0.5f + 0.5f, cy * 0.5f + 0.5f));
            }

            for (int i = 0; i < segments; i++)
            {
                int i0 = centerIdx;
                int i1 = startIdx + i;
                int i2 = startIdx + (i + 1) % segments;

                Vector3 n = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
                if (Vector3.Dot(n, expectedNormal) >= 0f)
                {
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                }
                else
                {
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                }
            }
        }

        private static void AddQuad(
            List<Vector3> verts,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            Vector3 expectedNormal)
        {
            int idx = verts.Count;
            verts.Add(p0);
            verts.Add(p1);
            verts.Add(p2);
            verts.Add(p3);

            Vector3 n = expectedNormal.normalized;
            normals.Add(n);
            normals.Add(n);
            normals.Add(n);
            normals.Add(n);

            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(1f, 1f));
            uvs.Add(new Vector2(0f, 1f));

            Vector3 computed = Vector3.Cross(p1 - p0, p2 - p0);
            if (Vector3.Dot(computed, n) >= 0f)
            {
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
            else
            {
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }
        }

        private static void AddDoubleSidedQuad(
            List<Vector3> verts,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            Vector3 normal)
        {
            AddQuad(verts, normals, uvs, tris, p0, p1, p2, p3, normal);
            AddQuad(verts, normals, uvs, tris, p0, p3, p2, p1, -normal);
        }
    }
}
