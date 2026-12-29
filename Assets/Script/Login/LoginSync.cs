using System;
using BackEnd;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// LoginSync : 로그인이 끝나면 뒤끝 펑션 "LoginSync" 를 부른다.
//   새 계정이면 서버가 데이터베이스에 기본 값(골드 1000, 젬 0, 레벨 1, 영웅 3개)을 만든다.
//   펑션이 아직 배포되지 않았으면 경고만 남기고 게임은 그대로 진행된다.
// ─────────────────────────────────────────────────────────────────────────────
public static class LoginSync
{
    public static void Run(Action done = null)
    {
        if (!Backend.IsInitialized) return;
        if (done != null) GameSettingsRuntime.Ensure();

        Backend.BFunc.InvokeFunction("LoginSync", new Param(), bro =>
        {
            if (!bro.IsSuccess()) Debug.LogWarning("[LoginSync] 펑션 호출 실패: " + bro);
            else Debug.Log("[LoginSync] 결과: " + bro.GetReturnValue());
            if (done != null) GameSettingsRuntime.RunOnMainThread(done);
        });
    }
}
