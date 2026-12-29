using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// ─────────────────────────────────────────────────────────────────────────────
// AttendanceBuilder : 로비 출석 창(Attendance_BG)에 AttendanceUI 를 붙이고 인스펙터를 연결하는 "에디터 전용" 도구.
//   - 아직 연결되지 않았으면 컴파일이 끝난 뒤 한 번 자동으로 연결한다.
//   - 다시 연결: 메뉴 Tools > TAA > 출석창 연결
// ─────────────────────────────────────────────────────────────────────────────
public static class AttendanceBuilder
{
    private const string ScenePath = "Assets/Scenes/LobbyPage.unity";
    private const string UiScriptGuid = "c909cedc4ca5431a93b05d59a4aa3493";
    private const string GoldIconGuid = "08926b6e197ad7c46a0fa4338b695ec6";
    private const string JemIconGuid = "db20c776565b9754cad762df4dd411ab";
    private const string LogPath = "Logs/AttendanceBuilder.log";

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

    [MenuItem("Tools/TAA/출석창 연결")]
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
                    if (t.name == "Attendance_BG") window = t;
            if (window == null) throw new Exception("Attendance_BG not found");

            AttendanceUI ui = window.GetComponent<AttendanceUI>();
            if (ui == null) ui = window.gameObject.AddComponent<AttendanceUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("goldIcon").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(GoldIconGuid));
            so.FindProperty("jemIcon").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(JemIconGuid));
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("scene save failed");
            if (openedByMe) EditorSceneManager.CloseScene(scene, true);
            File.WriteAllText(LogPath, "BUILD OK " + DateTime.Now);
            Debug.Log("[AttendanceBuilder] 출석 창을 연결하고 " + ScenePath + " 를 저장했어요.");
        }
        catch (Exception e)
        {
            File.WriteAllText(LogPath, "BUILD FAIL " + e);
            Debug.LogError("[AttendanceBuilder] 실패: " + e);
        }
    }
}
