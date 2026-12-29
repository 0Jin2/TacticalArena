using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 로그인 화면의 로딩 패널을 복사해 Resources/ReturnLoading 프리팹을 만든다.
public static class ReturnLoadingBuilder
{
    private const string LoginScene = "Assets/Scenes/LoginPage.unity";
    private const string PrefabPath = "Assets/Resources/ReturnLoading.prefab";

    [MenuItem("Tools/TAA/로딩창 프리팹 만들기")]
    public static void Build()
    {
        var scene = SceneManager.GetSceneByPath(LoginScene);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(LoginScene, OpenSceneMode.Additive);

        Login_Lobby login = null;
        foreach (var go in scene.GetRootGameObjects())
            if (login == null) login = go.GetComponentInChildren<Login_Lobby>(true);

        if (login == null || login.loadingScreen == null)
        {
            Debug.LogError("[ReturnLoadingBuilder] LoginPage 에서 로딩 패널을 찾지 못했습니다.");
        }
        else
        {
            var root = new GameObject("ReturnLoading", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var source = login.loadingScreen.GetComponentInParent<Canvas>(true).rootCanvas.GetComponent<CanvasScaler>();
            if (source != null) EditorUtility.CopySerialized(source, root.GetComponent<CanvasScaler>());

            var panel = Object.Instantiate(login.loadingScreen, root.transform, false);
            panel.name = login.loadingScreen.name;
            panel.SetActive(true);

            var view = root.AddComponent<ReturnLoadingView>();
            view.messages = login.randomMessages;
            foreach (var text in panel.GetComponentsInChildren<TMP_Text>(true))
                if (login.loadingMessage != null && text.name == login.loadingMessage.name) view.message = text;

            Directory.CreateDirectory("Assets/Resources");
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("[ReturnLoadingBuilder] 저장: " + PrefabPath + " (문구 연결: " + (view == null || login.loadingMessage != null) + ")");
        }

        if (opened) EditorSceneManager.CloseScene(scene, true);
    }
}
