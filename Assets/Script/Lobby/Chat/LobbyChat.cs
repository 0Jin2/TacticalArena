using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// LobbyChat : 로비 하단 중앙 채팅 (뒤끝챗 SDK 1.3.0)
//
//  화면
//   - 접힌 상태 : 최근 메시지 1~2줄만 보이는 얇은 바. 누르면 펼쳐진다.
//   - 펼친 상태 : 메시지 목록 + 입력창 + 전송 버튼 + 닫기 버튼
//   - 내 메시지는 노란색, 다른 유저는 흰색, 공지·안내는 하늘색
//   - 유저 메시지 한 줄 = [프로필] 닉네임 [신고] + 메시지 (LobbyChatRow). 내 메시지에는 [신고]가 없다.
//   - [신고]를 누르면 채팅 신고 창(PlayerReportPopup, 채팅 관련 사유만)이 열린다. → 뒤끝 1:1 문의(신고)로 접수
//   - 다른 유저의 프로필 그림을 누르면 그 유저의 프로필 창(UserProfilePopup)이 열린다. (친구 추가 / 차단 / 신고)
//   - 메시지 줄은 최대 maxMessages 개만 유지하고, 지운 줄은 다시 사용한다. (풀링)
//   - 모바일 키보드가 올라오면 채팅창을 키보드 높이만큼 위로 올린다.
//
//  연결
//   - 로비에 들어오면(이 오브젝트가 켜지면) 채팅 서버에 연결하고, 로비를 떠나면 연결을 끊는다.
//   - 뒤끝 로그인 + 닉네임이 있어야 연결된다. (닉네임이 없으면 안내 문구만 보여 준다)
//   - Chat UUID 는 Assets/BACKND/Resources/BackndChatSettings 에 이미 들어 있다.
//   - 끊겼을 때 다시 연결하는 것은 SDK 가 알아서 한다.
//
//  채널
//   - 뒤끝 콘솔 > 채팅 > 채널에서 일반 채널 그룹을 만들어 두면 연결할 때 자동으로 입장한다. (FALLBACK 채널)
//   - 자동 입장이 안 되는 설정이라면 아래 openChannelGroup / openChannelName 에 채널 이름을 넣어 두면
//     연결 후 joinWaitSeconds 초 뒤에 직접 입장을 요청한다.
//
//  차단 (뒤끝챗 차단 목록 = 서버에 저장)
//   - Block / Unblock 으로 차단·해제를 요청하고, 결과는 BlockChanged 로 알려 준다.
//   - 차단한 유저의 메시지는 채팅창에 보이지 않는다. (차단하는 순간 이미 보이던 줄도 지운다)
//   - 설정 > 차단 목록(BlockListPopup)은 GetBlockedNames 로 목록을 받아 보여 주고, 거기서 해제할 수 있다.
//
//  배치: 로비 Canvas 아래 LobbyChat 오브젝트 (중첩 캔버스 포함)
// ─────────────────────────────────────────────────────────────────────────────

public class LobbyChat : MonoBehaviour, BackndChat.IChatClientListener
{
    [Header("접힌 상태 (최근 메시지 미리보기 바)")]
    [SerializeField] private Button collapsedBar;          // 누르면 채팅창이 펼쳐진다
    [SerializeField] private TMP_Text previewText;         // 최근 메시지 미리보기

    [Header("펼친 상태 (채팅창)")]
    [SerializeField] private GameObject expandedPanel;     // 채팅창 전체
    [SerializeField] private Button closeButton;           // 채팅창 접기
    [SerializeField] private ScrollRect scrollRect;        // 메시지 목록 스크롤
    [SerializeField] private RectTransform messageContent; // 메시지 줄이 쌓이는 곳
    [SerializeField] private TMP_Text messageTemplate;     // 공지·안내 한 줄 원본 (꺼 둔 상태로 둔다)
    [SerializeField] private LobbyChatRow rowTemplate;     // 유저 메시지 한 줄 원본 (프로필 + 닉네임 + [신고] + 메시지, 꺼 둔 상태)
    [SerializeField] private TMP_InputField inputField;    // 입력창
    [SerializeField] private Button sendButton;            // 전송 버튼

    [Header("키보드가 올라오면 위로 올릴 대상 (비우면 이 오브젝트)")]
    [SerializeField] private RectTransform liftTarget;

    [Header("설정")]
    [SerializeField] private int maxMessages = 50;         // 화면에 남겨 둘 메시지 수
    [SerializeField] private int previewLineCount = 2;     // 접힌 바에 보여 줄 줄 수
    [SerializeField] private int maxInputLength = 100;     // 한 번에 보낼 수 있는 글자 수
    [SerializeField] private Color myMessageColor = new Color(1f, 0.85f, 0.2f);   // 내 메시지 (노랑)
    [SerializeField] private Color otherMessageColor = Color.white;               // 다른 유저 메시지
    [SerializeField] private Color noticeColor = new Color(0.55f, 0.8f, 1f);      // 공지·안내

    [Header("채널 (비우면 콘솔에서 자동 입장하는 채널 사용)")]
    [SerializeField] private string openChannelGroup = "";
    [SerializeField] private string openChannelName = "";
    [SerializeField] private float joinWaitSeconds = 3f;

    [Header("문구")]
    [SerializeField] private string emptyPreviewText = "눌러서 채팅하기";
    [SerializeField] private string connectingText = "채팅 서버에 연결 중...";

    // 메시지 한 줄
    private class ChatLine
    {
        public ulong Index;
        public string Tag;
        public TMP_Text Text;        // 공지·안내 줄
        public LobbyChatRow Row;     // 유저 메시지 줄
        public string Preview;       // 접힌 바에 보여 줄 글자
        public Color Color;
        public string Gamer;         // 보낸 유저 닉네임 (유저 메시지만)
    }

    // 다른 스크립트(파티 등)가 로비 채팅에 [안내] 줄을 띄울 때 쓰는 현재 채팅창
    private static LobbyChat current;

    /// <summary>로비 채팅에 [안내] 한 줄 추가 (로비 채팅이 없으면 아무 일도 안 함)</summary>
    public static void PostNotice(string text)
    {
        if (current != null && !string.IsNullOrEmpty(text)) current.AddNotice(text);
    }

    private readonly List<ChatLine> lines = new List<ChatLine>();
    private readonly Stack<TMP_Text> pool = new Stack<TMP_Text>();
    private readonly Stack<LobbyChatRow> rowPool = new Stack<LobbyChatRow>();

    private BackndChat.ChatClient chatClient;
    private string myNickname;
    private bool disposed;

    private bool hasChannel;
    private string channelGroup;
    private string channelName;
    private ulong channelNumber;
    private float connectStartTime;
    private bool joinRequested;

    // 차단 목록 (뒤끝챗 서버 목록과 같게 유지)
    private readonly HashSet<string> blocked = new HashSet<string>();
    private string pendingBlockName;     // 결과를 기다리는 차단 요청
    private string pendingUnblockName;   // 결과를 기다리는 차단 해제 요청

    /// <summary>차단 / 차단 해제 결과 (닉네임, 성공 여부, 안내 문구)</summary>
    public static event Action<string, bool, string> BlockChanged;

    private Canvas rootCanvas;
    private Vector2 liftBasePosition;
    private bool scrollToBottomPending;
    private string statusText;

    // ── 시작 / 종료 ─────────────────────────────────────────────────────────

    private void Awake()
    {
        current = this;
        if (liftTarget == null) liftTarget = transform as RectTransform;
        if (liftTarget != null) liftBasePosition = liftTarget.anchoredPosition;

        var parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas != null) rootCanvas = parentCanvas.rootCanvas;

        if (messageTemplate != null) messageTemplate.gameObject.SetActive(false);
        if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);

        if (collapsedBar != null) collapsedBar.onClick.AddListener(() => SetExpanded(true));
        if (closeButton != null) closeButton.onClick.AddListener(() => SetExpanded(false));
        if (sendButton != null) sendButton.onClick.AddListener(SendInputMessage);

        if (inputField != null)
        {
            inputField.characterLimit = maxInputLength;
            inputField.lineType = TMP_InputField.LineType.SingleLine;
            inputField.shouldHideMobileInput = true;           // 키보드 위의 별도 입력칸 없이 이 입력창에 바로 입력
            inputField.onSubmit.AddListener(_ => SendInputMessage());   // 엔터 / 키보드 완료 버튼
        }

        statusText = connectingText;
        SetExpanded(false);
        RefreshPreview();
    }

    private void Start()
    {
        Connect();
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
        DisposeClient();
    }

    private void OnApplicationQuit()
    {
        DisposeClient();
    }

    private void Connect()
    {
        myNickname = GetMyNickname();
        if (string.IsNullOrEmpty(myNickname))
        {
            statusText = "닉네임을 정한 뒤 채팅을 이용할 수 있어요.";
            RefreshPreview();
            return;
        }

        try
        {
            chatClient = new BackndChat.ChatClient(this, new BackndChat.ChatClientArguments
            {
                Avatar = "default",
            });
            connectStartTime = Time.unscaledTime;
        }
        catch (Exception e)
        {
            Debug.LogError($"[LobbyChat] 채팅 서버 연결 실패: {e}");
            chatClient = null;
            statusText = "채팅 서버에 연결하지 못했어요.";
            RefreshPreview();
        }
    }

    private void DisposeClient()
    {
        if (disposed) return;
        disposed = true;

        try
        {
            chatClient?.Dispose();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[LobbyChat] 채팅 연결 종료 중 오류: {e.Message}");
        }
        chatClient = null;
    }

    private static string GetMyNickname()
    {
        string nickname = null;
        try
        {
            if (BackEnd.Backend.IsInitialized) nickname = BackEnd.Backend.UserNickName;
        }
        catch (Exception)
        {
            nickname = null;
        }

        if (string.IsNullOrEmpty(nickname)) nickname = GPGS_BACKEND.MyNickname;
        return nickname;
    }

    // ── 매 프레임 ───────────────────────────────────────────────────────────

    private void Update()
    {
        if (chatClient != null)
        {
            try
            {
                chatClient.Update();   // 받은 메시지를 여기서 처리한다 (아래 On... 함수들이 불린다)
            }
            catch (Exception e)
            {
                Debug.LogError($"[LobbyChat] 채팅 처리 오류: {e}");
            }
        }

        TryJoinOpenChannel();
        UpdateKeyboardLift();
    }

    private void LateUpdate()
    {
        if (!scrollToBottomPending) return;
        scrollToBottomPending = false;

        if (scrollRect == null || expandedPanel == null || !expandedPanel.activeInHierarchy) return;
        Canvas.ForceUpdateCanvases();
        scrollRect.verticalNormalizedPosition = 0f;
    }

    // 콘솔 자동 입장이 없을 때만: 인스펙터에 적은 채널로 직접 입장 요청
    private void TryJoinOpenChannel()
    {
        if (chatClient == null || hasChannel || joinRequested) return;
        if (string.IsNullOrEmpty(openChannelGroup) || string.IsNullOrEmpty(openChannelName)) return;
        if (Time.unscaledTime - connectStartTime < joinWaitSeconds) return;   // 연결 직후 요청은 무시되므로 잠시 기다린다

        joinRequested = true;
        chatClient.SendJoinOpenChannel(openChannelGroup, openChannelName);
    }

    // 모바일 키보드가 올라오면 채팅창을 키보드 높이만큼 올린다
    private void UpdateKeyboardLift()
    {
        if (liftTarget == null) return;

        float lift = 0f;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (inputField != null && inputField.isFocused && TouchScreenKeyboard.visible)
        {
            float keyboardHeight = TouchScreenKeyboard.area.height;          // 화면 픽셀 단위
            float scale = rootCanvas != null ? rootCanvas.scaleFactor : 1f;  // 캔버스 단위로 바꾸기
            if (keyboardHeight > 0f && scale > 0f) lift = keyboardHeight / scale;
        }
#endif
        Vector2 target = new Vector2(liftBasePosition.x, liftBasePosition.y + lift);
        if (liftTarget.anchoredPosition != target) liftTarget.anchoredPosition = target;
    }

    // ── 화면 조작 ───────────────────────────────────────────────────────────

    private void SetExpanded(bool expanded)
    {
        if (expandedPanel != null) expandedPanel.SetActive(expanded);
        if (collapsedBar != null) collapsedBar.gameObject.SetActive(!expanded);

        if (expanded)
        {
            scrollToBottomPending = true;
        }
        else if (inputField != null)
        {
            inputField.DeactivateInputField();
        }
    }

    private void SendInputMessage()
    {
        if (inputField == null) return;

        string text = inputField.text != null ? inputField.text.Trim() : "";
        if (text.Length == 0) return;

        if (chatClient == null)
        {
            AddNotice(string.IsNullOrEmpty(myNickname) ? "닉네임을 정한 뒤 채팅을 이용할 수 있어요." : "채팅 서버에 연결되어 있지 않아요.");
            return;
        }

        if (!hasChannel)
        {
            AddNotice("채팅 채널에 입장하는 중이에요. 잠시 후 다시 시도해 주세요.");
            return;
        }

        // 내 메시지도 서버를 거쳐 OnChatMessage 로 돌아온다. (그때 화면에 표시)
        chatClient.SendChatMessage(channelGroup, channelName, channelNumber, text);
        inputField.text = "";

        // PC 에서는 이어서 입력할 수 있게 입력창을 다시 선택한다. (모바일은 키보드가 닫히는 것이 자연스러움)
        if (!TouchScreenKeyboard.isSupported) inputField.ActivateInputField();
    }

    // ── 메시지 줄 관리 ──────────────────────────────────────────────────────

    private void AddChatMessage(BackndChat.MessageInfo message)
    {
        // 공지(운영자 메시지)이거나 줄 견본이 없으면 예전처럼 글자 한 줄
        if (rowTemplate == null || messageContent == null || message.MessageType == BackndChat.MESSAGE_TYPE.SYSTEM_MESSAGE)
        {
            AddLine(FormatMessage(message), ColorOf(message), message.Index, message.Tag);
            return;
        }

        // 차단한 유저의 메시지는 보여 주지 않는다
        if (!string.IsNullOrEmpty(message.GamerName) && blocked.Contains(message.GamerName)) return;

        bool followBottom = scrollRect == null || scrollRect.verticalNormalizedPosition <= 0.01f;

        LobbyChatRow row = rowPool.Count > 0 ? rowPool.Pop() : Instantiate(rowTemplate, messageContent);
        row.transform.SetAsLastSibling();
        bool mine = message.GamerName == myNickname;
        BackndChat.MessageInfo captured = message;
        row.Set(Escape(message.GamerName), Escape(message.Message), ColorOf(message), !mine,
                () => ReportMessage(captured, row),
                mine ? (Action)null : () => OpenProfile(captured, row));
        row.gameObject.SetActive(true);

        Color color = ColorOf(message);
        lines.Add(new ChatLine { Index = message.Index, Tag = message.Tag, Row = row, Preview = FormatMessage(message), Color = color, Gamer = message.GamerName });

        while (lines.Count > Mathf.Max(1, maxMessages)) RemoveLineAt(0);

        RefreshPreview();
        if (followBottom) scrollToBottomPending = true;
    }

    // 채팅 줄의 [신고] → 채팅 신고 창 (채팅 관련 사유만)
    private void ReportMessage(BackndChat.MessageInfo message, LobbyChatRow row)
    {
        if (message == null) return;
        if (!PlayerReportPopup.OpenChat(MakeChatTarget(message, row))) AddNotice("신고 창을 열지 못했어요.");
    }

    // 채팅 줄의 프로필 그림 → 그 유저의 프로필 창 (친구 추가 / 차단 / 신고)
    private void OpenProfile(BackndChat.MessageInfo message, LobbyChatRow row)
    {
        if (message == null || string.IsNullOrEmpty(message.GamerName)) return;
        Sprite icon = row != null ? row.ProfileSprite : null;
        Sprite frame = row != null ? row.FrameSprite : null;
        if (!UserProfilePopup.Open(message.GamerName, icon, frame, MakeChatTarget(message, row)))
            AddNotice("프로필 창을 열지 못했어요.");
    }

    private static PlayerReportPopup.ChatTarget MakeChatTarget(BackndChat.MessageInfo message, LobbyChatRow row)
    {
        return new PlayerReportPopup.ChatTarget
        {
            Nickname = message.GamerName,
            Message = message.Message,
            Time = message.Time,
            Channel = message.ChannelGroup + "/" + message.ChannelName + "/" + message.ChannelNumber,
            Index = message.Index,
            Tag = message.Tag,
            Icon = row != null ? row.ProfileSprite : null,
        };
    }

    // ── 차단 ────────────────────────────────────────────────────────────────

    /// <summary>차단한 유저 닉네임 목록 (복사본). 채팅 서버에 연결되지 않았으면 null</summary>
    public static List<string> GetBlockedNames()
    {
        if (current == null || current.chatClient == null) return null;
        return new List<string>(current.blocked);
    }

    /// <summary>이 유저를 차단했는가</summary>
    public static bool IsBlocked(string gamerName)
    {
        return current != null && !string.IsNullOrEmpty(gamerName) && current.blocked.Contains(gamerName);
    }

    /// <summary>차단 요청 (채팅 서버에 연결되어 있지 않으면 false). 결과는 BlockChanged 로 온다.</summary>
    public static bool Block(string gamerName)
    {
        if (current == null || current.chatClient == null || string.IsNullOrEmpty(gamerName)) return false;
        current.pendingBlockName = gamerName;
        current.chatClient.SendAddBlockGamer(gamerName);
        return true;
    }

    /// <summary>차단 해제 요청 (채팅 서버에 연결되어 있지 않으면 false). 결과는 BlockChanged 로 온다.</summary>
    public static bool Unblock(string gamerName)
    {
        if (current == null || current.chatClient == null || string.IsNullOrEmpty(gamerName)) return false;
        current.pendingUnblockName = gamerName;
        current.chatClient.SendRemoveBlockGamer(gamerName);
        return true;
    }

    // 서버의 차단 목록을 그대로 가져온다
    private void SyncBlockList()
    {
        if (chatClient == null) return;
        try
        {
            List<string> list = chatClient.GetBlockGamers();
            if (list == null) return;
            blocked.Clear();
            foreach (string name in list)
                if (!string.IsNullOrEmpty(name)) blocked.Add(name);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[LobbyChat] 차단 목록을 읽지 못했어요: {e.Message}");
        }
    }

    // 차단한 유저의 줄을 채팅창에서 지운다
    private void RemoveLinesOf(string gamerName)
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].Gamer == gamerName) RemoveLineAt(i);
        }
        RefreshPreview();
    }

    private void FinishBlock(string gamerName, bool nowBlocked, bool ok, string message)
    {
        if (string.IsNullOrEmpty(gamerName)) return;
        if (ok)
        {
            if (nowBlocked)
            {
                blocked.Add(gamerName);
                RemoveLinesOf(gamerName);
            }
            else
            {
                blocked.Remove(gamerName);
            }
        }
        if (BlockChanged != null) BlockChanged(gamerName, ok, message);
    }

    private void AddNotice(string text)
    {
        AddLine("[안내] " + Escape(text), noticeColor, 0, null);
    }

    private void AddLine(string text, Color color, ulong index, string tag)
    {
        if (messageTemplate == null || messageContent == null) return;

        // 맨 아래를 보고 있었을 때만 새 메시지에 맞춰 내려 준다. (위로 올려 읽는 중이면 그대로)
        bool followBottom = scrollRect == null || scrollRect.verticalNormalizedPosition <= 0.01f;

        TMP_Text item = pool.Count > 0 ? pool.Pop() : Instantiate(messageTemplate, messageContent);
        item.transform.SetAsLastSibling();
        item.text = text;
        item.color = color;
        item.gameObject.SetActive(true);

        lines.Add(new ChatLine { Index = index, Tag = tag, Text = item, Preview = text, Color = color });

        while (lines.Count > Mathf.Max(1, maxMessages)) RemoveLineAt(0);

        RefreshPreview();
        if (followBottom) scrollToBottomPending = true;
    }

    private void RemoveLineAt(int i)
    {
        ChatLine line = lines[i];
        lines.RemoveAt(i);

        if (line.Text != null)
        {
            line.Text.gameObject.SetActive(false);
            pool.Push(line.Text);
        }
        if (line.Row != null)
        {
            line.Row.gameObject.SetActive(false);
            rowPool.Push(line.Row);
        }
    }

    private void ClearLines()
    {
        for (int i = lines.Count - 1; i >= 0; i--) RemoveLineAt(i);
    }

    private int FindLine(ulong index, string tag)
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].Index == index && lines[i].Tag == tag) return i;
        }
        return -1;
    }

    private void RefreshPreview()
    {
        if (previewText == null) return;

        if (lines.Count == 0)
        {
            previewText.text = hasChannel ? emptyPreviewText : statusText;
            return;
        }

        int count = Mathf.Clamp(previewLineCount, 1, lines.Count);
        var builder = new System.Text.StringBuilder();
        for (int i = lines.Count - count; i < lines.Count; i++)
        {
            if (builder.Length > 0) builder.Append('\n');
            builder.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(lines[i].Color)).Append('>');
            builder.Append(lines[i].Preview);
            builder.Append("</color>");
        }
        previewText.text = builder.ToString();
    }

    private string FormatMessage(BackndChat.MessageInfo message)
    {
        if (message.MessageType == BackndChat.MESSAGE_TYPE.SYSTEM_MESSAGE)
            return "[공지] " + Escape(message.Message);

        return "<b>" + Escape(message.GamerName) + "</b> : " + Escape(message.Message);
    }

    private Color ColorOf(BackndChat.MessageInfo message)
    {
        if (message.MessageType == BackndChat.MESSAGE_TYPE.SYSTEM_MESSAGE) return noticeColor;
        return message.GamerName == myNickname ? myMessageColor : otherMessageColor;
    }

    // 유저가 입력한 <b>, <color> 같은 글자가 서식으로 바뀌지 않게 막는다.
    private static string Escape(string text)
    {
        return string.IsNullOrEmpty(text) ? "" : text.Replace("<", "<​");
    }

    private bool IsCurrentChannel(string group, string name, ulong number)
    {
        return hasChannel && group == channelGroup && name == channelName && number == channelNumber;
    }

    // ── 뒤끝챗 콜백 (chatClient.Update() 안에서 불린다) ──────────────────────

    public void OnJoinChannel(BackndChat.ChannelInfo channelInfo)
    {
        if (channelInfo == null || hasChannel) return;
        if (channelInfo.ChannelGroup == "guild" || channelInfo.ChannelGroup == "whisper") return;

        hasChannel = true;
        channelGroup = channelInfo.ChannelGroup;
        channelName = channelInfo.ChannelName;
        channelNumber = channelInfo.ChannelNumber;

        ClearLines();
        SyncBlockList();

        // 입장 전에 오갔던 메시지를 먼저 보여 준다.
        if (channelInfo.Messages != null)
        {
            int start = Mathf.Max(0, channelInfo.Messages.Count - maxMessages);
            for (int i = start; i < channelInfo.Messages.Count; i++) AddChatMessage(channelInfo.Messages[i]);
        }

        AddNotice("채팅에 입장했어요.");
    }

    public void OnLeaveChannel(BackndChat.ChannelInfo channelInfo)
    {
        if (channelInfo == null) return;
        if (!IsCurrentChannel(channelInfo.ChannelGroup, channelInfo.ChannelName, channelInfo.ChannelNumber)) return;

        hasChannel = false;
        joinRequested = false;
        connectStartTime = Time.unscaledTime;
        AddNotice("채팅 채널에서 나왔어요.");
    }

    public void OnJoinChannelPlayer(string channelGroup, string channelName, ulong channelNumber, BackndChat.PlayerInfo player) { }

    public void OnLeaveChannelPlayer(string channelGroup, string channelName, ulong channelNumber, BackndChat.PlayerInfo player) { }

    public void OnUpdatePlayerInfo(string channelGroup, string channelName, ulong channelNumber, BackndChat.PlayerInfo player) { }

    public void OnChangeGamerName(string oldGamerName, string newGamerName)
    {
        if (oldGamerName == myNickname) myNickname = newGamerName;
    }

    public void OnChatMessage(BackndChat.MessageInfo messageInfo)
    {
        if (messageInfo == null) return;
        if (!IsCurrentChannel(messageInfo.ChannelGroup, messageInfo.ChannelName, messageInfo.ChannelNumber)) return;

        AddChatMessage(messageInfo);
    }

    public void OnWhisperMessage(BackndChat.WhisperMessageInfo messageInfo) { }

    public void OnTranslateMessage(List<BackndChat.MessageInfo> messages) { }

    // 콘솔에서 메시지를 가리면 가려진 문구로 바꾼다.
    public void OnHideMessage(BackndChat.MessageInfo messageInfo)
    {
        if (messageInfo == null) return;

        int i = FindLine(messageInfo.Index, messageInfo.Tag);
        if (i < 0) return;

        lines[i].Preview = FormatMessage(messageInfo);
        if (lines[i].Text != null) lines[i].Text.text = lines[i].Preview;
        if (lines[i].Row != null) lines[i].Row.SetMessage(Escape(messageInfo.Message));
        RefreshPreview();
    }

    // 콘솔에서 메시지를 지우면 화면에서도 지운다.
    public void OnDeleteMessage(BackndChat.MessageInfo messageInfo)
    {
        if (messageInfo == null) return;

        int i = FindLine(messageInfo.Index, messageInfo.Tag);
        if (i < 0) return;

        RemoveLineAt(i);
        RefreshPreview();
    }

    public void OnSuccess(BackndChat.SUCCESS_MESSAGE success, object param)
    {
        if (success == BackndChat.SUCCESS_MESSAGE.ADD_BLOCK_PLAYER)
        {
            string name = pendingBlockName;
            pendingBlockName = null;
            SyncBlockList();
            FinishBlock(name, true, true, "차단했어요. 이 유저의 채팅이 보이지 않아요.");
        }
        else if (success == BackndChat.SUCCESS_MESSAGE.REMOVE_BLOCK_PLAYER)
        {
            string name = pendingUnblockName;
            pendingUnblockName = null;
            SyncBlockList();
            FinishBlock(name, false, true, "차단을 해제했어요.");
        }
    }

    public void OnError(BackndChat.ERROR_MESSAGE error, object param)
    {
        Debug.LogWarning($"[LobbyChat] 채팅 오류: {error}");

        // 차단 / 차단 해제 결과는 프로필 창에서 알려 준다
        switch (error)
        {
            case BackndChat.ERROR_MESSAGE.ALREADY_BLOCK_PLAYER:
                {
                    string name = pendingBlockName;
                    pendingBlockName = null;
                    FinishBlock(name, true, true, "이미 차단한 유저예요.");
                    return;
                }
            case BackndChat.ERROR_MESSAGE.FAILED_ADD_BLOCK_PLAYER:
                {
                    string name = pendingBlockName;
                    pendingBlockName = null;
                    FinishBlock(name, true, false, "차단하지 못했어요. 잠시 후 다시 시도해 주세요.");
                    return;
                }
            case BackndChat.ERROR_MESSAGE.FAILED_REMOVE_BLOCK_PLAYER:
                {
                    string name = pendingUnblockName;
                    pendingUnblockName = null;
                    FinishBlock(name, false, false, "차단을 해제하지 못했어요. 잠시 후 다시 시도해 주세요.");
                    return;
                }
        }

        AddNotice(ErrorToText(error, param));
    }

    private static string ErrorToText(BackndChat.ERROR_MESSAGE error, object param)
    {
        switch (error)
        {
            case BackndChat.ERROR_MESSAGE.MESSAGE_FILTERED:
                return "사용할 수 없는 단어가 들어 있어요.";
            case BackndChat.ERROR_MESSAGE.MESSAGE_SPAM:
                return "메시지를 너무 빨리 보내고 있어요. 잠시 후 다시 보내 주세요.";
            case BackndChat.ERROR_MESSAGE.MESSAGE_TOO_LONG:
                return "메시지가 너무 길어요.";
            case BackndChat.ERROR_MESSAGE.MESSAGE_TOO_SHORT:
                return "메시지를 입력해 주세요.";
            case BackndChat.ERROR_MESSAGE.CHAT_BAN:
                if (param is BackndChat.ErrorMessageChatBanParam ban)
                {
                    long minutes = (long)Math.Ceiling(ban.RemainSeconds / 60.0);
                    return $"채팅이 제한된 상태예요. ({minutes}분 후 해제)";
                }
                return "채팅이 제한된 상태예요.";
            case BackndChat.ERROR_MESSAGE.NOT_NICKNAME:
                return "닉네임을 정한 뒤 채팅을 이용할 수 있어요.";
            case BackndChat.ERROR_MESSAGE.DISABLED_SERVICE:
                return "지금은 채팅을 이용할 수 없어요.";
            case BackndChat.ERROR_MESSAGE.DUPLICATE_CONNECTION:
                return "다른 곳에서 채팅에 접속해 연결이 끊겼어요.";
            case BackndChat.ERROR_MESSAGE.NOT_AUTHENTICATION:
                return "로그인 정보를 확인하지 못해 채팅에 연결하지 못했어요.";
            case BackndChat.ERROR_MESSAGE.CHANNEL_FULL:
            case BackndChat.ERROR_MESSAGE.CHAT_SERVER_FULL:
            case BackndChat.ERROR_MESSAGE.DISABLED_CHANNEL:
            case BackndChat.ERROR_MESSAGE.NOT_JOIN_CHANNEL:
                return "채팅 채널에 입장하지 못했어요.";
            default:
                return $"채팅 오류가 발생했어요. ({error})";
        }
    }
}
