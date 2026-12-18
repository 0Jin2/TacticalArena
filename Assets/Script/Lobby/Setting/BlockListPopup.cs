using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// BlockListPopup : 설정 > 차단 목록 창
//
//  - 내가 차단한 유저를 한 줄씩 보여 준다.   [프로필 그림] 닉네임 ............ [🔓]
//  - 줄 오른쪽 [🔓](차단 해제) 아이콘을 누르면 바로 차단이 풀리고 줄이 사라진다.
//  - 차단 목록은 뒤끝챗 서버에 저장된 목록 (LobbyChat 이 가지고 있음).
//    → 채팅 서버에 연결되기 전이면 "채팅 서버에 연결된 뒤 볼 수 있어요." 가 나온다.
//  - 창이 열려 있는 동안 다른 곳(유저 프로필 창)에서 차단/해제해도 바로 다시 그린다.
//
//  배치: BlockList_BG (창 전체, 처음엔 꺼져 있음)
//   줄 견본(itemTemplate) 자식 이름 : Profile/Icon, Profile/Frame, NickText, Unblock_BT
// ─────────────────────────────────────────────────────────────────────────────

public class BlockListPopup : MonoBehaviour
{
    [Header("목록")]
    [SerializeField] private Transform listContent;          // 줄이 쌓이는 곳 (세로 정렬)
    [SerializeField] private GameObject itemTemplate;        // 줄 견본 (꺼져 있음)
    [SerializeField] private TMP_Text emptyText;             // 비었을 때 / 연결 전 안내
    [SerializeField] private TMP_Text statusText;            // 해제 결과 한 줄

    [Header("문구")]
    [SerializeField] private string emptyMessage = "차단한 유저가 없어요.";
    [SerializeField] private string notConnectedMessage = "채팅 서버에 연결된 뒤 볼 수 있어요.";
    [SerializeField] private Color normalStatusColor = new Color(0.25f, 0.3f, 0.42f, 1f);
    [SerializeField] private Color errorStatusColor = new Color(0.85f, 0.25f, 0.25f, 1f);

    private readonly List<GameObject> spawned = new List<GameObject>();
    private string busyName;   // 해제 결과를 기다리는 닉네임 (한 번에 하나만)

    private void OnEnable()
    {
        LobbyChat.BlockChanged += OnBlockChanged;
        busyName = null;
        SetStatus("", false);
        Refresh();
    }

    private void OnDisable()
    {
        LobbyChat.BlockChanged -= OnBlockChanged;
    }

    // 목록 다시 그리기
    private void Refresh()
    {
        if (itemTemplate != null) itemTemplate.SetActive(false);
        foreach (GameObject go in spawned)
            if (go != null) Destroy(go);
        spawned.Clear();

        List<string> names = LobbyChat.GetBlockedNames();
        if (names == null)
        {
            ShowEmpty(notConnectedMessage);
            return;
        }
        if (names.Count == 0)
        {
            ShowEmpty(emptyMessage);
            return;
        }
        ShowEmpty(null);

        names.Sort(System.StringComparer.Ordinal);
        foreach (string name in names)
        {
            if (itemTemplate == null || listContent == null) break;
            GameObject item = Instantiate(itemTemplate, listContent);
            item.name = "Block_" + name;
            item.SetActive(true);
            spawned.Add(item);

            LobbyUIUtil.SetText(item.transform, "NickText", name);
            Button unblock = LobbyUIUtil.Find<Button>(item.transform, "Unblock_BT");
            if (unblock != null)
            {
                string captured = name;
                unblock.onClick.RemoveAllListeners();
                unblock.onClick.AddListener(() => OnClickUnblock(captured));
                unblock.interactable = busyName == null;
            }
        }
    }

    private void ShowEmpty(string message)
    {
        if (emptyText == null) return;
        emptyText.gameObject.SetActive(!string.IsNullOrEmpty(message));
        emptyText.text = message ?? "";
    }

    // 줄의 [차단 해제] 아이콘
    private void OnClickUnblock(string name)
    {
        if (busyName != null) return;
        if (!LobbyChat.Unblock(name))
        {
            SetStatus(notConnectedMessage, true);
            return;
        }
        busyName = name;
        SetStatus(name + " 님의 차단을 해제하는 중...", false);
        SetButtonsInteractable(false);
    }

    // LobbyChat 이 차단 / 해제 결과를 알려 줌 (이 창이나 유저 프로필 창에서 한 요청 모두)
    private void OnBlockChanged(string name, bool ok, string message)
    {
        bool mine = name == busyName;
        if (mine) busyName = null;

        if (ok)
        {
            if (mine) SetStatus(name + " 님의 차단을 해제했어요.", false);
            Refresh();
        }
        else
        {
            if (mine) SetStatus(string.IsNullOrEmpty(message) ? "차단을 해제하지 못했어요." : message, true);
            SetButtonsInteractable(busyName == null);
        }
    }

    private void SetButtonsInteractable(bool on)
    {
        foreach (GameObject go in spawned)
        {
            if (go == null) continue;
            Button b = LobbyUIUtil.Find<Button>(go.transform, "Unblock_BT");
            if (b != null) b.interactable = on;
        }
    }

    private void SetStatus(string message, bool error)
    {
        if (statusText == null) return;
        statusText.text = message ?? "";
        statusText.color = error ? errorStatusColor : normalStatusColor;
    }
}
