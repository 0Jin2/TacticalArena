using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// ─────────────────────────────────────────────────────────────────────────────
// RankBuilder : 로비 랭크 창(Rank_BG)에 RankUI 를 붙이는 "에디터 전용" 도구.
//   - 아직 연결되지 않았으면 컴파일이 끝난 뒤 한 번 자동으로 연결한다.
//   - 다시 연결: 메뉴 Tools > TAA > 랭크창 연결
// ─────────────────────────────────────────────────────────────────────────────
public static class RankBuilder
{
    private const string ScenePath = "Assets/Scenes/LobbyPage.unity";
    private const string UiScriptGuid = "789dba775770428ab5183f07684256d5";
    private const string LogPath = "Logs/RankBuilder.log";

    [InitializeOnLoadMethod]
    private static void AutoRun()
    {
        EditorApplication.delayCall += TryAutoBuild;
    }

    private static void TryAutoBuild()
    {
        if (Application.isBatchMode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += TryAutoBuild; return; }
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists(ScenePath) || File.ReadAllText(ScenePath).Contains(UiScriptGuid)) return;
        Build();
    }

    [MenuItem("Tools/TAA/랭크창 연결")]
    public static void Build()
    {
        try
        {
            Directory.CreateDirectory("Logs");
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool openedByMe = !scene.isLoaded;
            if (openedByMe) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

            Transform window = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Rank_BG") window = t;
            if (window == null) throw new Exception("Rank_BG not found");

            if (window.GetComponent<RankUI>() == null) window.gameObject.AddComponent<RankUI>();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("scene save failed");
            if (openedByMe) EditorSceneManager.CloseScene(scene, true);
            File.WriteAllText(LogPath, "BUILD OK " + DateTime.Now);
            Debug.Log("[RankBuilder] 랭크 창을 연결하고 " + ScenePath + " 를 저장했어요.");
        }
        catch (Exception e)
        {
            File.WriteAllText(LogPath, "BUILD FAIL " + e);
            Debug.LogError("[RankBuilder] 실패: " + e);
        }
    }
}
