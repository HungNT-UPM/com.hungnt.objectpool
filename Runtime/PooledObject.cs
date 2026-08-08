using UnityEngine;

namespace HungNT.ObjectPool
{
    /// <summary>
    /// Gắn lên mỗi clone lúc Instantiate, giữ hai thứ mà spawn/despawn cần tra liên tục:
    /// pool sở hữu clone, và danh sách <see cref="IPoolable"/> trên nó.
    /// <para>Để dữ liệu ngay trên clone thay vì trong dictionary của pool: clone bị destroy thì
    /// liên kết chết theo, không cần dọn thủ công.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PooledObject : MonoBehaviour
    {
        /// <summary>Pool đã tạo ra clone này — Despawn dựa vào đây để trả về đúng chỗ.</summary>
        public ObjectPool Pool { get; internal set; }

        /// <summary>IPoolable trên clone và mọi con của nó, quét một lần lúc Instantiate.</summary>
        public IPoolable[] Poolables { get; internal set; }

        internal void InvokeOnSpawn()
        {
            for (var i = 0; i < Poolables.Length; i++)
                Poolables[i].OnSpawn();
        }

        internal void InvokeOnDespawn()
        {
            for (var i = 0; i < Poolables.Length; i++)
                Poolables[i].OnDespawn();
        }
    }
}