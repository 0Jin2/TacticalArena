using System.Collections.Generic;
using UnityEngine;

// 맵 오브젝트 묶음: 폭탄 모드 라운드 시작 때 복구, 재접속한 유저에게 상태 전달
public class MapObjectGroup : MonoBehaviour, INetStateProvider
{
    private MapObject[] objects;
    private BombMode bomb;

    public ushort StateId { get { return NetStateIds.MapObjects; } }

    private void Awake() { objects = GetComponentsInChildren<MapObject>(true); }

    private void Start()
    {
        InGameNet.Ensure().RegisterStateProvider(this);
        bomb = FindFirstObjectByType<BombMode>();
        if (bomb != null) bomb.OnRoundStarted += ResetAll;
    }

    private void OnDestroy()
    {
        if (bomb != null) bomb.OnRoundStarted -= ResetAll;
        if (InGameNet.Instance != null) InGameNet.Instance.UnregisterStateProvider(this);
    }

    private void ResetAll(int round)
    {
        foreach (var o in objects) o.ResetObject();
    }

    public void WriteState(NetWriter w)
    {
        w.WriteByte(1);
        w.WriteByte((byte)objects.Length);
        foreach (var o in objects)
        {
            w.WriteByte(o.slot);
            w.WriteInt(o.Hp);
            w.WriteFloat(o.RespawnLeft);
        }
    }

    public void ReadState(NetReader r)
    {
        if (r.ReadByte() != 1) return;
        int count = r.ReadByte();
        for (int i = 0; i < count; i++)
        {
            byte slot = r.ReadByte();
            int hp = r.ReadInt();
            float left = r.ReadFloat();
            foreach (var o in objects)
                if (o.slot == slot) o.Restore(hp, left);
        }
    }
}
