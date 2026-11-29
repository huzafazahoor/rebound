using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TankArena.EditorTools
{
    /// <summary>
    /// Batch WebGL build for the portfolio site:
    ///   Unity.exe -batchmode -quit -projectPath . -buildTarget WebGL -executeMethod TankArena.EditorTools.PortfolioBuild.BuildWebGL -outPath Builds/rebound
    /// Gzip with a decompression fallback, so it runs on hosts that don't send Content-Encoding (GitHub Pages).
    /// </summary>
    public static class PortfolioBuild
    {
        public static void BuildWebGL()
        {
            string outPath = Argument("-outPath") ?? "Builds/rebound";

            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.runInBackground = true;

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = outPath,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            });

            if (report.summary.result == BuildResult.Succeeded)
            {
                // Replace Unity's fixed-size page with the full-window host page, stamped with a cache-busting version.
                string host = System.IO.File.ReadAllText("WebHost/index.html")
                    .Replace("__BUILD__", DateTime.UtcNow.ToString("yyyyMMdd-HHmm"));
                System.IO.File.WriteAllText(System.IO.Path.Combine(outPath, "index.html"), host);
            }

            Debug.Log($"PortfolioBuild: {report.summary.result}, {report.summary.totalSize / (1024f * 1024f):0.0} MB, " +
                      $"{report.summary.totalErrors} errors -> {outPath}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        private static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
