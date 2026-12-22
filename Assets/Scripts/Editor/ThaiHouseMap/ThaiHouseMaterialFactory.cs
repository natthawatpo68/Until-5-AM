using System.IO;
using UnityEditor;
using UnityEngine;

namespace Until5AM.Editor.ThaiHouseMap
{
    public class ThaiHouseMaterialSet
    {
        public Material TeakWoodDark;
        public Material TeakWoodWarm;
        public Material TeakWallPanel;
        public Material RoofTerracotta;
        public Material GoldAccent;
        public Material Stone;
        public Material EarthenJar;
        public Material Bamboo;
        public Material LanternGlow;
        public Material Ground;
        public Material TreeBark;
        public Material FoliageDark;
        public Material FoliageMid;
        public Material FoliageLight;
        public Material BananaLeaf;
        public Material SpiritHouseWood;
    }

    /// <summary>
    /// Generates procedural textures (PNG) and URP Lit materials for the Thai house map.
    /// </summary>
    public static class ThaiHouseMaterialFactory
    {
        private const string TextureFolder = "Assets/Textures/ThaiHouse";
        private const string MaterialFolder = "Assets/Materials/ThaiHouse";

        public static ThaiHouseMaterialSet CreateOrLoadAll(float mapSize, float clearingRadius, int seed)
        {
            EnsureFolders();

            Texture2D woodTex = GenerateWoodTexture("WoodPlanks.png", 256, 256, new Color(0.42f, 0.25f, 0.13f), new Color(0.28f, 0.16f, 0.08f));
            Texture2D darkWoodTex = GenerateWoodTexture("WoodTeakDark.png", 256, 256, new Color(0.24f, 0.14f, 0.08f), new Color(0.14f, 0.08f, 0.05f));
            Texture2D roofTex = GenerateRoofTileTexture("RoofTiles.png", 256, 256);
            Texture2D barkTex = GenerateBarkTexture("TreeBark.png", 256, 256);
            Texture2D groundTex = GenerateGroundTexture("GroundMap.png", 512, mapSize, clearingRadius, seed);

            AssetDatabase.Refresh();

            // Configure imported textures
            ConfigureTexture(woodTex, true);
            ConfigureTexture(darkWoodTex, true);
            ConfigureTexture(roofTex, true);
            ConfigureTexture(barkTex, true);
            ConfigureTexture(groundTex, false);

            var set = new ThaiHouseMaterialSet
            {
                TeakWoodDark = CreateUrpMaterial("M_TeakWoodDark", new Color(0.85f, 0.78f, 0.72f), darkWoodTex, 0.18f, 0.0f),
                TeakWoodWarm = CreateUrpMaterial("M_TeakWoodWarm", new Color(0.95f, 0.88f, 0.80f), woodTex, 0.22f, 0.0f),
                TeakWallPanel = CreateUrpMaterial("M_TeakWallPanel", new Color(0.76f, 0.66f, 0.56f), woodTex, 0.20f, 0.0f),
                RoofTerracotta = CreateUrpMaterial("M_RoofTerracotta", Color.white, roofTex, 0.15f, 0.0f),
                GoldAccent = CreateUrpMaterial("M_GoldAccent", new Color(0.82f, 0.64f, 0.24f), null, 0.55f, 0.45f),
                Stone = CreateUrpMaterial("M_Stone", new Color(0.45f, 0.44f, 0.42f), null, 0.12f, 0.0f),
                EarthenJar = CreateUrpMaterial("M_EarthenJar", new Color(0.46f, 0.23f, 0.12f), null, 0.42f, 0.05f),
                Bamboo = CreateUrpMaterial("M_Bamboo", new Color(0.46f, 0.54f, 0.24f), null, 0.08f, 0.0f, matteOrganic: true),
                LanternGlow = CreateEmissiveMaterial("M_LanternGlow", new Color(1.0f, 0.82f, 0.45f), new Color(1.0f, 0.62f, 0.20f) * 3.2f),
                Ground = CreateUrpMaterial("M_Ground", Color.white, groundTex, 0.03f, 0.0f, matteOrganic: true),
                TreeBark = CreateUrpMaterial("M_TreeBark", Color.white, barkTex, 0.03f, 0.0f, matteOrganic: true),
                FoliageDark = CreateUrpMaterial("M_FoliageDark", new Color(0.11f, 0.24f, 0.11f), null, 0.02f, 0.0f, matteOrganic: true),
                FoliageMid = CreateUrpMaterial("M_FoliageMid", new Color(0.17f, 0.34f, 0.14f), null, 0.02f, 0.0f, matteOrganic: true),
                FoliageLight = CreateUrpMaterial("M_FoliageLight", new Color(0.24f, 0.42f, 0.16f), null, 0.03f, 0.0f, matteOrganic: true),
                BananaLeaf = CreateUrpMaterial("M_BananaLeaf", new Color(0.22f, 0.46f, 0.15f), null, 0.06f, 0.0f, matteOrganic: true),
                SpiritHouseWood = CreateUrpMaterial("M_SpiritHouseWood", new Color(0.60f, 0.34f, 0.16f), woodTex, 0.28f, 0.05f),
            };

            AssetDatabase.SaveAssets();
            return set;
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Textures"))
                AssetDatabase.CreateFolder("Assets", "Textures");
            if (!AssetDatabase.IsValidFolder(TextureFolder))
                AssetDatabase.CreateFolder("Assets/Textures", "ThaiHouse");

            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "ThaiHouse");
        }

        private static Shader GetLitShader()
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            return s;
        }

        private static Material CreateUrpMaterial(string matName, Color baseColor, Texture2D mainTex, float smoothness, float metallic, bool matteOrganic = false)
        {
            string path = $"{MaterialFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(GetLitShader());
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = GetLitShader();
            }

            mat.SetColor("_BaseColor", baseColor);
            if (mainTex != null)
            {
                mat.SetTexture("_BaseMap", mainTex);
            }
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            ApplyReflectionFlags(mat, matteOrganic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static void ApplyMatteOrganicSettingsToExistingMaterials()
        {
            string[] matteNames =
            {
                "M_FoliageDark",
                "M_FoliageMid",
                "M_FoliageLight",
                "M_BananaLeaf",
                "M_TreeBark",
                "M_Bamboo",
                "M_Ground",
                "M_Stone",
            };

            foreach (string matName in matteNames)
            {
                string path = $"{MaterialFolder}/{matName}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;

                float smoothness = matName == "M_Bamboo" ? 0.08f
                    : (matName == "M_BananaLeaf" ? 0.06f : 0.03f);
                mat.SetFloat("_Smoothness", smoothness);
                ApplyReflectionFlags(mat, true);
                EditorUtility.SetDirty(mat);
            }
        }

        private static void ApplyReflectionFlags(Material mat, bool matteOrganic)
        {
            if (matteOrganic)
            {
                mat.SetFloat("_EnvironmentReflections", 0f);
                mat.SetFloat("_SpecularHighlights", 0f);
                mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }
            else
            {
                mat.SetFloat("_EnvironmentReflections", 1f);
                mat.SetFloat("_SpecularHighlights", 1f);
                mat.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                mat.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }
        }

        private static Material CreateEmissiveMaterial(string matName, Color baseColor, Color emissionColor)
        {
            Material mat = CreateUrpMaterial(matName, baseColor, null, 0.2f, 0.0f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ConfigureTexture(Texture2D tex, bool repeat)
        {
            if (tex == null) return;
            string path = AssetDatabase.GetAssetPath(tex);
            if (string.IsNullOrEmpty(path)) return;

            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }
        }

        private static Texture2D SaveTexturePng(Texture2D tex, string fileName)
        {
            string assetPath = $"{TextureFolder}/{fileName}";
            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateWoodTexture(string fileName, int w, int h, Color lightWood, Color darkWood)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            int plankCount = 8;
            int plankWidth = w / plankCount;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int plankIdx = x / plankWidth;
                    float localX = (x % plankWidth) / (float)plankWidth;
                    bool isSeam = (x % plankWidth) == 0 || (x % plankWidth) == plankWidth - 1;

                    float grain = Mathf.PerlinNoise((x + plankIdx * 37) * 0.09f, y * 0.025f);
                    float fine = Mathf.PerlinNoise(x * 0.45f, y * 0.06f);
                    float plankTone = ((plankIdx * 73) % 11) / 11f * 0.25f;

                    Color c = Color.Lerp(darkWood, lightWood, Mathf.Clamp01(grain * 0.7f + fine * 0.2f + plankTone));
                    if (isSeam) c *= 0.45f;
                    else if (localX < 0.08f || localX > 0.92f) c *= 0.85f;

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return SaveTexturePng(tex, fileName);
        }

        private static Texture2D GenerateRoofTileTexture(string fileName, int w, int h)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color tileLight = new Color(0.56f, 0.23f, 0.14f);
            Color tileDark = new Color(0.32f, 0.13f, 0.08f);

            int rows = 12;
            int cols = 10;
            int rowH = h / rows;
            int colW = w / cols;

            for (int y = 0; y < h; y++)
            {
                int row = y / rowH;
                float ry = (y % rowH) / (float)rowH;

                for (int x = 0; x < w; x++)
                {
                    int shiftedX = (x + (row % 2) * (colW / 2)) % w;
                    int col = shiftedX / colW;
                    float rx = (shiftedX % colW) / (float)colW;

                    float variation = Mathf.PerlinNoise((col + 3) * 1.7f, (row + 5) * 1.9f);
                    float weathering = Mathf.PerlinNoise(x * 0.08f, y * 0.08f);
                    Color c = Color.Lerp(tileDark, tileLight, Mathf.Clamp01(variation * 0.65f + weathering * 0.35f));

                    // Overlap shadow at bottom of each tile row
                    if (ry < 0.14f) c *= 0.55f;
                    // Subtle vertical seam between tiles
                    if (rx < 0.06f || rx > 0.94f) c *= 0.78f;

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return SaveTexturePng(tex, fileName);
        }

        private static Texture2D GenerateBarkTexture(string fileName, int w, int h)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color barkLight = new Color(0.30f, 0.22f, 0.15f);
            Color barkDark = new Color(0.14f, 0.10f, 0.07f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float ridge = Mathf.PerlinNoise(x * 0.14f, y * 0.03f);
                    float detail = Mathf.PerlinNoise(x * 0.35f, y * 0.12f);
                    Color c = Color.Lerp(barkDark, barkLight, Mathf.Clamp01(ridge * 0.75f + detail * 0.25f));
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return SaveTexturePng(tex, fileName);
        }

        private static Texture2D GenerateGroundTexture(string fileName, int size, float mapSize, float clearingRadius, int seed)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color dirtCenter = new Color(0.42f, 0.33f, 0.22f);
            Color dirtPath = new Color(0.48f, 0.38f, 0.25f);
            Color grassClearing = new Color(0.22f, 0.33f, 0.15f);
            Color forestFloor = new Color(0.11f, 0.18f, 0.09f);

            float half = mapSize * 0.5f;
            float ox = (seed % 500) * 0.31f;
            float oz = ((seed * 17) % 500) * 0.29f;

            for (int y = 0; y < size; y++)
            {
                float vz = y / (float)(size - 1);
                float wz = Mathf.Lerp(-half, half, vz);

                for (int x = 0; x < size; x++)
                {
                    float vx = x / (float)(size - 1);
                    float wx = Mathf.Lerp(-half, half, vx);

                    float dist = Mathf.Sqrt(wx * wx + wz * wz);
                    float n1 = Mathf.PerlinNoise((wx + ox) * 0.14f, (wz + oz) * 0.14f);
                    float n2 = Mathf.PerlinNoise((wx - ox) * 0.42f, (wz + oz) * 0.42f);

                    float noisyDist = dist + (n1 - 0.5f) * 3.8f;

                    // Inner courtyard dirt under & around the Thai house
                    float dirtMask = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6.5f, clearingRadius * 0.82f, noisyDist));
                    // Outer forest floor darkening
                    float forestMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(clearingRadius * 0.9f, clearingRadius + 14f, noisyDist));

                    // Winding dirt path leading straight out the front (-Z) of the house
                    float pathWiggle = Mathf.Sin(wz * 0.16f) * 1.4f;
                    float pathDist = Mathf.Abs(wx - pathWiggle);
                    float pathMask = (wz < -2f) ? (1f - Mathf.SmoothStep(1.2f, 2.8f, pathDist)) : 0f;

                    Color baseCol = Color.Lerp(grassClearing, forestFloor, forestMask);
                    baseCol = Color.Lerp(baseCol, dirtCenter, dirtMask * 0.85f);
                    baseCol = Color.Lerp(baseCol, dirtPath, pathMask * 0.78f);

                    // Fine organic speckling
                    baseCol *= Mathf.Lerp(0.86f, 1.12f, n2);
                    tex.SetPixel(x, y, baseCol);
                }
            }

            tex.Apply();
            return SaveTexturePng(tex, fileName);
        }
    }
}
