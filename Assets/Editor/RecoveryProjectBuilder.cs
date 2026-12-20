using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RecoveryTide.EditorTools
{
    /// <summary>
    /// Recovery Tide Unity 6 (6000.7.1f1) + URP 17.7.0 project automation.
    /// Menu: Recovery Tide/1..3. Batch: -executeMethod RecoveryTide.EditorTools.RecoveryProjectBuilder.BuildWindows
    /// (also CreateMainScene / EnsureMaterials / EnsureURP). Frozen in .studio/TECH_SPEC.md section 6.1.
    /// </summary>
    public static class RecoveryProjectBuilder
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";
        public const string BuildPath = "Build/RecoveryTide.exe";
        public const string WebGLBuildPath = "Build/WebGL";
        const string MatDir = "Assets/Resources/RTMaterials";
        const string RpPath = "Assets/Settings/PC_RPAsset.asset";

        /// <summary>URP active: pipeline asset wired to GraphicsSettings + all quality levels.</summary>
        public static void EnsureURP()
        {
            var rp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(RpPath);
            if (rp == null) { Debug.LogError("[RecoveryTide] URP asset missing at " + RpPath); return; }
            if (GraphicsSettings.defaultRenderPipeline != rp) GraphicsSettings.defaultRenderPipeline = rp;
            if (QualitySettings.renderPipeline != rp) QualitySettings.renderPipeline = rp;
            AssetDatabase.SaveAssets();
        }

        /// <summary>Creates material assets under Resources so the custom URP shaders are always packaged in player builds.</summary>
        [MenuItem("Recovery Tide/3. Refresh Materials & URP")]
        public static void EnsureMaterials()
        {
            AssetDatabase.Refresh();
            EnsureURP();
            Directory.CreateDirectory(MatDir);
            EnsureMat("GroundLit", "RecoveryTide/LitTexture");
            EnsureMat("VertexLit", "RecoveryTide/VertexLit");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        static void EnsureMat(string name, string shaderName)
        {
            string path = MatDir + "/" + name + ".mat";
            Shader sh = Shader.Find(shaderName);
            if (sh == null)
            {
                // Fall back to the Resources shader asset (imported under Assets/Resources/RTShaders).
                sh = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Resources/RTShaders/" + (name == "GroundLit" ? "RTLitTexture" : "RTVertexLit") + ".shader");
            }
            if (sh == null) { Debug.LogError("[RecoveryTide] Shader not found: " + shaderName); return; }
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else if (mat.shader != sh) mat.shader = sh;
            if (mat.HasProperty("_Tint")) mat.SetColor("_Tint", Color.white);
            EditorUtility.SetDirty(mat);
        }

        /// <summary>Creates Assets/Scenes/Main.unity: World (Boot), Main Camera (camera + URP + optional CameraRig + audio listener).</summary>
        [MenuItem("Recovery Tide/1. Create Main Scene")]
        public static void CreateMainScene()
        {
            EnsureMaterials();
            Directory.CreateDirectory("Assets/Scenes");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var world = new GameObject("World");
            world.AddComponent<RecoveryTide.Unity.Boot>();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.15f, 0.19f, 0.17f);
            cam.orthographic = true;
            cam.orthographicSize = 30f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 4000f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(48f, 60f, -12f);
            camGo.transform.LookAt(new Vector3(48f, 0f, 48f));

            // CameraRig is owned by ui-audio-artist and attached automatically once the type exists (TECH_SPEC R7-3).
            Type rig = FindType("RecoveryTide.Unity.CameraRig");
            if (rig != null) camGo.AddComponent(rig);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new EditorBuildSettingsScene[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RecoveryTide] Main scene created at " + ScenePath + (rig != null ? " (CameraRig attached)" : " (CameraRig pending)"));
        }

        /// <summary>Builds Build/RecoveryTide.exe for Windows x64 with Direct3D 11 forced (D3D12 captures are dark on the test machine).</summary>
        [MenuItem("Recovery Tide/2. Build Windows x64")]
        public static void BuildWindows()
        {
            EnsureMaterials();
            if (!File.Exists(ScenePath)) CreateMainScene();
            try
            {
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new GraphicsDeviceType[] { GraphicsDeviceType.Direct3D11 });
            }
            catch (Exception e) { Debug.LogWarning("[RecoveryTide] graphics API selection failed: " + e.Message); }
            Directory.CreateDirectory("Build");
            var opts = new BuildPlayerOptions();
            opts.scenes = new string[] { ScenePath };
            opts.locationPathName = BuildPath;
            opts.target = BuildTarget.StandaloneWindows64;
            opts.options = BuildOptions.None;
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[RecoveryTide] Build result: " + report.summary.result + " size=" + report.summary.totalSize + " output=" + BuildPath);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.LogError("[RecoveryTide] Build failed: " + report.summary.result);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
            else if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        /// <summary>Hackathon demo build: WebGL2 (browser) player under Build/WebGL for a no-install playable link.</summary>
        [MenuItem("Recovery Tide/2b. Build WebGL (browser demo)")]
        public static void BuildWebGL()
        {
            EnsureMaterials();
            if (!File.Exists(ScenePath)) CreateMainScene();
            try
            {
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
                PlayerSettings.WebGL.decompressionFallback = false;
                PlayerSettings.WebGL.dataCaching = true;
                PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
                PlayerSettings.runInBackground = true;
                PlayerSettings.WebGL.template = "PROJECT:RecoveryTide";
            }
            catch (Exception e) { Debug.LogWarning("[RecoveryTide] WebGL settings selection failed: " + e.Message); }
            Directory.CreateDirectory(WebGLBuildPath);
            var opts = new BuildPlayerOptions();
            opts.scenes = new string[] { ScenePath };
            opts.locationPathName = WebGLBuildPath;
            opts.target = BuildTarget.WebGL;
            opts.options = BuildOptions.None;
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[RecoveryTide] WebGL build result: " + report.summary.result + " size=" + report.summary.totalSize + " output=" + WebGLBuildPath);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.LogError("[RecoveryTide] WebGL build failed: " + report.summary.result);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
            else if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        internal static Type FindType(string fullName)
        {
            System.Reflection.Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                Type t = asms[i].GetType(fullName, false);
                if (t != null) return t;
            }
            return Type.GetType(fullName, false);
        }
    }
}
