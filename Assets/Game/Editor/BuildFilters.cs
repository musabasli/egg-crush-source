using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Editor-only: keeps things the game does not use out of the built game.

namespace EasterGame.EditorTools
{
    /// <summary>
    /// Unity's performance testing package writes two small text files into Assets/Resources before every build:
    /// a list of every installed package with its version, and its own settings. Everything in a Resources folder
    /// is packed into the game, so the list would ship with it. The game never reads either file. This runs after
    /// that package's own step and removes the files again, before the build collects what to pack. The package
    /// still tidies up after the build as usual and simply finds nothing left to delete.
    /// </summary>
    public sealed class BuildInfoCleaner : IPreprocessBuildWithReport
    {
        private static readonly string[] Files =
        {
            "Assets/Resources/PerformanceTestRunInfo.json",
            "Assets/Resources/PerformanceTestRunSettings.json"
        };

        /// <summary>Later than the package's step, which uses order 0.</summary>
        public int callbackOrder
        {
            get { return 1000; }
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            for (int i = 0; i < Files.Length; i++)
            {
                DeleteIfThere(Files[i]);
                DeleteIfThere(Files[i] + ".meta");
            }
        }

        private static void DeleteIfThere(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    /// Some editor tool packages bring a small runtime assembly along. The game never calls into them, so they
    /// are left out of every build: the player gets nothing the game does not need.
    /// </summary>
    public sealed class ToolAssemblyFilter : IFilterBuildAssemblies
    {
        /// <summary>File names, without ".dll", of the assemblies that never ship.</summary>
        private static readonly string[] Excluded = { "MCPForUnity.Runtime" };

        public int callbackOrder
        {
            get { return 0; }
        }

        public string[] OnFilterAssemblies(BuildOptions buildOptions, string[] assemblies)
        {
            List<string> kept = new List<string>(assemblies.Length);
            for (int i = 0; i < assemblies.Length; i++)
            {
                string name = Path.GetFileNameWithoutExtension(assemblies[i]);
                if (Array.IndexOf(Excluded, name) >= 0)
                {
                    Debug.Log("Left out of the build: " + name);
                    continue;
                }

                kept.Add(assemblies[i]);
            }

            return kept.ToArray();
        }
    }
}
