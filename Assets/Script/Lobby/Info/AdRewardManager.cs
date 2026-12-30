using UnityEngine;
using UnityEngine.UI;
using BackEnd;
using System;
using System.Collections;
using TMPro;
using GoogleMobileAds.Api;

public class AdRewardManager : MonoBehaviour
{
    public static AdRewardManager Instance { get; private set; }

    public TMP_Text goldCountText; // "2/3"
    public TMP_Text jemCountText;  // "0/1"
    public Button goldAdButton;
    public Button jemAdButton;
    public GameObject resultPopupPrefab;
    public Transform popupParent;

    // 오늘 받은 횟수·하루 한도·지급량은 모두 서버 값 (AdReward 차트)
    private int goldCount { get { return ShopServer.AdGold; } }
    private int jemCount { get { return ShopServer.AdJem; } }
    private int GoldLimit { get { return ShopServer.AdLimit("ad_gold", 3); } }
    private int JemLimit { get { return ShopServer.AdLimit("ad_jem", 1); } }

    // 에디터와 개발용(Development Build) 앱에서는 구글의 "테스트 광고"를 쓴다.
    // 내 진짜 광고를 시험 삼아 반복해서 보면 AdMob 계정이 제한될 수 있기 때문.
    private const string TestRewardedId = "ca-app-pub-3940256099942544/5224354917";   // 구글 공식 테스트용
    private string adUnitIdGold = "ca-app-pub-2641468964282714/4743495482";
    private string adUnitIdJem = "ca-app-pub-2641468964282714/2376530054";

    private bool goldAdLoading = false;
    private bool jemAdLoading = false;

    private RewardedAd rewardedAdGold = null;
    private RewardedAd rewardedAdJem = null;

    private float adCooldownUntil = 0f;

    public bool Busy { get { return goldAdLoading || jemAdLoading; } }
    /// <summary>광고 상태가 바뀔 때 (결제창이 버튼을 다시 그림)</summary>
    public static event Action StateChanged;

    private void Awake()
    {
        if (Instance == null) { Instance = this; DontDestroyOnLoad(gameObject); }
        else { Destroy(gameObject); }
    }

    private void Start()
    {
        GameSettingsRuntime.Ensure();
        if (Debug.isDebugBuild) adUnitIdGold = adUnitIdJem = TestRewardedId;
        ShopServer.Changed += UpdateUI;
        StartCoroutine(LoadAdRewardData());
    }

    private void OnDestroy()
    {
        ShopServer.Changed -= UpdateUI;
    }

    public IEnumerator LoadAdRewardData()
    {
        bool done = false;
        ShopServer.Refresh(ok => done = true);
        yield return new WaitUntil(() => done);
        UpdateUI();
    }

    public void UpdateUI()
    {
        bool isAnyLoading = goldAdLoading || jemAdLoading;
        if (goldCountText != null) goldCountText.text = $"{Mathf.Max(0, GoldLimit - goldCount)}/{GoldLimit}";
        if (jemCountText != null) jemCountText.text = $"{Mathf.Max(0, JemLimit - jemCount)}/{JemLimit}";
        if (goldAdButton != null) goldAdButton.interactable = (goldCount < GoldLimit && !isAnyLoading && Time.time > adCooldownUntil);
        if (jemAdButton != null) jemAdButton.interactable = (jemCount < JemLimit && !isAnyLoading && Time.time > adCooldownUntil);
        if (StateChanged != null) StateChanged();
    }

    // 골드 광고 버튼
    public void OnClickGoldAdReward()
    {
        if (Time.time < adCooldownUntil)
        {
            ShowPopup("잠시 후 다시 시도해주세요.");
            return;
        }
        if (goldCount >= GoldLimit)
        {
            ShowPopup("오늘 받을 수 있는 골드 광고 보상을 모두 받았습니다.");
            return;
        }
        if (goldAdLoading || jemAdLoading)
        {
            ShowPopup("이미 광고를 진행 중입니다.");
            return;
        }
        goldAdLoading = true;
        UpdateUI();
        ShowPopup("광고를 불러오는 중입니다...");
        LoadAndShowGoldRewardAd();
    }

    // 잼 광고 버튼
    public void OnClickJemAdReward()
    {
        if (Time.time < adCooldownUntil)
        {
            ShowPopup("잠시 후 다시 시도해주세요.");
            return;
        }
        if (jemCount >= JemLimit)
        {
            ShowPopup("오늘 받을 수 있는 잼 광고 보상을 모두 받았습니다.");
            return;
        }
        if (goldAdLoading || jemAdLoading)
        {
            ShowPopup("이미 광고를 진행 중입니다.");
            return;
        }
        jemAdLoading = true;
        UpdateUI();
        ShowPopup("광고를 불러오는 중입니다...");
        LoadAndShowJemRewardAd();
    }

    // 최신 방식: 골드 보상형 광고 로딩 & 재생
    private void LoadAndShowGoldRewardAd()
    {
        if (rewardedAdGold != null) rewardedAdGold = null;
        AdRequest request = new AdRequest();

        RewardedAd.Load(adUnitIdGold, request, (RewardedAd ad, LoadAdError error) =>
        {
            if (error != null || ad == null)
            {
                goldAdLoading = false;
                adCooldownUntil = Time.time + 5f; // 쿨타임 7초
                UpdateUI();
                ShowPopup("광고 로딩 실패: 잠시 후 다시 시도해주세요.");
                Debug.LogWarning("광고 로딩 실패(골드): " + (error != null ? error.GetMessage() : "Unknown error"));
                return;
            }
            rewardedAdGold = ad;

            rewardedAdGold.OnAdFullScreenContentClosed += () =>
            {
                goldAdLoading = false;
                UpdateUI();
                rewardedAdGold = null;
            };
            rewardedAdGold.OnAdFullScreenContentFailed += (AdError adError) =>
            {
                goldAdLoading = false;
                adCooldownUntil = Time.time + 7f;
                UpdateUI();
                ShowPopup("광고 재생 실패: 잠시 후 다시 시도해주세요.");
                rewardedAdGold = null;
            };

            rewardedAdGold.Show(
                (Reward reward) =>
                {
                    OnGoldAdWatched();
                }
            );
        });
    }

    private void LoadAndShowJemRewardAd()
    {
        if (rewardedAdJem != null) rewardedAdJem = null;
        AdRequest request = new AdRequest();

        RewardedAd.Load(adUnitIdJem, request, (RewardedAd ad, LoadAdError error) =>
        {
            if (error != null || ad == null)
            {
                jemAdLoading = false;
                adCooldownUntil = Time.time + 7f;
                UpdateUI();
                ShowPopup("광고 로딩 실패: 잠시 후 다시 시도해주세요.");
                Debug.LogWarning("광고 로딩 실패(잼): " + (error != null ? error.GetMessage() : "Unknown error"));
                return;
            }
            rewardedAdJem = ad;

            rewardedAdJem.OnAdFullScreenContentClosed += () =>
            {
                jemAdLoading = false;
                UpdateUI();
                rewardedAdJem = null;
            };
            rewardedAdJem.OnAdFullScreenContentFailed += (AdError adError) =>
            {
                jemAdLoading = false;
                adCooldownUntil = Time.time + 7f;
                UpdateUI();
                ShowPopup("광고 재생 실패: 잠시 후 다시 시도해주세요.");
                rewardedAdJem = null;
            };

            rewardedAdJem.Show(
                (Reward reward) =>
                {
                    OnJemAdWatched();
                }
            );
        });
    }

    // AdMob 광고 시청 완료 후 호출됨(골드)
    public void OnGoldAdWatched()
    {
        GameSettingsRuntime.RunOnMainThread(() => ClaimAd("ad_gold", "골드"));
    }

    public void OnJemAdWatched()
    {
        GameSettingsRuntime.RunOnMainThread(() => ClaimAd("ad_jem", "젬"));
    }

    private void ClaimAd(string itemId, string label)
    {
        if (itemId == "ad_gold") goldAdLoading = false; else jemAdLoading = false;

        var param = new Param();
        param.Add("itemId", itemId);
        ShopServer.Call("adReward", param, json =>
        {
            UpdateUI();
            ShowPopup($"{json["added"]} {label}가 지급되었습니다!");
        }, error =>
        {
            UpdateUI();
            ShowPopup(error == "daily limit" ? "오늘 받을 수 있는 광고 보상을 모두 받았습니다." : "보상을 지급하지 못했어요. 잠시 후 다시 시도해주세요.");
        });
    }

    private void ShowPopup(string message)
    {
        if (CurrencyShopUI.Notify(message)) return;
        if (resultPopupPrefab != null && popupParent != null)
        {
            GameObject go = Instantiate(resultPopupPrefab, popupParent);
            ResultPopup popup = go.GetComponent<ResultPopup>();
            if (popup != null)
                popup.SetMessage(message);
        }
    }
}
