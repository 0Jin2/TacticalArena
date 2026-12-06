using UnityEngine;
using UnityEngine.EventSystems;

// ─────────────────────────────────────────────────────────────────────────────
// UIClickBlocker : 이 오브젝트(와 그 안쪽)를 누른 터치가 부모 오브젝트로 넘어가지 않게 막는다.
//
//   왜 필요한가?
//     유니티 UI 는 버튼이 없는 곳(글자, 빈 패널)을 누르면 "부모 쪽으로 올라가며" 버튼을 찾는다.
//     그래서 설정 팝업 배경(SettingPopup_BG)에 버튼을 달면, 설정 창 안쪽의 글자나 빈 곳을 눌러도
//     배경 버튼이 눌린 것으로 처리되어 설정 창이 닫혀 버린다.
//     설정 창 판(SettingPopup)에 이 스크립트를 붙이면 그 안쪽 터치는 여기서 멈춘다.
//     (안쪽의 토글·슬라이더·버튼·스크롤은 원래대로 동작한다)
//
//  배치: SettingPopup, CouponPopup_BG, SettingsDialog_BG
// ─────────────────────────────────────────────────────────────────────────────

public class UIClickBlocker : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
{
    public void OnPointerDown(PointerEventData eventData) { }   // 여기서 멈춤 (아무것도 하지 않음)
    public void OnPointerClick(PointerEventData eventData) { }  // 여기서 멈춤 (아무것도 하지 않음)
}
