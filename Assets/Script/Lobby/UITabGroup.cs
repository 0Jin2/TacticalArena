using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// UITabGroup : 탭(Toggle) 여러 개 중 하나를 누르면 그 탭의 내용만 보이게 해 주는 공용 스크립트
//   프로필 상세 창(프로필/게임 기록), 패스 창(보상/일일 미션), 설정 창(게임/사운드/계정)에서 같이 씁니다.
//
//  사용법
//   1) Tabs 목록에 [탭 Toggle] 과 [그 탭을 눌렀을 때 보일 내용 오브젝트] 를 짝지어 넣는다.
//   2) 내용이 스크롤 영역 안에 있으면 Scroll Rect 와 각 탭의 Scroll Content 도 넣는다.
//      → 탭이 바뀔 때 스크롤 대상도 같이 바뀌고 맨 위로 올라간다.
//   3) 창이 켜질 때마다 Default Tab Index 탭이 먼저 선택된다.
// ─────────────────────────────────────────────────────────────────────────────
public class UITabGroup : MonoBehaviour
{
    [System.Serializable]
    public class Tab
    {
        public Toggle toggle;                 // 탭 버튼
        public GameObject content;            // 이 탭을 고르면 보일 내용
        public RectTransform scrollContent;   // (선택) 스크롤 영역에 연결할 내용
    }

    [SerializeField] private List<Tab> tabs = new List<Tab>();
    [SerializeField] private ScrollRect scrollRect;          // (선택) 탭마다 스크롤 대상이 바뀌는 경우
    [SerializeField] private int defaultTabIndex = 0;
    [SerializeField] private bool resetToDefaultOnEnable = true;  // 창을 열 때마다 첫 탭으로 돌아갈지

    public UnityEvent<int> onTabChanged = new UnityEvent<int>();  // 탭이 바뀌면 번호를 알려 줌

    public int CurrentIndex { get; private set; } = -1;

    private void Awake()
    {
        for (int i = 0; i < tabs.Count; i++)
        {
            int index = i;   // 람다 안에서 쓸 번호를 따로 저장 (안 하면 마지막 번호만 들어감)
            if (tabs[i].toggle != null)
                tabs[i].toggle.onValueChanged.AddListener(isOn => { if (isOn) Select(index); });
        }
    }

    private void OnEnable()
    {
        if (resetToDefaultOnEnable || CurrentIndex < 0)
            Select(defaultTabIndex);
        else
            Select(CurrentIndex);
    }

    // 코드에서 탭을 바꾸고 싶을 때도 이 함수를 부르면 된다
    public void Select(int index)
    {
        if (index < 0 || index >= tabs.Count) return;
        CurrentIndex = index;

        for (int i = 0; i < tabs.Count; i++)
        {
            bool on = i == index;
            if (tabs[i].content != null) tabs[i].content.SetActive(on);
            if (tabs[i].toggle != null && tabs[i].toggle.isOn != on)
                tabs[i].toggle.SetIsOnWithoutNotify(on);   // 화면만 바꾸고 클릭 이벤트는 다시 보내지 않음
        }

        if (scrollRect != null && tabs[index].scrollContent != null)
        {
            scrollRect.StopMovement();
            scrollRect.content = tabs[index].scrollContent;
            tabs[index].scrollContent.anchoredPosition = new Vector2(tabs[index].scrollContent.anchoredPosition.x, 0f);
            scrollRect.verticalNormalizedPosition = 1f;
        }

        onTabChanged.Invoke(index);
    }
}
