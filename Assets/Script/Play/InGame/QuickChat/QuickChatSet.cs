using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// QuickChatSet : 모드 하나의 "퀵 메시지 목록" 데이터
//   Project 창 우클릭 > Create > TAA > Quick Chat Set 으로 만들 수 있습니다.
//   (TDM / BOMB / CTF / FALL 용 파일이 QuickChat 폴더에 이미 만들어져 있습니다)
//
//  목록 종류
//   - Common  : 공통 목록 (공격/수비 구분이 없는 모드 = TDM / CTF / FALL)
//   - Attack  : 공격팀 목록 (BOMB = 폭탄 설치팀)
//   - Defense : 수비팀 목록 (BOMB = 폭탄 해제팀)
//   Split Attack Defense 를 켜면 내 팀의 공격/수비 역할에 맞는 목록이 보입니다.
//
//  목록 하나에 메시지는 최대 8개입니다. (넘치는 메시지는 화면에 나오지 않습니다)
//  네트워크로는 "목록 종류 + 몇 번째 메시지" 번호만 보내므로, 모든 기기가 같은 파일을 쓰면 됩니다.
// ─────────────────────────────────────────────────────────────────────────────

public enum QuickChatList : byte
{
    Common = 0,   // 공통
    Attack = 1,   // 공격팀
    Defense = 2,  // 수비팀
}

[System.Serializable]
public class QuickChatMessage
{
    [Tooltip("화면에 보일 메시지 (말풍선 / 팀 메시지 기록에 그대로 표시)")]
    public string text;
}

[CreateAssetMenu(fileName = "QuickChat_New", menuName = "TAA/Quick Chat Set")]
public class QuickChatSet : ScriptableObject
{
    public const int MaxMessages = 8;   // 목록 하나에 보일 수 있는 최대 메시지 수

    [Header("이 목록을 쓰는 모드 (참고용)")]
    public GameModeType modeType = GameModeType.TDM;

    [Header("공격 / 수비에 따라 목록 나누기 (BOMB)")]
    public bool splitAttackDefense = false;

    [Header("공통 목록 (공격/수비 구분 없을 때)")]
    public string commonTitle = "퀵 메시지";
    public List<QuickChatMessage> commonMessages = new List<QuickChatMessage>();

    [Header("공격팀 목록")]
    public string attackTitle = "퀵 메시지 · 공격팀";
    public List<QuickChatMessage> attackMessages = new List<QuickChatMessage>();

    [Header("수비팀 목록")]
    public string defenseTitle = "퀵 메시지 · 수비팀";
    public List<QuickChatMessage> defenseMessages = new List<QuickChatMessage>();

    public List<QuickChatMessage> GetList(QuickChatList list)
    {
        switch (list)
        {
            case QuickChatList.Attack: return attackMessages;
            case QuickChatList.Defense: return defenseMessages;
            default: return commonMessages;
        }
    }

    public string GetTitle(QuickChatList list)
    {
        switch (list)
        {
            case QuickChatList.Attack: return attackTitle;
            case QuickChatList.Defense: return defenseTitle;
            default: return commonTitle;
        }
    }

    // 화면에 보일 메시지 개수 (최대 8개)
    public int CountOf(QuickChatList list)
    {
        var messages = GetList(list);
        return messages != null ? Mathf.Min(messages.Count, MaxMessages) : 0;
    }

    // 번호로 메시지 글자 찾기. 잘못된 번호면 null
    public string GetText(QuickChatList list, int index)
    {
        var messages = GetList(list);
        if (messages == null || index < 0 || index >= CountOf(list)) return null;
        var message = messages[index];
        return message != null && !string.IsNullOrEmpty(message.text) ? message.text : null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        Warn(commonMessages, "공통");
        Warn(attackMessages, "공격팀");
        Warn(defenseMessages, "수비팀");
    }

    private void Warn(List<QuickChatMessage> messages, string label)
    {
        if (messages != null && messages.Count > MaxMessages)
            Debug.LogWarning("[QuickChatSet] " + name + " 의 " + label + " 목록이 " + MaxMessages + "개를 넘었습니다. 앞의 " + MaxMessages + "개만 표시됩니다.", this);
    }
#endif
}
