using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
public static class CI
{
    public static void Build()
    {
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = "Build/Bodycam.apk",
            target = BuildTarget.Android,
            options = BuildOptions.None
        });
        if (r.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
