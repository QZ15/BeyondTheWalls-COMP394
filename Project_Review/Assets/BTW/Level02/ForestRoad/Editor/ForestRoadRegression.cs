using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;

internal static partial class ForestRoadBuilder
{
    const string VillageRegression = "BTW.ForestRoad.VillageRegression";
    const string VillageReport = "Logs/OccupiedVillage-PlaySmoke.txt";

    [InitializeOnLoadMethod]
    static void ResumeVillageRegression()
    {
        if (SessionState.GetBool(VillageRegression,false)) EditorApplication.update+=PollVillageRegression;
    }

    // Runs the project's existing village smoke suite against shared gameplay changes.
    public static void ValidateVillage()
    {
        Directory.CreateDirectory(Output);
        EditorSceneManager.OpenScene(Benchmark,OpenSceneMode.Single);
        var gameView=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if (gameView!=null) EditorWindow.GetWindow(gameView).Focus();
        SessionState.SetBool(VillageRegression,true);
        SessionState.SetString(VillageRegression+".timestamp",File.GetLastWriteTimeUtc(VillageReport).Ticks.ToString());
        SessionState.SetFloat(VillageRegression+".start",(float)EditorApplication.timeSinceStartup);
        EditorApplication.update+=PollVillageRegression;
        OccupiedVillagePlayModeSmoke.StartPlaySmoke();
    }

    static void PollVillageRegression()
    {
        long before=long.Parse(SessionState.GetString(VillageRegression+".timestamp","0"));
        double deadline=SessionState.GetFloat(VillageRegression+".start",0)+200;
        if (!EditorApplication.isPlayingOrWillChangePlaymode && File.GetLastWriteTimeUtc(VillageReport).Ticks>before)
        {
            FinishVillageRegression();
            var lines=File.ReadAllLines(VillageReport);
            File.WriteAllLines(Path.Combine(Output,"Level1 R3 regression.txt"),lines);
            EditorApplication.Exit(lines.Any(l=>l.StartsWith("FAIL",StringComparison.Ordinal))?1:0);
        }
        else if (EditorApplication.timeSinceStartup>=deadline)
        {
            FinishVillageRegression();
            File.WriteAllText(Path.Combine(Output,"Level1 R3 regression.txt"),"Timed out waiting for the existing smoke test.");
            EditorApplication.Exit(1);
        }
    }

    static void FinishVillageRegression()
    {
        EditorApplication.update-=PollVillageRegression;
        SessionState.EraseBool(VillageRegression);
    }
}
