using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Tools > TAA > UI 점검 : 씬의 버튼 연결을 검사하고 화면 그림을 Library/TAAAudit 에 저장한다. (씬은 바꾸지 않는다)
public static class UIAuditTool
{
    private const string Out = "Library/TAAAudit";
    private static readonly string[] Scenes =
    {
        "Assets/Scenes/LoginPage.unity", "Assets/Scenes/LobbyPage.unity",
        "Assets/Scenes/PlayScene/TDM.unity", "Assets/Scenes/PlayScene/BOMB.unity",
        "Assets/Scenes/PlayScene/CTF.unity", "Assets/Scenes/PlayScene/FALL.unity",
    };

    [MenuItem("Tools/TAA/UI 점검 (보고서와 그림)")]
    public static void Run()
    {
        Directory.CreateDirectory(Out);
        var report = new StringBuilder();
        string code = string.Join("\n", Directory.GetFiles("Assets/Script", "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (string path in Scenes)
        {
            Scene scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                Buttons(scene, path, code, report);
                Tree(scene, path);
                if (!path.Contains("LoginPage")) Pictures(scene, Path.GetFileNameWithoutExtension(path), report);
            }
            catch (System.Exception e) { report.AppendLine("ERROR " + path + " : " + e); }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        File.WriteAllText(Out + "/buttons.txt", report.ToString());
        Debug.Log("[TAA] UI 점검 완료: " + Out);
    }

    private static string PathOf(Transform t)
    {
        return t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;
    }

    private static IEnumerable<T> All<T>(Scene scene) where T : Component
    {
        return scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));
    }

    private static void Buttons(Scene scene, string path, string code, StringBuilder report)
    {
        report.AppendLine("=== " + path);
        foreach (var t in All<Transform>(scene))
        {
            int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
            if (missing > 0) report.AppendLine("MISSING-SCRIPT " + PathOf(t));
        }

        // 다른 스크립트의 인스펙터 칸에 연결된 오브젝트 모으기
        var referenced = new Dictionary<Object, List<string>>();
        foreach (var behaviour in All<MonoBehaviour>(scene))
        {
            if (behaviour == null) continue;
            var so = new SerializedObject(behaviour);
            var p = so.GetIterator();
            while (p.Next(true))
            {
                if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue == null) continue;
                var value = p.objectReferenceValue;
                var key = value is Component c ? c.gameObject : value;
                if (key == behaviour.gameObject && p.name == "m_GameObject") continue;
                if (p.name.StartsWith("m_")) continue;
                if (!referenced.ContainsKey(key)) referenced[key] = new List<string>();
                referenced[key].Add(behaviour.GetType().Name + "." + p.propertyPath);
            }
        }

        int total = 0, bad = 0;
        foreach (var button in All<Button>(scene))
        {
            total++;
            var ev = button.onClick;
            var calls = new List<string>();
            bool broken = false;
            for (int i = 0; i < ev.GetPersistentEventCount(); i++)
            {
                Object target = ev.GetPersistentTarget(i);
                string method = ev.GetPersistentMethodName(i);
                bool ok = target != null && !string.IsNullOrEmpty(method) &&
                          target.GetType().GetMethods().Any(m => m.Name == method) &&
                          ev.GetPersistentListenerState(i) != UnityEventCallState.Off;
                if (!ok) broken = true;
                calls.Add((target != null ? target.GetType().Name : "NULL") + "." + method + (ok ? "" : " (BROKEN)"));
            }
            List<string> refs;
            referenced.TryGetValue(button.gameObject, out refs);
            bool byName = code.Contains("\"" + button.name + "\"");
            string state = broken ? "BROKEN" : calls.Count > 0 ? "inspector" : refs != null ? "script-field" : byName ? "by-name" : "NO-LINK";
            if (state == "BROKEN" || state == "NO-LINK") bad++;
            report.AppendLine(state + " | " + PathOf(button.transform)
                + (calls.Count > 0 ? " | call=" + string.Join(",", calls) : "")
                + (refs != null ? " | field=" + string.Join(",", refs.Take(3)) : ""));
        }
        report.AppendLine("buttons=" + total + " suspicious=" + bad);
    }

    private static void Tree(Scene scene, string path)
    {
        var text = new StringBuilder();
        foreach (var canvas in All<Canvas>(scene).Where(c => c.isRootCanvas || c.transform.parent == null))
            Walk(canvas.transform, 0, text);
        File.WriteAllText(Out + "/tree_" + Path.GetFileNameWithoutExtension(path) + ".txt", text.ToString());
    }

    private static void Walk(Transform t, int depth, StringBuilder text)
    {
        var rt = t as RectTransform;
        text.Append(' ', depth).Append(t.name).Append(t.gameObject.activeSelf ? "" : " [off]");
        if (rt != null)
            text.AppendFormat(" a({0:0.##},{1:0.##})-({2:0.##},{3:0.##}) p({4:0},{5:0}) s({6:0},{7:0})",
                rt.anchorMin.x, rt.anchorMin.y, rt.anchorMax.x, rt.anchorMax.y, rt.anchoredPosition.x, rt.anchoredPosition.y, rt.sizeDelta.x, rt.sizeDelta.y);
        var comps = t.GetComponents<MonoBehaviour>().Where(c => c != null).Select(c => c.GetType().Name)
            .Where(n => n != "Image" && n != "TextMeshProUGUI");
        if (comps.Any()) text.Append(" {").Append(string.Join(",", comps)).Append('}');
        text.AppendLine();
        if (depth > 6) return;
        foreach (Transform child in t) Walk(child, depth + 1, text);
    }

    // 각 화면(캔버스 바로 아래 패널)을 1920x1080 그림으로 저장
    private static void Pictures(Scene scene, string name, StringBuilder report)
    {
        var camGo = new GameObject("auditCam");
        SceneManager.MoveGameObjectToScene(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.scene = scene;
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.25f, 0.35f, 0.3f);
        cam.cullingMask = ~0;
        cam.enabled = false;
        var texture = new RenderTexture(1920, 1080, 24);
        cam.targetTexture = texture;

        var canvases = All<Canvas>(scene).Where(c => c.transform.parent == null).Where(c => c.renderMode != RenderMode.WorldSpace).ToList();
        foreach (var canvas in canvases)
        {
            var scaler = canvas.GetComponent<CanvasScaler>();
            float scale = 1f;
            if (scaler != null && scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize)
            {
                var r = scaler.referenceResolution;
                scale = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(1920f / r.x, 2f), Mathf.Log(1080f / r.y, 2f), scaler.matchWidthOrHeight));
                scaler.enabled = false;
            }
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            var rt = (RectTransform)canvas.transform;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1920f, 1080f) / scale;
            rt.localScale = Vector3.one * scale;
            rt.position = Vector3.zero;
        }
        cam.orthographicSize = 540f;
        cam.transform.position = new Vector3(0, 0, -1000);
        cam.nearClipPlane = 1f;
        cam.farClipPlane = 3000f;
        foreach (var root in scene.GetRootGameObjects())
            if (root != camGo && root.GetComponentInChildren<Canvas>(true) == null) root.SetActive(false);

        Shot(cam, texture, Out + "/" + name + "_0_default.png");
        int index = 1;
        foreach (var canvas in canvases)
        {
            var panels = new List<Transform>();
            foreach (Transform child in canvas.transform) panels.Add(child);
            foreach (var panel in panels.Where(p => !p.gameObject.activeSelf))
            {
                panel.gameObject.SetActive(true);
                Shot(cam, texture, Out + "/" + name + "_" + index + "_" + panel.name + ".png");
                report.AppendLine("picture " + name + "_" + index + " = " + canvas.name + "/" + panel.name);
                panel.gameObject.SetActive(false);
                index++;
            }
        }
        cam.targetTexture = null;
        Object.DestroyImmediate(texture);
        Object.DestroyImmediate(camGo);
    }

    private static void Shot(Camera cam, RenderTexture texture, string file)
    {
        Canvas.ForceUpdateCanvases();
        cam.Render();
        var old = RenderTexture.active;
        RenderTexture.active = texture;
        var picture = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        picture.Apply();
        RenderTexture.active = old;
        File.WriteAllBytes(file, picture.EncodeToPNG());
        Object.DestroyImmediate(picture);
    }
}
