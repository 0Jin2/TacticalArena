using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 메뉴 Tools > TAA > 로비 팝업 순서 맞추기 : 영웅 팝업의 캐릭터 그림(순서 1)보다 스킨 창이 앞에 오게 한다
public static class LobbyPopupOrderFix
{
    [MenuItem("Tools/TAA/로비 팝업 순서 맞추기")]
    public static void Apply()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/LobbyPage.unity");
        foreach (var root in scene.GetRootGameObjects())
            foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
                if (canvas.name == "CharacterSkin_BG" || canvas.name == "WeaponSkin_BG")
                {
                    var so = new SerializedObject(canvas);
                    so.FindProperty("m_SortingOrder").intValue = 2;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Debug.Log("[LobbyOrder] " + canvas.name + " = 2");
                }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
