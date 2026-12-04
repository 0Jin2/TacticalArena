using UnityEngine;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// AppVersionText : 설정 > 계정 탭의 "버전 정보" 글자에 앱 버전을 표시
//   Project Settings > Player > Version 에 적힌 값이 그대로 보입니다. (예: v1.0.3)
//  배치: 버전 글자(TMP)가 있는 오브젝트
// ─────────────────────────────────────────────────────────────────────────────
[RequireComponent(typeof(TMP_Text))]
public class AppVersionText : MonoBehaviour
{
    [SerializeField] private string prefix = "v";

    private void OnEnable()
    {
        GetComponent<TMP_Text>().text = prefix + Application.version;
    }
}
