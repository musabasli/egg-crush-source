using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Editor-only: applies the Web release settings and builds the game for itch.io.
// Menu: Tools > Egg Crush.

namespace EasterGame.EditorTools
{
    public static class WebBuildSettings
    {
        public const string ProductName = "Egg Crush";
        public const string BuildFolder = "Builds/Web";
        private const string TemplateName = "PROJECT:EggCrush";

        /// <summary>
        /// Settings for a Web release that runs on itch.io and on the game portals.
        /// Gzip with Decompression Fallback works on any host, whatever headers it sends.
        /// </summary>
        [MenuItem("Tools/Egg Crush/Apply Web Release Settings")]
        public static void Apply()
        {
            NamedBuildTarget target = NamedBuildTarget.WebGL;

            PlayerSettings.productName = ProductName;
            PlayerSettings.runInBackground = true;
            // Go straight to the game's own menu. (Unity only honors this where the license allows it.)
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.stripUnusedMeshComponents = true;
            PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
            // Medium, not High: High saves a little more but can strip code that is only reached by reflection.
            PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Medium);

            PlayerSettings.WebGL.template = TemplateName;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            // The game uses try and catch around saved data, so exceptions must still work.
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            PlayerSettings.WebGL.wasm2023 = false;
            PlayerSettings.WebGL.initialMemorySize = 64;
            PlayerSettings.WebGL.maximumMemorySize = 2048;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;

            // Stored per machine in Library, not in the project.
            UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSize;

            ExcludeDesktopQualityFromWeb();

            AssetDatabase.SaveAssets();

            Debug.Log(
                "Web release settings applied and saved:\n"
                + "  productName = " + PlayerSettings.productName + "\n"
                + "  template = " + PlayerSettings.WebGL.template + "\n"
                + "  compressionFormat = " + PlayerSettings.WebGL.compressionFormat + ", decompressionFallback = " + PlayerSettings.WebGL.decompressionFallback + "\n"
                + "  il2cppCodeGeneration = " + PlayerSettings.GetIl2CppCodeGeneration(target) + "\n"
                + "  managedStrippingLevel = " + PlayerSettings.GetManagedStrippingLevel(target) + "\n"
                + "  exceptionSupport = " + PlayerSettings.WebGL.exceptionSupport + "\n"
                + "  debugSymbolMode = " + PlayerSettings.WebGL.debugSymbolMode + "\n"
                + "  memory = " + PlayerSettings.WebGL.initialMemorySize + " MB first, " + PlayerSettings.WebGL.memoryGrowthMode + " growth\n"
                + "  runInBackground = " + PlayerSettings.runInBackground + "\n"
                + "  codeOptimization = " + UnityEditor.WebGL.UserBuildSettings.codeOptimization);
        }

        /// <summary>Build the Web player into Builds/Web. The active build target must already be Web.</summary>
        [MenuItem("Tools/Egg Crush/Build Web")]
        public static void Build()
        {
            Apply();

            var scenes = new System.Collections.Generic.List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled)
                {
                    scenes.Add(scene.path);
                }
            }

            BuildPlayerOptions options = new BuildPlayerOptions();
            options.scenes = scenes.ToArray();
            options.locationPathName = BuildFolder;
            options.target = BuildTarget.WebGL;
            options.options = BuildOptions.None;

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log("Web build " + summary.result + ": " + (summary.totalSize / (1024f * 1024f)).ToString("0.0")
                + " MB in " + summary.totalTime.TotalMinutes.ToString("0.0") + " minutes, " + summary.totalErrors
                + " errors, at " + Path.GetFullPath(BuildFolder));
        }

        /// <summary>
        /// The Web build only ever runs the first quality level ("Mobile"). Excluding the desktop level
        /// keeps its render pipeline asset and shader variants out of the Web build.
        /// </summary>
        private static void ExcludeDesktopQualityFromWeb()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (assets == null || assets.Length == 0)
            {
                return;
            }

            SerializedObject quality = new SerializedObject(assets[0]);
            SerializedProperty levels = quality.FindProperty("m_QualitySettings");
            if (levels == null)
            {
                return;
            }

            bool changed = false;
            for (int i = 1; i < levels.arraySize; i++)
            {
                SerializedProperty excluded = levels.GetArrayElementAtIndex(i).FindPropertyRelative("excludedTargetPlatforms");
                if (excluded == null)
                {
                    continue;
                }

                bool found = false;
                for (int j = 0; j < excluded.arraySize; j++)
                {
                    if (excluded.GetArrayElementAtIndex(j).stringValue == "WebGL")
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    excluded.InsertArrayElementAtIndex(excluded.arraySize);
                    excluded.GetArrayElementAtIndex(excluded.arraySize - 1).stringValue = "WebGL";
                    changed = true;
                }
            }

            if (changed)
            {
                quality.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
