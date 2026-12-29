using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// LobbyProfileUI : 로비 왼쪽 위 프로필 (UPpanel > PROFILEBG)
//   - 프로필 아이콘 + 테두리, 닉네임, 레벨, 경험치(EXP) 막대를 보여 준다.
//   - 프로필을 누르면 상세 정보 창(ProfileDetailPanel)을 연다.
//
//  닉네임 / 레벨 숫자는 원래처럼 UserInfoManager 가 서버에서 받아서
//  "NicknameText" / "LevelText" 라는 이름의 글자에 직접 써 넣습니다. (이름을 바꾸면 안 됩니다!)
//  이 스크립트는 LevelText 에 써진 숫자를 읽어서 경험치 막대만 다시 그립니다.
//
//  경험치(EXP)는 아직 서버에 저장하는 칸이 없어서 0 으로 보입니다.
//  나중에 경험치 저장 기능을 만들면 SetExp(현재경험치) 만 불러 주면 됩니다.
// ─────────────────────────────────────────────────────────────────────────────
public class LobbyProfileUI : MonoBehaviour
{
    [Header("프로필 표시 UI")]
    [SerializeField] private Image profileIconImage;     // 프로필 아이콘
    [SerializeField] private Image profileFrameImage;    // 프로필 테두리
    [SerializeField] private TMP_Text nicknameText;      // 닉네임 (오브젝트 이름: NicknameText)
    [SerializeField] private TMP_Text levelText;         // 레벨 숫자 (오브젝트 이름: LevelText)
    [SerializeField] private Image expFillImage;         // 경험치 막대 (Image Type = Filled)
    [SerializeField] private TMP_Text expText;           // "0 / 100"

    [Header("클릭하면 열릴 상세 정보 창")]
    [SerializeField] private Button profileButton;
    [SerializeField] private ProfileDetailPanel detailPanel;

    [Header("기본 프로필 그림 (나중에 프로필 꾸미기에서 바꿀 수 있게 따로 둠)")]
    [SerializeField] private Sprite defaultIcon;
    [SerializeField] private Sprite defaultFrame;

    [Header("장착한 아이콘을 찾을 캐릭터 목록")]
    [SerializeField] private CharacterCatalog heroCatalog;

    [Header("레벨업 필요 경험치 (콘텐츠 기획서 기준)")]
    [SerializeField] private int baseRequiredExp = 100;      // 1레벨 → 2레벨에 필요한 경험치
    [SerializeField] private float growthLv1To10 = 0.05f;    // 1~10레벨 구간 : 레벨마다 +5%
    [SerializeField] private float growthLv11To20 = 0.10f;   // 11~20레벨 구간 : 레벨마다 +10%
    [SerializeField] private float growthLv21Plus = 0.20f;   // 21레벨 이상 : 레벨마다 +20%

    public int Level { get; private set; } = 1;
    public int CurrentExp { get; private set; } = 0;
    public int RequiredExp => GetRequiredExp(Level);
    public string Nickname => nicknameText != null ? nicknameText.text : string.Empty;
    public Sprite IconSprite => profileIconImage != null && profileIconImage.sprite != null ? profileIconImage.sprite : defaultIcon;
    public Sprite FrameSprite => profileFrameImage != null && profileFrameImage.sprite != null ? profileFrameImage.sprite : defaultFrame;

    private string lastLevelString;

    private void Awake()
    {
        if (profileButton != null) profileButton.onClick.AddListener(OnClickProfile);
        if (defaultIcon == null && profileIconImage != null) defaultIcon = profileIconImage.sprite;
        SetProfileSprites(IconSprite, FrameSprite);
        RefreshExpUI();
        ShopServer.Changed += ApplyEquippedIcon;
        ApplyEquippedIcon();
    }

    private void OnDestroy()
    {
        ShopServer.Changed -= ApplyEquippedIcon;
    }

    // 커스터마이즈에서 장착한 아이콘을 보여 준다
    private void ApplyEquippedIcon()
    {
        Sprite icon = heroCatalog != null ? heroCatalog.GetIcon(ShopServer.ProfileIcon) : null;
        SetProfileSprites(icon != null ? icon : defaultIcon, null);
    }

    // UserInfoManager 가 LevelText 에 숫자를 써 넣으면 그 숫자를 읽어서 경험치 막대를 다시 그린다
    private void Update()
    {
        if (levelText == null || levelText.text == lastLevelString) return;
        lastLevelString = levelText.text;

        if (int.TryParse(lastLevelString.Trim(), out int level) && level > 0)
        {
            Level = level;
            RefreshExpUI();
        }
    }

    // 나중에 경험치 저장 기능이 생기면 이 함수로 현재 경험치를 넣어 주세요
    public void SetExp(int currentExp)
    {
        CurrentExp = Mathf.Max(0, currentExp);
        RefreshExpUI();
    }

    // 프로필 아이콘 / 테두리 바꾸기 (프로필 꾸미기 기능용)
    public void SetProfileSprites(Sprite icon, Sprite frame)
    {
        if (profileIconImage != null && icon != null) profileIconImage.sprite = icon;
        if (profileFrameImage != null && frame != null) profileFrameImage.sprite = frame;
    }

    // level 레벨에서 다음 레벨까지 필요한 경험치
    public int GetRequiredExp(int level)
    {
        float exp = baseRequiredExp;
        for (int lv = 1; lv < level; lv++)
        {
            float growth = lv < 10 ? growthLv1To10 : (lv < 20 ? growthLv11To20 : growthLv21Plus);
            exp *= 1f + growth;
        }
        return Mathf.CeilToInt(exp);
    }

    private void RefreshExpUI()
    {
        int need = RequiredExp;
        float ratio = need > 0 ? Mathf.Clamp01((float)CurrentExp / need) : 0f;
        if (expFillImage != null) expFillImage.fillAmount = ratio;
        if (expText != null) expText.text = $"{CurrentExp} / {need}";
    }

    // 프로필을 누르면 상세 정보 창 열기
    public void OnClickProfile()
    {
        if (detailPanel != null) detailPanel.Open(this);
        else Debug.LogWarning("[LobbyProfileUI] 상세 정보 창(ProfileDetailPanel)이 연결되지 않았습니다.");
    }
}
