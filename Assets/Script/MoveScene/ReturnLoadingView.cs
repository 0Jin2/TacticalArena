using System.Collections;
using TMPro;
using UnityEngine;

// 게임 → 로비 로딩 패널의 안내 문구를 2초마다 바꾼다. (Resources/ReturnLoading 프리팹에 붙어 있음)
public class ReturnLoadingView : MonoBehaviour
{
    public TMP_Text message;
    public string[] messages;

    private IEnumerator Start()
    {
        while (message != null && messages != null && messages.Length > 0)
        {
            message.text = messages[Random.Range(0, messages.Length)];
            yield return new WaitForSecondsRealtime(2f);
        }
    }
}
