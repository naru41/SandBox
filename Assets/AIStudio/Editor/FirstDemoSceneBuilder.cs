#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIStudio
{
    public static class FirstDemoSceneBuilder
    {
        private const string SceneFolder = "Assets/Scenes";
        private const string ScenePath = SceneFolder + "/FirstDemo.unity";
        private const string SessionKey = "AIStudio.FirstDemoSceneBuilder.Initialized";
        private const string AutoRunMarkerName = "first-demo-autoplay.txt";

        [InitializeOnLoadMethod]
        // One-shot editor bootstrap for opening and running the demo scene in-editor.
        private static void Bootstrap()
        {
            if (Application.isBatchMode || SessionState.GetBool(SessionKey, false))
            {
                return;
            }

            SessionState.SetBool(SessionKey, true);
            EditorApplication.delayCall += HandleStartup;
        }

        [MenuItem("AIStudio/Run First Demo")]
        public static void RunFirstDemo()
        {
            EnsureFirstDemoScene(openScene: true);
            EnterPlayMode();
        }

        public static void EnsureFirstDemoScene(bool openScene = false)
        {
            if (!AssetDatabase.IsValidFolder(SceneFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Scenes");
            }

            if (!File.Exists(SceneDiskPath()))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var root = new GameObject("FirstDemoScene");
                root.transform.position = Vector3.zero;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }

            var existingScenes = EditorBuildSettings.scenes
                .Where(scene => scene.path != ScenePath)
                .Select(scene => new EditorBuildSettingsScene(scene.path, scene.enabled))
                .ToList();
            existingScenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = existingScenes.ToArray();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (openScene)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            Debug.Log("First demo scene ready: " + ScenePath);
        }

        private static void HandleStartup()
        {
            EnsureFirstDemoScene();

            if (!ConsumeAutoRunMarker())
            {
                return;
            }

            var activeScene = EditorSceneManager.GetActiveScene();
            if (activeScene.path != ScenePath && CanReplaceActiveScene(activeScene))
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            EditorApplication.delayCall += EnterPlayMode;
        }

        private static void EnterPlayMode()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.EnterPlaymode();
            }
        }

        private static bool ConsumeAutoRunMarker()
        {
            var markerPath = Path.Combine(ProjectRoot(), AutoRunMarkerName);
            if (!File.Exists(markerPath))
            {
                return false;
            }

            File.Delete(markerPath);
            return true;
        }

        private static bool CanReplaceActiveScene(Scene activeScene)
        {
            if (activeScene.path == ScenePath || !activeScene.isDirty)
            {
                return true;
            }

            if (!string.IsNullOrEmpty(activeScene.path))
            {
                return false;
            }

            var roots = activeScene.GetRootGameObjects();
            if (roots.Length == 0)
            {
                return true;
            }

            var names = roots.Select(root => root.name).OrderBy(name => name).ToArray();
            return names.SequenceEqual(new[] { "Directional Light", "Main Camera" });
        }

        private static string ProjectRoot()
        {
            return Path.GetDirectoryName(Application.dataPath) ?? Directory.GetCurrentDirectory();
        }

        private static string SceneDiskPath()
        {
            return Path.Combine(ProjectRoot(), "Assets", "Scenes", "FirstDemo.unity");
        }
    }
}

public static class FirstDemoSceneBuildEntry
{
    public static void Run()
    {
        AIStudio.FirstDemoSceneBuilder.RunFirstDemo();
    }
}
#endif
