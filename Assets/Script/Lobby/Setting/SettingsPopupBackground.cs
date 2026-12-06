using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// SettingsPopupBackground : 설정 팝업의 어두운 배경(SettingPopup_BG)을 눌렀을 때
//
//   CloseAndSave() : 바뀐 설정을 뒤끝 Settings 테이블에 바로 저장하고, 설정 팝업을 닫는다.
//   배경의 Button > On Click() 에 연결해서 쓴다.
//   (설정 창 안쪽을 눌렀을 때는 UIClickBlocker 가 막아 주므로 닫히지 않는다)
//
//  배치: SettingPopup_BG (Button 과 같은 오브젝트)
// ─────────────────────────────────────────────────────────────────────────────

public class SettingsPopupBackground : MonoBehaviour
{
    /// <summary>설정을 서버 테이블에 저장하고 팝업 닫기</summary>
    public void CloseAndSave()
    {
        // 값을 바꿀 때마다 기기에는 바로, 서버에는 1초 뒤 저장되고 있다.
        // 아직 서버로 못 보낸 변경이 있으면 기다리지 않고 지금 보낸다.
        GameSettings.FlushToServer();
        gameObject.SetActive(false);
    }
}
