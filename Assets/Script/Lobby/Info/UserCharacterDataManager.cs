using UnityEngine;

// 싱글톤으로 접근. 보유 영웅의 원본은 서버(user_inventory)이고, 여기서는 읽기만 한다.
public class UserCharacterDataManager : MonoBehaviour
{
    public static UserCharacterDataManager Instance { get; private set; }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            LoadOrInitCharacterData();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public void LoadOrInitCharacterData()
    {
        ShopServer.Refresh();
    }

    // ★ 외부에서 잠금 여부 조회
    public bool IsCharacterLocked(string key)
    {
        if (ShopServer.Loaded) return !ShopServer.HasHero(key);
        // 아직 못 읽었으면 기본 영웅만 열어 둔다
        return !(key == "ChulWoo" || key == "JinHyuk" || key == "SeoHee");
    }
}
