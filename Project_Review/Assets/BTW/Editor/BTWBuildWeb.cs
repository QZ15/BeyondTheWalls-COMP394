using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

internal static class BTWBuildWeb
{
    const string ScenePath = "Assets/BTW/Level01/OccupiedVillage/Scenes/BTW_Level1_Production_03.unity";

    [MenuItem("Beyond The Walls/Build Level 1 R3 for Web")]
    static void BuildFromMenu()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before building.");
        string folder = EditorUtility.SaveFolderPanel("Choose the Level 1 Web output folder", "", "");
        if (string.IsNullOrEmpty(folder)) return;
        Run(folder, null);
    }

    // Unity batch mode: -buildTarget WebGL -executeMethod BTWBuildWeb.BuildFromCommandLine -btwOutput <directory>
    public static void BuildFromCommandLine()
    {
        var args = Environment.GetCommandLineArgs();
        string ReadOption(string name)
        {
            int index = Array.IndexOf(args, name);
            return index >= 0 && args.Length > index + 1 ? args[index + 1] : null;
        }
        string output = ReadOption("-btwOutput");
        if (string.IsNullOrWhiteSpace(output)) throw new ArgumentException("Specify -btwOutput <directory>.");
        Run(output, ReadOption("-btwReport"));
    }

    static void Run(string folder, string reportPath)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            throw new InvalidOperationException("Install Web Build Support for this Unity Editor.");
        Directory.CreateDirectory(folder);
        var previousCompression = PlayerSettings.WebGL.compressionFormat;
        BuildReport report;
        try
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { ScenePath },
                locationPathName = folder,
                target = BuildTarget.WebGL,
                options = BuildOptions.DetailedBuildReport
            });
        }
        finally
        {
            PlayerSettings.WebGL.compressionFormat = previousCompression;
        }
        var result = report.summary;
        var lines = new[] {
            $"{result.result} | {result.totalSize} bytes | {result.totalTime} | errors {result.totalErrors} | warnings {result.totalWarnings}",
            result.outputPath
        }.Concat(report.steps.SelectMany(step => step.messages.Where(message =>
            message.type == LogType.Warning || message.type == LogType.Error).Select(message => step.name + " | " + message.content)));
        if (!string.IsNullOrEmpty(reportPath)) File.WriteAllLines(reportPath, lines);
        Debug.Log(string.Join("\n", lines));
        if (result.result != BuildResult.Succeeded) throw new InvalidOperationException("Level 1 Web build " + result.result);
    }
}
