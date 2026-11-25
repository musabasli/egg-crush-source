using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Editor-only: applies the release settings and builds the game, for the Web (the page that
// plays in a browser, on a computer or a phone) and for Windows (the version people download).
// Menu: Tools > Egg Crush.

namespace EasterGame.EditorTools
{
    public static class WebBuildSettings
    {
        public const string ProductName = "Egg Crush";
        public const string Version = "1.0.0";
        public const string BuildFolder = "Builds/Web";
        public const string WindowsBuildFolder = "Builds/Windows";
        public const string WindowsExeName = "EggCrush.exe";
        private const string TemplateName = "PROJECT:EggCrush";
        private const string IconPath = "Assets/Game/Icons/AppIcon.png";

        /// <summary>
        /// Settings for a Web release that runs on itch.io and on the game portals.
        /// Gzip with Decompression Fallback works on any host, whatever headers it sends.
        /// </summary>
        [MenuItem("Tools/Egg Crush/Apply Web Release Settings")]
        public static void Apply()
        {
            NamedBuildTarget target = NamedBuildTarget.WebGL;

            PlayerSettings.productName = ProductName;
            PlayerSettings.bundleVersion = Version;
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

            UseFirstQualityLevelOnly("WebGL");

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
        /// Settings for the Windows version: a borderless full screen window that can also be resized
        /// (Alt and Enter switch), the game's own icon, and the same picture quality as the Web version.
        /// </summary>
        [MenuItem("Tools/Egg Crush/Apply Windows Release Settings")]
        public static void ApplyWindows()
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            }
            else
            {
                Debug.LogWarning("No icon at " + IconPath + ": the program keeps the default icon.");
            }

            UseFirstQualityLevelOnly("Standalone");
            AssetDatabase.SaveAssets();

            Debug.Log(
                "Windows release settings applied and saved:\n"
                + "  productName = " + PlayerSettings.productName + ", version = " + PlayerSettings.bundleVersion + "\n"
                + "  fullScreenMode = " + PlayerSettings.fullScreenMode + ", resizableWindow = " + PlayerSettings.resizableWindow + "\n"
                + "  scriptingBackend = " + PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) + "\n"
                + "  icon = " + (icon != null ? IconPath : "default"));
        }

        /// <summary>
        /// Build the Windows version into Builds/Windows. Unity switches the build target to Windows for it.
        /// Afterwards the target goes back to what it was (normally Web), so the next Web build needs no
        /// switching by hand.
        /// </summary>
        [MenuItem("Tools/Egg Crush/Build Windows")]
        public static void BuildWindows()
        {
            // The program must carry the game's icon: without it, stop before anything is changed or built.
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath) == null)
            {
                Debug.LogError("Windows build stopped: no icon texture could be loaded from " + IconPath + ".");
                return;
            }

            BuildTarget before = EditorUserBuildSettings.activeBuildTarget;
            ApplyWindows();

            var scenes = new System.Collections.Generic.List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled)
                {
                    scenes.Add(scene.path);
                }
            }

            // Start from an empty folder, so nothing from an older build is left in the download.
            if (Directory.Exists(WindowsBuildFolder))
            {
                Directory.Delete(WindowsBuildFolder, true);
            }

            BuildPlayerOptions options = new BuildPlayerOptions();
            options.scenes = scenes.ToArray();
            options.locationPathName = WindowsBuildFolder + "/" + WindowsExeName;
            options.target = BuildTarget.StandaloneWindows64;
            options.targetGroup = BuildTargetGroup.Standalone;
            options.options = BuildOptions.None;

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log("Windows build " + summary.result + ": " + (summary.totalSize / (1024f * 1024f)).ToString("0.0")
                + " MB in " + summary.totalTime.TotalMinutes.ToString("0.0") + " minutes, " + summary.totalErrors
                + " errors, at " + Path.GetFullPath(WindowsBuildFolder));

            if (EditorUserBuildSettings.activeBuildTarget != before)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(before), before);
            }
        }

        /// <summary>
        /// The game only ever runs the first quality level ("Mobile"), on every platform, so the Windows
        /// version looks like the Web version. Excluding the other levels for a platform keeps their render
        /// pipeline assets and shader variants out of its build, and making the first level the platform's
        /// default is what the player starts with.
        /// </summary>
        private static void UseFirstQualityLevelOnly(string platform)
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
            SerializedProperty defaults = quality.FindProperty("m_PerPlatformDefaultQuality");
            if (defaults != null && defaults.isArray)
            {
                for (int i = 0; i < defaults.arraySize; i++)
                {
                    SerializedProperty entry = defaults.GetArrayElementAtIndex(i);
                    SerializedProperty key = entry.FindPropertyRelative("first");
                    SerializedProperty value = entry.FindPropertyRelative("second");
                    if (key != null && value != null && key.stringValue == platform && value.intValue != 0)
                    {
                        value.intValue = 0;
                        changed = true;
                    }
                }
            }

            // The first level must be included for the platform, or the platform would have no level at all
            // (this project's first level, "Mobile", started out excluded from Standalone).
            if (levels.arraySize > 0)
            {
                SerializedProperty first = levels.GetArrayElementAtIndex(0).FindPropertyRelative("excludedTargetPlatforms");
                if (first != null)
                {
                    for (int j = first.arraySize - 1; j >= 0; j--)
                    {
                        if (first.GetArrayElementAtIndex(j).stringValue == platform)
                        {
                            first.DeleteArrayElementAtIndex(j);
                            changed = true;
                        }
                    }
                }
            }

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
                    if (excluded.GetArrayElementAtIndex(j).stringValue == platform)
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    excluded.InsertArrayElementAtIndex(excluded.arraySize);
                    excluded.GetArrayElementAtIndex(excluded.arraySize - 1).stringValue = platform;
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
