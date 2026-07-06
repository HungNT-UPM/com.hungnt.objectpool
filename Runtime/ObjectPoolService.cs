using System.Collections.Generic;
#if ODIN_INSPECTOR
using Sirenix.OdinInspector;
#endif
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HungNT.ObjectPool
{
    /// <summary>
    /// Service pool GameObject (đăng ký qua <c>ServiceRegister</c>, resolve bằng
    /// <c>ServiceLocator.Instance.Get&lt;IObjectPoolService&gt;()</c>).
    /// Một list <see cref="GameObjectPool"/> duy nhất: khai báo sẵn trong Inspector + pool tạo runtime tự thêm vào.
    /// <para>Pool mặc định scene-scoped: container thuộc scene active lúc pool được tạo; scene đó unload →
    /// Unity destroy clone/container, service dọn tracking qua <c>sceneUnloaded</c> (không đụng scene còn sống
    /// trong additive workflow). Chuyển persistent (xuyên scene) lúc nào cũng được.</para>
    /// Yêu cầu: đặt service trên GameObject tồn tại xuyên scene (ServiceRegister bật DontDestroyOnLoad).
    /// </summary>
    public class ObjectPoolService : MonoBehaviour, IObjectPoolService
    {
        private struct PendingDespawn
        {
            public GameObject Clone;
            public float Remaining;
        }

        [SerializeField]
        [Tooltip("Danh sách pool. Khai báo sẵn trong editor; pool tạo runtime tự thêm vào cuối list.")]
        private List<GameObjectPool> _pools = new List<GameObjectPool>();

        private readonly Dictionary<GameObject, GameObjectPool> _poolByPrefab = new Dictionary<GameObject, GameObjectPool>();

        // Mapping clone → pool giữ trọn vòng đời clone (không xóa lúc despawn) —
        // nhờ vậy double-despawn được pool tự guard thay vì rơi vào nhánh Destroy oan.
        private readonly Dictionary<GameObject, GameObjectPool> _cloneToPool = new Dictionary<GameObject, GameObjectPool>();

        private readonly List<PendingDespawn> _pending = new List<PendingDespawn>();
        private readonly List<GameObject> _removeBuffer = new List<GameObject>();

        private Transform _persistentRoot;

#if ODIN_INSPECTOR
        [ShowInInspector, ReadOnly, LabelText("Pending Despawns")]
        private int PendingCount => _pending.Count;
#endif

        public void Initialize()
        {
            var root = new GameObject("[ObjectPool] Persistent");
            if (Application.isPlaying)
                DontDestroyOnLoad(root);
            _persistentRoot = root.transform;

            var activeScene = SceneManager.GetActiveScene();
            _poolByPrefab.Clear();

            foreach (var pool in _pools)
            {
                if (pool == null || pool.Prefab == null)
                    continue;

                if (_poolByPrefab.ContainsKey(pool.Prefab))
                {
                    this.LogWarning($"Trùng prefab {pool.Prefab.name.Color("red")} trong list — bỏ qua entry sau.");
                    continue;
                }

                _poolByPrefab.Add(pool.Prefab, pool);
                pool.Init(_persistentRoot, activeScene);
            }

            this.Log($"Ready — {_poolByPrefab.Count.ToString().Color("cyan")} pool(s).");
        }

        public void LateInitialize()
        {
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneUnloaded -= OnSceneUnloaded;

            if (_persistentRoot != null)
                Destroy(_persistentRoot.gameObject);
        }

        private void Update()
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

        // ── Spawn ──────────────────────────────────────────────────────────────

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            if (prefab == null)
            {
                this.LogError("Spawn — prefab null.");
                return null;
            }

            var pool = GetOrCreatePool(prefab);
            var clone = pool.Spawn(position, rotation, parent);

            if (clone != null)
                _cloneToPool[clone] = pool;

            return clone;
        }

        public GameObject Spawn(GameObject prefab, Transform parent = null)
        {
            if (prefab == null)
            {
                this.LogError("Spawn — prefab null.");
                return null;
            }

            var prefabTransform = prefab.transform;
            return Spawn(prefab, prefabTransform.localPosition, prefabTransform.localRotation, parent);
        }

        public T Spawn<T>(T prefab, Vector3 position, Quaternion rotation, Transform parent = null) where T : Component
        {
            if (prefab == null)
            {
                this.LogError("Spawn — prefab null.");
                return null;
            }

            var clone = Spawn(prefab.gameObject, position, rotation, parent);
            return clone != null ? clone.GetComponent<T>() : null;
        }

        public T Spawn<T>(T prefab, Transform parent = null) where T : Component
        {
            if (prefab == null)
            {
                this.LogError("Spawn — prefab null.");
                return null;
            }

            var clone = Spawn(prefab.gameObject, parent);
            return clone != null ? clone.GetComponent<T>() : null;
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

        public void Despawn(Component clone, float delay = 0f)
        {
            if (clone != null)
                Despawn(clone.gameObject, delay);
        }

        private void DespawnNow(GameObject clone)
        {
            if (_cloneToPool.TryGetValue(clone, out var pool))
            {
                pool.Despawn(clone); // pool tự guard double-despawn
            }
            else
            {
                this.LogWarning($"Despawn — {clone.name.Color("red")} không thuộc pool nào, fallback Destroy.");
                Destroy(clone);
            }
        }

        // ── Pool management ──────────────────────────────────────────────────────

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

        public void SetPersistent(GameObject prefab, bool persistent)
        {
            if (prefab == null)
            {
                this.LogError("SetPersistent — prefab null.");
                return;
            }

            GetOrCreatePool(prefab).SetPersistent(persistent, _persistentRoot, SceneManager.GetActiveScene());
        }

        public bool IsPersistent(GameObject prefab)
        {
            return prefab != null && _poolByPrefab.TryGetValue(prefab, out var pool) && pool.IsPersistent;
        }

        public void Clear(GameObject prefab)
        {
            if (prefab == null || !_poolByPrefab.TryGetValue(prefab, out var pool))
                return;

            RemoveCloneLinks(pool);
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
            _cloneToPool.Clear();
            _pending.Clear();
        }

        public int CountInactive(GameObject prefab)
        {
            return prefab != null && _poolByPrefab.TryGetValue(prefab, out var pool) ? pool.InactiveCount : 0;
        }

        public int CountActive(GameObject prefab)
        {
            return prefab != null && _poolByPrefab.TryGetValue(prefab, out var pool) ? pool.ActiveCount : 0;
        }

        // ── Private ──────────────────────────────────────────────────────────────

        private GameObjectPool GetOrCreatePool(GameObject prefab)
        {
            if (!_poolByPrefab.TryGetValue(prefab, out var pool))
            {
                pool = new GameObjectPool(prefab);
                pool.Init(_persistentRoot, SceneManager.GetActiveScene());
                _pools.Add(pool);
                _poolByPrefab.Add(prefab, pool);
            }

            return pool;
        }

        private void RemoveCloneLinks(GameObjectPool pool)
        {
            _removeBuffer.Clear();

            foreach (var pair in _cloneToPool)
            {
                if (pair.Value == pool)
                    _removeBuffer.Add(pair.Key);
            }

            for (var i = 0; i < _removeBuffer.Count; i++)
                _cloneToPool.Remove(_removeBuffer[i]);
        }

        private void PruneDeadCloneLinks()
        {
            _removeBuffer.Clear();

            foreach (var pair in _cloneToPool)
            {
                if (pair.Key == null)
                    _removeBuffer.Add(pair.Key);
            }

            for (var i = 0; i < _removeBuffer.Count; i++)
                _cloneToPool.Remove(_removeBuffer[i]);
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

            PruneDeadCloneLinks();

            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Clone == null)
                    _pending.RemoveAt(i);
            }
        }
    }
}
