#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace AutoQA.Maze2D.Editor
{
    public static class AutoQAPlayerVerification
    {
        [MenuItem("Tools/AutoQA/Build Windows QA Player")]
        public static void BuildFromCommandLine() => Debug.Log(Build());

        public static string Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before building");
            if (Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount).Any(i => UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Save scene changes before verification build");
            var setup = EditorSceneManager.GetSceneManagerSetup();
            const string scenePath = "Assets/AutoQA/AutoQAPlayerSmoke.generated.unity";
            if (File.Exists(scenePath)) throw new InvalidOperationException("Temporary verification scene already exists");
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var smoke = new GameObject("AutoQA Player Smoke").AddComponent<AutoQAPlayerSmoke>();
                smoke.scenario = Resources.Load<QAScenarioCatalog>("AutoQA/Maze2DCatalog").Find("maze2d.start-game");
                EditorSceneManager.SaveScene(scene, scenePath);
                var output = Path.GetFullPath("Temp/AutoQAPlayer/Maze2D.exe"); Directory.CreateDirectory(Path.GetDirectoryName(output));
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scenePath }.Concat(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)).Distinct().ToArray(),
                    locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
                if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Build failed: " + result.summary.result);
                return output;
            }
            finally
            {
                try
                {
                    if (setup.Any(entry => entry.isLoaded && entry.isActive))
                        EditorSceneManager.RestoreSceneManagerSetup(setup);
                }
                finally { AssetDatabase.DeleteAsset(scenePath); }
            }
        }
    }
}
#endif
