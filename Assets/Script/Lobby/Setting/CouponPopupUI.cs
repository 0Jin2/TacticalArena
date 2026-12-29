using System;
using BackEnd;
using LitJson;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// CouponPopupUI : 설정 > 계정 탭의 [쿠폰 입력] 버튼을 누르면 열리는 쿠폰 입력 창
//
//   1) 쿠폰 번호를 입력하고 [사용] → 뒤끝 콘솔에 등록한 쿠폰인지 확인 (서버 펑션 Shop 의 coupon)
//   2) 성공하면 쿠폰에 붙은 아이템을 바로 지급한다.
//        아이템 차트의 itemName(없으면 itemID) 칸 값으로 무엇을 줄지 정한다.
//          "골드" / "gold"  → 골드 지급 (서버가 지급)
//          "젬" / "jem" / "gem" → 젬 지급 (서버가 지급)
//        개수는 쿠폰의 itemCount 값
//   3) 실패하면 이유를 안내 문구로 보여 준다. (잘못된 번호 / 이미 사용 / 기간 만료 → 뒤끝은 모두 404 로 알려 줌)
//
//  배치: SettingPopup_BG > CouponPopup_BG (처음엔 꺼져 있음). 설정 팝업이 GetComponentInChildren 으로 찾는다.
// ─────────────────────────────────────────────────────────────────────────────

public class CouponPopupUI : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TMP_InputField couponInput;   // 쿠폰 번호 입력칸
    [SerializeField] private TMP_Text messageText;         // 안내 문구 (결과·오류)
    [SerializeField] private Button useButton;             // [사용]
    [SerializeField] private Button cancelButton;          // [닫기]

    [Header("문구")]
    [SerializeField] private string guideMessage = "쿠폰 번호를 입력해 주세요.";
    [SerializeField] private string checkingMessage = "쿠폰을 확인하는 중이에요...";
    [SerializeField] private string invalidMessage = "사용할 수 없는 쿠폰이에요.\n(번호 오류 / 이미 사용 / 기간 만료)";
    [SerializeField] private Color normalColor = new Color(0.086f, 0.106f, 0.161f, 1f);   // 안내 (진한 남색)
    [SerializeField] private Color errorColor = new Color(0.85f, 0.2f, 0.2f, 1f);         // 오류 (빨강)
    [SerializeField] private Color successColor = new Color(0.1f, 0.55f, 0.25f, 1f);      // 성공 (초록)

    private bool initialized;
    private bool busy;

    private void Awake()
    {
        Init();
    }

    private void Init()
    {
        if (initialized) return;
        initialized = true;
        if (useButton != null) useButton.onClick.AddListener(OnClickUse);
        if (cancelButton != null) cancelButton.onClick.AddListener(Close);
        if (couponInput != null)
        {
            couponInput.lineType = TMP_InputField.LineType.SingleLine;
            couponInput.characterLimit = 40;
        }
    }

    /// <summary>쿠폰 창 열기</summary>
    public void Open()
    {
        gameObject.SetActive(true);
        Init();
        busy = false;
        if (useButton != null) useButton.interactable = true;
        if (couponInput != null) couponInput.text = "";
        SetMessage(guideMessage, normalColor);
    }

    public void Close()
    {
        if (couponInput != null) couponInput.DeactivateInputField();
        gameObject.SetActive(false);
    }

    private void SetMessage(string text, Color color)
    {
        if (messageText == null) return;
        messageText.text = text;
        messageText.color = color;
    }

    private void OnClickUse()
    {
        if (busy) return;

        string code = couponInput != null && couponInput.text != null ? couponInput.text.Trim() : "";
        if (code.Length == 0)
        {
            SetMessage(guideMessage, errorColor);
            return;
        }

        bool loggedIn;
        try { loggedIn = Backend.IsInitialized && !string.IsNullOrEmpty(Backend.UserInDate); }
        catch (Exception) { loggedIn = false; }
        if (!loggedIn)
        {
            SetMessage("로그인 후 쿠폰을 사용할 수 있어요.", errorColor);
            return;
        }

        busy = true;
        if (useButton != null) useButton.interactable = false;
        SetMessage(checkingMessage, normalColor);

        var param = new Param();
        param.Add("code", code);
        ShopServer.Call("coupon", param, OnCouponOk, OnCouponFail);
    }

    private void OnCouponOk(JsonData json)
    {
        busy = false;
        if (this == null) return;   // 응답이 오기 전에 씬이 바뀐 경우
        if (useButton != null) useButton.interactable = true;
        if (couponInput != null) couponInput.text = "";
        string rewards = MailService.Summary(json);
        SetMessage(string.IsNullOrEmpty(rewards) ? "쿠폰을 사용했어요!" : "쿠폰을 사용했어요!\n" + rewards, successColor);
    }

    private void OnCouponFail(string error)
    {
        busy = false;
        if (this == null) return;
        if (useButton != null) useButton.interactable = true;
        SetMessage(error == "invalid coupon" ? invalidMessage : "쿠폰을 확인하지 못했어요. 잠시 후 다시 시도해 주세요.", errorColor);
    }
}
