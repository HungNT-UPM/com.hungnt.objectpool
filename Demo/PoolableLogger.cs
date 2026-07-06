using UnityEngine;

namespace HungNT.ObjectPool.Demo
{
    /// <summary>Ví dụ component nhận callback pool — gắn lên prefab demo để thấy log mỗi lần spawn/despawn.</summary>
    public class PoolableLogger : MonoBehaviour, IPoolable
    {
        public void OnSpawn() => this.Log("OnSpawn".Color("lime"));

        public void OnDespawn() => this.Log("OnDespawn".Color("orange"));
    }
}
