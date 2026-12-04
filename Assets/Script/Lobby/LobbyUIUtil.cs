using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// LobbyUIUtil : 로비 UI 스크립트들이 같이 쓰는 작은 도우미 함수 모음
//   - 자식 오브젝트를 "이름"으로 찾아서 글자/그림을 바꾸는 함수
//   - 목록 UI 에서 템플릿(견본) 한 줄을 복제해서 여러 줄을 만드는 함수
//   - 일러스트 그림을 비율을 유지한 채 영역에 꽉 채우는 함수
//  (MonoBehaviour 가 아니라서 오브젝트에 붙이지 않습니다. 다른 스크립트에서 불러 쓰기만 합니다.)
// ─────────────────────────────────────────────────────────────────────────────
public static class LobbyUIUtil
{
    // root 아래(손자까지 전부)에서 이름이 childName 인 오브젝트를 찾는다. 꺼져 있는 오브젝트도 찾는다.
    public static Transform FindDeep(Transform root, string childName)
    {
        if (root == null) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t != root && t.name == childName) return t;
        }
        return null;
    }

    public static T Find<T>(Transform root, string childName) where T : Component
    {
        Transform t = FindDeep(root, childName);
        return t != null ? t.GetComponent<T>() : null;
    }

    // 이름으로 찾은 글자(TMP)에 내용 넣기
    public static void SetText(Transform root, string childName, string value)
    {
        TMP_Text text = Find<TMP_Text>(root, childName);
        if (text != null) text.text = value;
    }

    // 이름으로 찾은 Image 에 그림 넣기 (그림이 없으면 Image 를 숨김)
    public static void SetSprite(Transform root, string childName, Sprite sprite)
    {
        Image image = Find<Image>(root, childName);
        if (image == null) return;
        image.sprite = sprite;
        image.enabled = sprite != null;
    }

    // 이름으로 찾은 오브젝트 켜기/끄기
    public static void SetActive(Transform root, string childName, bool active)
    {
        Transform t = FindDeep(root, childName);
        if (t != null) t.gameObject.SetActive(active);
    }

    // 템플릿(꺼져 있는 견본 오브젝트)을 복제해서 parent 아래에 새로 만든다
    public static GameObject Spawn(GameObject template, Transform parent)
    {
        if (template == null || parent == null) return null;
        GameObject clone = Object.Instantiate(template, parent);
        clone.SetActive(true);
        return clone;
    }

    // parent 아래에서 템플릿을 뺀 나머지(전에 복제한 것들)를 전부 지운다
    public static void ClearSpawned(Transform parent, GameObject template)
    {
        if (parent == null) return;
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            GameObject child = parent.GetChild(i).gameObject;
            if (child == template) continue;
            child.SetActive(false);          // 같은 프레임에 레이아웃에서 바로 빠지도록 먼저 끈다
            Object.Destroy(child);
        }
    }

    // 일러스트를 비율을 유지한 채 부모 영역을 꽉 채운다 (넘치는 부분은 부모의 RectMask2D 가 잘라 줌)
    public static void FitEnvelope(Image image)
    {
        if (image == null || image.sprite == null) return;
        RectTransform rt = image.rectTransform;
        RectTransform parent = rt.parent as RectTransform;
        if (parent == null) return;

        Vector2 area = parent.rect.size;
        if (area.x <= 0f || area.y <= 0f) return;

        float spriteAspect = image.sprite.rect.width / image.sprite.rect.height;
        float areaAspect = area.x / area.y;
        Vector2 size = spriteAspect > areaAspect
            ? new Vector2(area.y * spriteAspect, area.y)   // 그림이 더 넓음 → 높이에 맞춤
            : new Vector2(area.x, area.x / spriteAspect);  // 그림이 더 좁음 → 너비에 맞춤

        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;
        image.preserveAspect = false;
    }
}
