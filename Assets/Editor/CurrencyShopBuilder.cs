using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// CurrencyShopBuilder : 로비 결제창(Currency_BG)의 화면을 만들고 인스펙터를 연결하는 "에디터 전용" 도구.
//   - 컴파일이 끝났을 때 결제창이 아직 없으면 한 번 자동으로 만든다.
//   - 다시 만들고 싶으면 메뉴 Tools > TAA > 결제창 다시 만들기
//   게임(빌드)에는 들어가지 않는다.
// ─────────────────────────────────────────────────────────────────────────────
public static class CurrencyShopBuilder
{
    private const string ScenePath = "Assets/Scenes/LobbyPage.unity";
    private const string UiScriptGuid = "7c1f4a2e9b6d4f0a8c53d1e2a4b7f961";
    private const string LogPath = "Logs/CurrencyShopBuilder.log";

    private static Sprite panelSprite, titleSprite, buttonSprite;
    private static TMP_FontAsset bodyFont, titleFont;
    private static float ppu = 1.33333f;

    private static readonly Color Dark = new Color(0.086f, 0.106f, 0.161f, 1f);
    private static readonly Color Light = new Color(0.86f, 0.91f, 0.97f, 1f);
    private static readonly Color Gold = new Color(1f, 0.82f, 0.34f, 1f);
    private static readonly Color CardColor = new Color(0.20f, 0.24f, 0.34f, 1f);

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
        if (!File.Exists(ScenePath)) return;
        string yaml = File.ReadAllText(ScenePath);
        // 결제창이 이미 최신 모양이면 다시 만들지 않는다 (TitleText2 = 제목 글꼴을 고친 판)
        if (yaml.Contains(UiScriptGuid) && yaml.Contains("TitleText2")) return;
        Build();
    }

    [MenuItem("Tools/TAA/결제창 다시 만들기")]
    public static void Build()
    {
        try
        {
            Directory.CreateDirectory("Logs");
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool openedByMe = !scene.isLoaded;
            if (openedByMe) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

            BuildInScene(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("scene save failed");
            File.WriteAllText(LogPath, "BUILD OK " + DateTime.Now);
            Debug.Log("[CurrencyShopBuilder] 결제창을 만들고 " + ScenePath + " 를 저장했어요.");

            try { RenderPreview(scene); }
            catch (Exception e) { File.AppendAllText(LogPath, "\nPREVIEW FAIL " + e); }

            // 미리보기용으로 바꾼 값은 버리고 저장된 상태로 되돌린다
            if (openedByMe) EditorSceneManager.CloseScene(scene, true);
            else if (SceneManager.sceneCount == 1) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }
        catch (Exception e)
        {
            File.WriteAllText(LogPath, "BUILD FAIL " + e);
            Debug.LogError("[CurrencyShopBuilder] 실패: " + e);
        }
    }

    private static Transform Need(Transform root, string path)
    {
        Transform t = root.Find(path);
        if (t == null) throw new Exception("not found: " + path);
        return t;
    }

    private static Transform FindCanvas(Scene scene)
    {
        foreach (var go in scene.GetRootGameObjects())
            if (go.name == "Canvas" && go.transform.Find("Currency_BG") != null) return go.transform;
        throw new Exception("Canvas/Currency_BG not found");
    }

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (var go in scene.GetRootGameObjects())
        {
            var c = go.GetComponentInChildren<T>(true);
            if (c != null) return c;
        }
        return null;
    }

    private static void BuildInScene(Scene scene)
    {
        Transform canvas = FindCanvas(scene);
        Transform bg = Need(canvas, "Currency_BG");

        panelSprite = Need(canvas, "MailPopup/MailWindow").GetComponent<Image>().sprite;
        titleSprite = Need(canvas, "MailPopup/MailWindow/Title").GetComponent<Image>().sprite;
        titleFont = Need(canvas, "MailPopup/MailWindow/Title").GetComponentInChildren<TMP_Text>(true).font;
        buttonSprite = Need(canvas, "ShopConfirm_BG/ShopConfirm/Yes_BT").GetComponent<Image>().sprite;
        bodyFont = Need(canvas, "ShopConfirm_BG/ShopConfirm/Message").GetComponent<TMP_Text>().font;
        Sprite goldIcon = Need(canvas, "GoldCurrency/CoinIC").GetComponent<Image>().sprite;
        Sprite jemIcon = Need(canvas, "JemCurrency/JemIC").GetComponent<Image>().sprite;

        IAPManager iap = FindInScene<IAPManager>(scene);
        AdRewardManager ads = FindInScene<AdRewardManager>(scene);
        if (iap == null || ads == null) throw new Exception("IAPManager / AdRewardManager not found");

        // ── 젬 상품 목록: 기획서(= 콘솔 IAPProduct 차트)의 6개. 아이콘은 기존 것을 작은 순서대로 사용
        string[] ids = { "jem_1100", "jem_3300", "jem_11000", "jem_33000", "jem_55000", "jem_99000" };
        int[] jems = { 50, 165, 550, 1650, 2750, 4950 };
        var icons = new List<Sprite>();
        var so = new SerializedObject(iap);
        var list = so.FindProperty("products");
        var oldIcons = OldGemIcons();
        for (int i = 0; i < ids.Length; i++) icons.Add(i < oldIcons.Count && oldIcons[i] != null ? oldIcons[i] : jemIcon);
        list.arraySize = ids.Length;
        for (int i = 0; i < ids.Length; i++) list.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue = ids[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        // ── 예전 창은 끄고, 예전에 만든 새 창이 있으면 지운다
        Transform old = bg.Find("Currency");
        if (old != null) old.gameObject.SetActive(false);
        Transform prev = bg.Find("ShopWindow");
        if (prev != null) UnityEngine.Object.DestroyImmediate(prev.gameObject);

        var ui = bg.GetComponent<CurrencyShopUI>();
        if (ui == null) ui = bg.gameObject.AddComponent<CurrencyShopUI>();
        ui.gemCards.Clear();
        ui.goldCards.Clear();
        ui.adCards.Clear();

        // ── 창 (다른 팝업들과 같이 9배 크기 단위를 쓴다. 180 x 80 = 화면에서 1620 x 720)
        RectTransform window = Panel(bg, "ShopWindow", panelSprite, Color.white);
        Center(window, 0, -6, 180, 80);
        window.localScale = new Vector3(9, 9, 1);

        RectTransform title = Panel(window, "Title", titleSprite, Color.white);
        TopLeft(title, 0, -11.5f, 46.6f, 12.8f);   // 창 위쪽에 붙는 제목표
        Text(title, "TitleText2", "재화 상점", bodyFont, 6f, Light, 0, 0, 46.6f, 12.8f);

        // ── 왼쪽 탭
        string[] tabNames = { "젬 충전", "골드 교환", "무료 받기" };
        ui.tabButtons = new Button[3];
        ui.tabImages = new Image[3];
        ui.tabPages = new GameObject[3];
        ui.tabOnSprite = ui.tabOffSprite = buttonSprite;
        ui.tabOnColor = Gold;
        ui.tabOffColor = Color.white;
        for (int i = 0; i < 3; i++)
        {
            Button tab = MakeButton(window, "Tab_" + i, 4, 4 + i * 15.5f, 34, 13.5f, i == 0 ? Gold : Color.white);
            Text(tab.transform, "Text", tabNames[i], bodyFont, 5f, Dark, 0, 0, 34, 13.5f);
            ui.tabButtons[i] = tab;
            ui.tabImages[i] = tab.GetComponent<Image>();
        }
        Text(window, "Guide", "젬은 결제 확인 후\n바로 지급돼요", bodyFont, 3.2f, Dark, 4, 62, 34, 12);

        // ── 오른쪽 페이지 3장 (136 x 72)
        for (int i = 0; i < 3; i++)
        {
            RectTransform page = Node(window, "Page_" + i);
            TopLeft(page, 40, 4, 136, 72);
            ui.tabPages[i] = page.gameObject;
            page.gameObject.SetActive(i == 0);
        }

        for (int i = 0; i < ids.Length; i++)
        {
            var card = new CurrencyShopUI.GemCard { productId = ids[i], defaultJem = jems[i] };
            RectTransform c = Card(ui.tabPages[0].transform, "Gem_" + ids[i], (i % 3) * 46.25f, (i / 3) * 37.5f);
            card.amountText = Text(c, "Amount", "젬 " + jems[i].ToString("N0"), bodyFont, 4.6f, Light, 1, 1, 41.5f, 7);
            Icon(c, icons[i], 13.75f, 8.5f, 16, 16);
            card.button = MakeButton(c, "Buy_BT", 3, 25, 37.5f, 8, Gold);
            card.priceText = Text(card.button.transform, "Price", "₩" + ids[i].Substring(4), bodyFont, 4.4f, Dark, 0, 0, 37.5f, 8);
            RectTransform badge = Panel(c, "Bonus", buttonSprite, new Color(1f, 0.45f, 0.35f, 1f));
            TopLeft(badge, 30, 8, 12.5f, 6);
            card.bonusText = Text(badge, "Text", "+10%", bodyFont, 3.4f, Color.white, 0, 0, 12.5f, 6);
            card.bonusBadge = badge.gameObject;
            badge.gameObject.SetActive(i > 0);
            ui.gemCards.Add(card);
        }

        string[] exIds = { "ex_gold_2500", "ex_gold_6600", "ex_gold_16500", "ex_gold_27500", "ex_gold_44000", "ex_gold_66000" };
        string[] exNames = { "골드 뭉치", "골드 꾸러미", "소형 골드", "중형 골드", "대형 골드", "특대형 골드" };
        int[] exGold = { 2500, 6600, 16500, 27500, 44000, 66000 };
        int[] exJem = { 50, 130, 330, 550, 880, 1320 };
        for (int i = 0; i < exIds.Length; i++)
        {
            var card = new CurrencyShopUI.GoldCard { itemId = exIds[i], itemName = exNames[i], defaultGold = exGold[i], defaultJem = exJem[i] };
            RectTransform c = Card(ui.tabPages[1].transform, "Gold_" + exIds[i], (i % 3) * 46.25f, (i / 3) * 37.5f);
            Text(c, "Name", exNames[i], bodyFont, 4.2f, Light, 1, 1, 41.5f, 6);
            Icon(c, goldIcon, 15.25f, 7.5f, 13, 13);
            card.amountText = Text(c, "Amount", "골드 " + exGold[i].ToString("N0"), bodyFont, 4f, Gold, 1, 19.5f, 41.5f, 5.5f);
            card.button = MakeButton(c, "Exchange_BT", 3, 25.5f, 37.5f, 7.5f, Color.white);
            Icon(card.button.transform, jemIcon, 4, 1.25f, 5, 5);
            card.priceText = Text(card.button.transform, "Price", "젬 " + exJem[i].ToString("N0"), bodyFont, 4.2f, Dark, 4, 0, 33.5f, 7.5f);
            ui.goldCards.Add(card);
        }

        string[] adIds = { "ad_gold", "ad_jem" };
        int[] adAmount = { 200, 3 };
        int[] adLimit = { 3, 1 };
        for (int i = 0; i < 2; i++)
        {
            var card = new CurrencyShopUI.AdCard { itemId = adIds[i], defaultAmount = adAmount[i], defaultLimit = adLimit[i] };
            RectTransform c = Card(ui.tabPages[2].transform, "Ad_" + adIds[i], 23.125f + i * 46.25f, 18.75f);
            card.amountText = Text(c, "Amount", (i == 0 ? "골드 " : "젬 ") + adAmount[i], bodyFont, 4.6f, Light, 1, 1, 41.5f, 7);
            Icon(c, i == 0 ? goldIcon : jemIcon, 14.25f, 8.5f, 15, 15);
            card.button = MakeButton(c, "Ad_BT", 3, 25, 37.5f, 8, Gold);
            card.leftText = Text(card.button.transform, "Left", "광고 보기 " + adLimit[i] + "/" + adLimit[i], bodyFont, 3.8f, Dark, 0, 0, 37.5f, 8);
            ui.adCards.Add(card);
        }

        // ── 확인 창 / 안내 창 / 처리 중 (창 위를 덮어서 뒤의 버튼을 못 누르게 한다)
        RectTransform confirm = Overlay(window, "Confirm");
        RectTransform box = Dialog(confirm);
        ui.confirmText = Text(box, "Message", "", bodyFont, 5f, Dark, 4, 4, 82, 24);
        ui.confirmNo = MakeButton(box, "No_BT", 9, 31, 33, 11, Color.white);
        Text(ui.confirmNo.transform, "Text", "아니오", bodyFont, 5f, Dark, 0, 0, 33, 11);
        ui.confirmYes = MakeButton(box, "Yes_BT", 48, 31, 33, 11, Gold);
        Text(ui.confirmYes.transform, "Text", "예", bodyFont, 5f, Dark, 0, 0, 33, 11);
        ui.confirmRoot = confirm.gameObject;

        RectTransform notice = Overlay(window, "Notice");
        RectTransform noticeBox = Dialog(notice);
        ui.noticeText = Text(noticeBox, "Message", "", bodyFont, 5f, Dark, 4, 4, 82, 24);
        ui.noticeOk = MakeButton(noticeBox, "Ok_BT", 28.5f, 31, 33, 11, Gold);
        Text(ui.noticeOk.transform, "Text", "확인", bodyFont, 5f, Dark, 0, 0, 33, 11);
        ui.noticeRoot = notice.gameObject;

        RectTransform busy = Overlay(window, "Busy");
        Text(busy, "Text", "처리 중이에요...", bodyFont, 7f, Color.white, 0, 33, 180, 14);
        ui.busyRoot = busy.gameObject;

        confirm.gameObject.SetActive(false);
        notice.gameObject.SetActive(false);
        busy.gameObject.SetActive(false);

        Transform close = bg.Find("X_BT");
        if (close != null) close.SetAsLastSibling();

        // ── 예전 광고 버튼 연결은 비운다 (새 카드는 CurrencyShopUI 가 그림)
        ads.goldAdButton = null;
        ads.jemAdButton = null;
        ads.goldCountText = null;
        ads.jemCountText = null;
        EditorUtility.SetDirty(ads);

        // ── 상단 골드 / 젬을 누르면 결제창 열기
        ui.clickSound = Hook(Need(canvas, "GoldCurrency").GetComponent<Button>(), bg.gameObject, ui.OpenGold);
        Hook(Need(canvas, "JemCurrency").GetComponent<Button>(), bg.gameObject, ui.OpenGem);

        EditorUtility.SetDirty(ui);
        EditorUtility.SetDirty(iap);
    }

    // 예전 상품 목록에서 쓰던 젬 아이콘 6장
    private static List<Sprite> OldGemIcons()
    {
        var result = new List<Sprite>();
        string[] guids =
        {
            "b7777de29adb8ed469eb2f67822cfd3b", "ffe99fe9bf070294b85468f4e6a45ceb", "ed54cd29bb83b0a469ce01d7a4f47664",
            "f9f626fba3a8fa6458074017d2acd097", "899b40c1bf443b94780ebad747782e4a", "072b170d28495d14b9480ea677959018"
        };
        foreach (var guid in guids)
            result.Add(AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guid)));
        return result;
    }

    // 버튼의 예전 "Currency_BG 켜기" 연결을 빼고 새 함수를 연결한다. 클릭 소리(AudioSource)를 돌려준다.
    private static AudioSource Hook(Button button, GameObject window, UnityAction open)
    {
        AudioSource sound = null;
        for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
        {
            var target = button.onClick.GetPersistentTarget(i);
            if (target is AudioSource) sound = (AudioSource)target;
            if (target == window || target is CurrencyShopUI || target == null)
                UnityEventTools.RemovePersistentListener(button.onClick, i);
        }
        UnityEventTools.AddPersistentListener(button.onClick, open);
        button.enabled = true;
        EditorUtility.SetDirty(button);
        return sound;
    }

    // ── 화면 만들기 도우미 ────────────────────────────────────────
    private static RectTransform Node(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    private static void TopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void Center(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y * 9);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static RectTransform Panel(Transform parent, string name, Sprite sprite, Color color)
    {
        RectTransform rt = Node(parent, name);
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        image.pixelsPerUnitMultiplier = ppu;
        image.color = color;
        return rt;
    }

    private static RectTransform Card(Transform parent, string name, float x, float y)
    {
        RectTransform c = Panel(parent, name, buttonSprite, CardColor);
        TopLeft(c, x, y, 43.5f, 34.5f);
        return c;
    }

    private static TMP_Text Text(Transform parent, string name, string value, TMP_FontAsset font, float size, Color color, float x, float y, float w, float h)
    {
        RectTransform rt = Node(parent, name);
        TopLeft(rt, x, y, w, h);
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = value;
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }

    private static void Icon(Transform parent, Sprite sprite, float x, float y, float w, float h)
    {
        RectTransform rt = Node(parent, "Icon");
        TopLeft(rt, x, y, w, h);
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
    }

    private static Button MakeButton(Transform parent, string name, float x, float y, float w, float h, Color color)
    {
        RectTransform rt = Panel(parent, name, buttonSprite, color);
        TopLeft(rt, x, y, w, h);
        var button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = rt.GetComponent<Image>();
        return button;
    }

    private static RectTransform Overlay(Transform window, string name)
    {
        RectTransform rt = Panel(window, name, null, new Color(0, 0, 0, 0.65f));
        TopLeft(rt, 0, 0, 180, 80);
        return rt;
    }

    private static RectTransform Dialog(Transform overlay)
    {
        RectTransform box = Panel(overlay, "Box", panelSprite, Color.white);
        TopLeft(box, 45, 17, 90, 46);
        return box;
    }

    // ── 확인용 그림 저장 (Logs/CurrencyShop_*.png) ─────────────────
    private static void RenderPreview(Scene scene)
    {
        Transform canvasT = FindCanvas(scene);
        var canvas = canvasT.GetComponent<Canvas>();
        var scaler = canvasT.GetComponent<CanvasScaler>();
        var bg = canvasT.Find("Currency_BG").gameObject;
        var ui = bg.GetComponent<CurrencyShopUI>();
        bg.SetActive(true);

        var camGo = new GameObject("PreviewCamera");
        SceneManager.MoveGameObjectToScene(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.1f, 0.1f, 0.12f);
        cam.cullingMask = 1 << LayerMask.NameToLayer("UI");

        if (scaler != null) scaler.enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)canvasT;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(1920, 864);      // 요즘 휴대폰 비율(20:9)
        rect.localScale = Vector3.one;
        rect.position = new Vector3(100000, 100000, 0);
        cam.transform.position = rect.position + new Vector3(0, 0, -1000);
        cam.orthographicSize = 432;
        cam.farClipPlane = 5000;

        var target = new RenderTexture(1920, 864, 24);
        cam.targetTexture = target;
        for (int tab = 0; tab < ui.tabPages.Length; tab++)
        {
            for (int i = 0; i < ui.tabPages.Length; i++)
            {
                ui.tabPages[i].SetActive(i == tab);
                ui.tabImages[i].color = i == tab ? Gold : Color.white;
            }
            foreach (var text in canvasT.GetComponentsInChildren<TMP_Text>(false)) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            cam.Render();

            RenderTexture.active = target;
            var shot = new Texture2D(1920, 864, TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(0, 0, 1920, 864), 0, 0);
            shot.Apply();
            File.WriteAllBytes("Logs/CurrencyShop_" + tab + ".png", shot.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(shot);
        }
        RenderTexture.active = null;
        cam.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(target);
        UnityEngine.Object.DestroyImmediate(camGo);
    }
}
