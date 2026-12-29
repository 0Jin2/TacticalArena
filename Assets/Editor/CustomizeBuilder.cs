using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Tools > TAA > 커스터마이즈 창 연결 : 로비의 커스터마이즈 창에 스크립트를 붙이고 칸을 연결한다.
public static class CustomizeBuilder
{
    [MenuItem("Tools/TAA/커스터마이즈 창 연결")]
    public static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/LobbyPage.unity", OpenSceneMode.Single);
        Transform root = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == "Customize_BG") root = t;
        if (root == null) { Debug.LogError("[TAA] Customize_BG 를 찾지 못했습니다."); return; }

        var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>("Assets/Script/Play/InGame/Character/CharacterCatalog.asset");
        var profile = Object.FindFirstObjectByType<LobbyProfileUI>(FindObjectsInactive.Include);
        Sprite frame = null;
        if (profile != null)
        {
            var p = new SerializedObject(profile);
            p.FindProperty("heroCatalog").objectReferenceValue = catalog;
            var image = p.FindProperty("profileFrameImage").objectReferenceValue as Image;
            frame = p.FindProperty("defaultFrame").objectReferenceValue as Sprite;
            if (frame == null && image != null) frame = image.sprite;
            p.ApplyModifiedPropertiesWithoutUndo();
        }

        var ui = root.GetComponent<CustomizePopupUI>();
        if (ui == null) ui = root.gameObject.AddComponent<CustomizePopupUI>();
        var so = new SerializedObject(ui);
        so.FindProperty("heroCatalog").objectReferenceValue = catalog;
        so.FindProperty("defaultFrame").objectReferenceValue = frame;

        var popup = root.Find("CustomizePopup");
        var title = popup.Find("Title").GetComponentInChildren<TMP_Text>(true);
        var name = popup.Find("PreviewPanel/PreviewName").GetComponent<TMP_Text>();
        so.FindProperty("font").objectReferenceValue = name != null ? name.font : title.font;
        so.FindProperty("previewImage").objectReferenceValue = popup.Find("PreviewPanel/PreviewBG/PreviewImage").GetComponent<Image>();
        so.FindProperty("previewName").objectReferenceValue = name;
        so.FindProperty("previewState").objectReferenceValue = popup.Find("PreviewPanel/PreviewState").GetComponent<TMP_Text>();
        so.FindProperty("actionButton").objectReferenceValue = popup.Find("PreviewPanel/Action_BT").GetComponent<Button>();
        so.FindProperty("actionText").objectReferenceValue = popup.Find("PreviewPanel/Action_BT").GetComponentInChildren<TMP_Text>(true);

        string[] names = { "IconContent", "FrameContent", "EmoteContent", "EffectContent" };
        var tabs = so.FindProperty("tabs");
        var contents = so.FindProperty("contents");
        var templates = so.FindProperty("slotTemplates");
        tabs.arraySize = contents.arraySize = templates.arraySize = 4;
        for (int i = 0; i < 4; i++)
        {
            tabs.GetArrayElementAtIndex(i).objectReferenceValue = popup.Find("TabGroup/Tab_" + i).GetComponent<Toggle>();
            var content = popup.Find(names[i] + "/SlotScroll/Viewport/Content");
            contents.GetArrayElementAtIndex(i).objectReferenceValue = content;
            templates.GetArrayElementAtIndex(i).objectReferenceValue = content.Find("SlotTemplate").gameObject;
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[TAA] 커스터마이즈 창 연결 완료");
    }
}
