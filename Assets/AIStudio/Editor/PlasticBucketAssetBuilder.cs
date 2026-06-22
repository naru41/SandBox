#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AIStudio
{
    public static class PlasticBucketAssetBuilder
    {
        private const string ArtFolder = "Assets/AIStudio/Art";
        private const string PropFolder = ArtFolder + "/Props";
        private const string BucketFolder = PropFolder + "/PlasticBucket";
        private const string ResourcesFolder = "Assets/AIStudio/Resources";
        private const string RuntimeFolder = ResourcesFolder + "/AIStudio";
        private const string AutoBuildMarkerName = "plastic-bucket-autobuild.txt";
        private const string PrefabPath = BucketFolder + "/PlasticBucket.prefab";
        private const string RuntimePrefabPath = RuntimeFolder + "/PlasticBucket.prefab";
        private const string BodyMeshPath = BucketFolder + "/PlasticBucketBody.asset";
        private const string BodyMaterialPath = BucketFolder + "/PlasticBucketBody.mat";

        [InitializeOnLoadMethod]
        private static void Bootstrap()
        {
            if (Application.isBatchMode)
            {
                return;
            }

            EditorApplication.delayCall += TryAutoBuild;
        }

        [MenuItem("AIStudio/Create Plastic Bucket Asset")]
        public static void CreatePlasticBucketAsset()
        {
            EnsureFolders();

            var bodyMaterial = CreateOrUpdateMaterial(BodyMaterialPath, new Color(0.15f, 0.55f, 0.94f), 0.01f, 0.56f);
            var bodyMesh = CreateOrUpdateBodyMesh();
            DeleteAssetIfExists(BucketFolder + "/PlasticBucketHandle.mat");

            var root = new GameObject("PlasticBucket");
            root.transform.position = Vector3.zero;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
            body.AddComponent<MeshRenderer>().sharedMaterial = bodyMaterial;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            PrefabUtility.SaveAsPrefabAsset(root, RuntimePrefabPath);
            Object.DestroyImmediate(root);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Plastic bucket asset ready: " + PrefabPath);
        }

        public static void BuildPlasticBucketAsset()
        {
            CreatePlasticBucketAsset();
        }

        private static void TryAutoBuild()
        {
            if (!ConsumeAutoBuildMarker() && !NeedsGeneratedAssetRefresh())
            {
                return;
            }

            CreatePlasticBucketAsset();
        }

        private static bool NeedsGeneratedAssetRefresh()
        {
            var scriptPath = Path.Combine(ProjectRoot(), "Assets", "AIStudio", "Editor", "PlasticBucketAssetBuilder.cs");
            var bodyMeshPath = Path.Combine(ProjectRoot(), BodyMeshPath.Replace('/', Path.DirectorySeparatorChar));
            var prefabPath = Path.Combine(ProjectRoot(), PrefabPath.Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(scriptPath) || !File.Exists(bodyMeshPath) || !File.Exists(prefabPath))
            {
                return true;
            }

            var scriptWrite = File.GetLastWriteTimeUtc(scriptPath);
            return scriptWrite > File.GetLastWriteTimeUtc(bodyMeshPath) || scriptWrite > File.GetLastWriteTimeUtc(prefabPath);
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets", "AIStudio");
            EnsureFolder("Assets/AIStudio", "Art");
            EnsureFolder(ArtFolder, "Props");
            EnsureFolder(PropFolder, "PlasticBucket");
            EnsureFolder("Assets/AIStudio", "Resources");
            EnsureFolder(ResourcesFolder, "AIStudio");
        }

        private static void EnsureFolder(string parent, string child)
        {
            var path = parent + "/" + child;
            if (!AssetDatabase.IsValidFolder(path))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }

        private static Material CreateOrUpdateMaterial(string path, Color color, float metallic, float smoothness)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.name = System.IO.Path.GetFileNameWithoutExtension(path);
            material.color = color;
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Glossiness", smoothness);
            material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
            material.doubleSidedGI = false;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Mesh CreateOrUpdateBodyMesh()
        {
            var generated = BuildBucketBodyMesh();
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(BodyMeshPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, BodyMeshPath);
                return generated;
            }

            EditorUtility.CopySerialized(generated, existing);
            existing.name = generated.name;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(generated);
            return existing;
        }

        private static Mesh BuildBucketBodyMesh()
        {
            const int segments = 32;
            const float outerRadius = 0.74f;
            const float wallThickness = 0.05f;
            const float innerRadius = outerRadius - wallThickness;
            const float height = 0.46f;
            const float floorHeight = 0.04f;

            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            // ponytail: literal cylinder bucket, same radius top and bottom.
            AddRingStrip(vertices, triangles, segments, outerRadius, 0f, outerRadius, height, flip: false);
            AddRingStrip(vertices, triangles, segments, outerRadius, height, innerRadius, height, flip: false);
            AddRingStrip(vertices, triangles, segments, innerRadius, height, innerRadius, floorHeight, flip: false);
            AddRingStrip(vertices, triangles, segments, innerRadius, floorHeight, innerRadius, 0f, flip: false);
            AddDisk(vertices, triangles, segments, outerRadius, 0f, facingUp: false);
            AddDisk(vertices, triangles, segments, innerRadius, floorHeight, facingUp: true);

            var mesh = new Mesh();
            mesh.name = "PlasticBucketBody";
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddRingStrip(List<Vector3> vertices, List<int> triangles, int segments, float radiusA, float yA, float radiusB, float yB, bool flip)
        {
            var start = vertices.Count;
            for (var i = 0; i <= segments; i++)
            {
                var angle = (float)i / segments * Mathf.PI * 2f;
                var cos = Mathf.Cos(angle);
                var sin = Mathf.Sin(angle);
                vertices.Add(new Vector3(cos * radiusA, yA, sin * radiusA));
                vertices.Add(new Vector3(cos * radiusB, yB, sin * radiusB));
            }

            for (var i = 0; i < segments; i++)
            {
                var a = start + i * 2;
                var b = a + 1;
                var c = a + 2;
                var d = a + 3;

                if (!flip)
                {
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                    triangles.Add(c);
                    triangles.Add(b);
                    triangles.Add(d);
                }
                else
                {
                    triangles.Add(a);
                    triangles.Add(c);
                    triangles.Add(b);
                    triangles.Add(c);
                    triangles.Add(d);
                    triangles.Add(b);
                }
            }
        }

        private static void AddDisk(List<Vector3> vertices, List<int> triangles, int segments, float radius, float y, bool facingUp)
        {
            var center = vertices.Count;
            vertices.Add(new Vector3(0f, y, 0f));

            for (var i = 0; i <= segments; i++)
            {
                var angle = (float)i / segments * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius));
            }

            for (var i = 0; i < segments; i++)
            {
                var a = center + 1 + i;
                var b = center + 2 + i;
                if (facingUp)
                {
                    triangles.Add(center);
                    triangles.Add(a);
                    triangles.Add(b);
                }
                else
                {
                    triangles.Add(center);
                    triangles.Add(b);
                    triangles.Add(a);
                }
            }
        }

        private static bool ConsumeAutoBuildMarker()
        {
            var markerPath = Path.Combine(ProjectRoot(), AutoBuildMarkerName);
            if (!File.Exists(markerPath))
            {
                return false;
            }

            File.Delete(markerPath);
            return true;
        }

        private static string ProjectRoot()
        {
            return Path.GetDirectoryName(Application.dataPath) ?? Directory.GetCurrentDirectory();
        }

        private static void DeleteAssetIfExists(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}

public static class PlasticBucketAssetBuildEntry
{
    public static void Run()
    {
        AIStudio.PlasticBucketAssetBuilder.BuildPlasticBucketAsset();
    }
}
#endif
