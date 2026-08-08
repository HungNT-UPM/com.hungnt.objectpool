using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer.Unity;

namespace HungNT.ObjectPool
{
    /// <summary>
    /// Service pool GameObject: dùng spawn/despawn tái sử dụng thay cho Instantiate/Destroy.
    /// Pool được tạo lazy ở lần spawn đầu tiên, hoặc dựng sẵn hàng loạt bằng <c>Prewarm</c>.
    /// <para>Pool mặc định scene-scoped: container thuộc scene active lúc pool được tạo; scene đó unload →
    /// Unity destroy clone/container, service dọn tracking qua <c>sceneUnloaded</c> (không đụng scene còn sống
    /// trong additive workflow). Chuyển persistent (xuyên scene) lúc nào cũng được.</para>
    /// Đăng ký ở scope gốc để pool persistent sống xuyên scene.
    /// </summary>
    public class ObjectPoolService : IObjectPoolService, IInitializable, ITickable, IDisposable
    {
        private struct PendingDespawn
        {
            public GameObject Clone;
            public float Remaining;
        }

        // List tất cả các pools
        private readonly List<ObjectPool> _pools = new();

        // Pool tương ứng với Prefab
        private readonly Dictionary<GameObject, ObjectPool> _poolByPrefab = new();

        // Clone chờ tới hạn despawn, xử lý trong Tick.
        private readonly List<PendingDespawn> _pending = new();

        // Cha của mọi container thuộc pool persistent, tạo ở lần đầu cần tới.
        private Transform _persistentRoot;

        public ObjectPoolService()
        {
            this.Log("Creating...");
            
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        public void Dispose()
        {
            SceneManager.sceneUnloaded -= OnSceneUnloaded;

            if (_persistentRoot != null)
                UnityEngine.Object.Destroy(_persistentRoot.gameObject);
        }

        public void Initialize()
        {
            this.Log("Initializing...");
        }

        /// <summary>Container gọi mỗi frame — xử lý các despawn có delay.</summary>
        public void Tick()
        {
            if (_pending.Count == 0)
                return;

            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                var pending = _pending[i];

                if (pending.Clone == null)
                {
                    _pending.RemoveAt(i);
                    continue;
                }

                pending.Remaining -= Time.deltaTime;

                if (pending.Remaining > 0f)
                {
                    _pending[i] = pending;
                    continue;
                }

                _pending.RemoveAt(i);
                DespawnNow(pending.Clone);
            }
        }

        // ── Prewarm ──────────────────────────────────────────────────────────────

        public void Prewarm(GameObject prefab, int count)
        {
            if (prefab == null)
            {
                this.LogError("Prewarm — prefab null.");
                return;
            }

            if (count <= 0)
                return;

            GetOrCreatePool(prefab).Prewarm(count);
        }

        public void Prewarm(List<ObjectPool> pools)
        {
            if (pools == null)
                return;

            var activeScene = SceneManager.GetActiveScene();

            foreach (var pool in pools)
            {
                if (pool == null || pool.Prefab == null)
                    continue;

                if (_poolByPrefab.ContainsKey(pool.Prefab))
                {
                    this.LogWarning($"Trùng prefab {pool.Prefab.name.Color("red")} trong list — bỏ qua entry sau.");
                    continue;
                }

                _pools.Add(pool);
                _poolByPrefab.Add(pool.Prefab, pool);
                pool.Init(EnsurePersistentRoot(), activeScene);
            }
        }

        // ── Spawn ──────────────────────────────────────────────────────────────

        public GameObject Spawn(GameObject prefab)
        {
            return Spawn(prefab, null, false);
        }

        public GameObject Spawn(GameObject prefab, Transform parent)
        {
            return Spawn(prefab, parent, false);
        }

        public GameObject Spawn(GameObject prefab, Transform parent, bool worldPositionStays)
        {
            if (prefab == null)
            {
                this.LogError("Spawn — prefab null.");
                return null;
            }

            // Chưa có pool cho prefab này thì tạo luôn — không cần khai báo trước.
            return GetOrCreatePool(prefab).Spawn(parent, worldPositionStays);
        }

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            return Spawn(prefab, position, rotation, null);
        }

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
        {
            if (prefab == null)
            {
                this.LogError("Spawn — prefab null.");
                return null;
            }

            return GetOrCreatePool(prefab).Spawn(position, rotation, parent);
        }

        // ── Despawn ────────────────────────────────────────────────────────────

        public void Despawn(GameObject clone, float delay = 0f)
        {
            if (clone == null)
            {
                this.LogWarning("Despawn — clone null.");
                return;
            }

            if (delay > 0f)
            {
                // Đã có lịch despawn cho clone này → chỉ giữ delay nhỏ hơn.
                for (var i = 0; i < _pending.Count; i++)
                {
                    if (_pending[i].Clone != clone)
                        continue;

                    if (delay < _pending[i].Remaining)
                        _pending[i] = new PendingDespawn { Clone = clone, Remaining = delay };
                    return;
                }

                _pending.Add(new PendingDespawn { Clone = clone, Remaining = delay });
                return;
            }

            DespawnNow(clone);
        }

        private void DespawnNow(GameObject clone)
        {
            // Pool sở hữu clone được ghi ngay trên clone lúc Instantiate.
            if (clone.TryGetComponent<PooledObject>(out var pooled) && pooled.Pool != null)
            {
                pooled.Pool.Despawn(clone);
                return;
            }

            this.LogWarning($"Despawn — {clone.name.Color("red")} không thuộc pool nào, fallback Destroy.");
            UnityEngine.Object.Destroy(clone);
        }

        // ── Pool management ──────────────────────────────────────────────────────

        public void SetPersistent(GameObject prefab, bool persistent)
        {
            if (prefab == null)
            {
                this.LogError("SetPersistent — prefab null.");
                return;
            }

            GetOrCreatePool(prefab).SetPersistent(persistent, EnsurePersistentRoot(), SceneManager.GetActiveScene());
        }

        public bool IsPersistent(GameObject prefab)
        {
            return prefab != null && _poolByPrefab.TryGetValue(prefab, out var pool) && pool.IsPersistent;
        }

        public void Clear(GameObject prefab)
        {
            if (prefab == null || !_poolByPrefab.TryGetValue(prefab, out var pool))
                return;

            pool.Dispose();
            _poolByPrefab.Remove(prefab);
            _pools.Remove(pool);
        }

        public void ClearAll()
        {
            foreach (var pool in _pools)
                pool?.Dispose();

            _pools.Clear();
            _poolByPrefab.Clear();
            _pending.Clear();
        }

        // ── Private ──────────────────────────────────────────────────────────────

        /// <summary>Root chứa container của các pool persistent. Tạo ở lần đầu cần tới.</summary>
        private Transform EnsurePersistentRoot()
        {
            if (_persistentRoot != null)
                return _persistentRoot;

            var root = new GameObject("[ObjectPool] Persistent");
            if (Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(root);

            _persistentRoot = root.transform;
            return _persistentRoot;
        }

        private ObjectPool GetOrCreatePool(GameObject prefab)
        {
            if (!_poolByPrefab.TryGetValue(prefab, out var pool))
            {
                pool = new ObjectPool(prefab);
                pool.Init(EnsurePersistentRoot(), SceneManager.GetActiveScene());
                _pools.Add(pool);
                _poolByPrefab.Add(prefab, pool);
            }

            return pool;
        }

        /// <summary>
        /// Scene unload → clone/container scene-scoped nằm trong scene đó đã bị Unity destroy — chỉ dọn tracking.
        /// Không dựa vào activeSceneChanged: đổi active scene trong additive workflow không destroy gì cả.
        /// </summary>
        private void OnSceneUnloaded(Scene _)
        {
            for (var i = _pools.Count - 1; i >= 0; i--)
            {
                var pool = _pools[i];

                if (pool == null)
                {
                    _pools.RemoveAt(i);
                    continue;
                }

                pool.PruneDestroyed();
            }

            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Clone == null)
                    _pending.RemoveAt(i);
            }
        }
    }
}