using System;
using System.Collections.Generic;
#if ODIN_INSPECTOR
using Sirenix.OdinInspector;
#endif
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace HungNT.ObjectPool
{
    /// <summary>
    /// Một pool cho đúng một prefab. Vừa là <b>config</b> (serialize trong list của <see cref="ObjectPoolService"/>:
    /// prefab / prewarm / persistent / capacity), vừa giữ <b>runtime state</b> (container + active/inactive instances).
    /// <para>Container tạo lazy trong scene active tại thời điểm cần. Scene đó unload → Unity destroy container + clone;
    /// service gọi <see cref="PruneDestroyed"/> để dọn tracking — container tự tạo lại ở lần dùng kế tiếp.</para>
    /// </summary>
    [Serializable]
    public class GameObjectPool
    {
        [SerializeField, Tooltip("Prefab được pool.")]
        private GameObject _prefab;

        [SerializeField, Min(0), Tooltip("Số clone tạo sẵn lúc Init (0 = không prewarm).")]
        private int _prewarm;

        [SerializeField, Tooltip("Sống xuyên scene (DontDestroyOnLoad). Bỏ chọn = clone/container chết theo scene chứa nó.")]
        private bool _persistent;

        [SerializeField, Min(0), Tooltip("Giới hạn tổng số clone (0 = không giới hạn). Đầy → Spawn trả null.")]
        private int _capacity;

#if ODIN_INSPECTOR
        [ShowInInspector, ReadOnly, Tooltip("Container chứa clone inactive (tạo lúc runtime).")]
#endif
        private Transform _container;

#if ODIN_INSPECTOR
        [ShowInInspector, ReadOnly]
#endif
        private readonly HashSet<GameObject> _active = new HashSet<GameObject>();

#if ODIN_INSPECTOR
        [ShowInInspector, ReadOnly]
#endif
        private readonly List<GameObject> _inactive = new List<GameObject>();

        // IPoolable của mỗi clone — cache một lần lúc Instantiate (hierarchy prefab không đổi).
        // Tránh GetComponentsInChildren mỗi spawn/despawn, và tránh share buffer tĩnh
        // (OnSpawn của clone này spawn tiếp clone khác sẽ không phá vòng lặp đang chạy).
        private readonly Dictionary<GameObject, IPoolable[]> _poolablesByClone = new Dictionary<GameObject, IPoolable[]>();

        public GameObjectPool() { }

        public GameObjectPool(GameObject prefab, int prewarm = 0, bool persistent = false, int capacity = 0)
        {
            _prefab = prefab;
            _prewarm = prewarm;
            _persistent = persistent;
            _capacity = capacity;
        }

        /// <summary>Prefab gốc của pool này.</summary>
        public GameObject Prefab => _prefab;

        /// <summary>Container chứa clone inactive (null cho tới khi Init / lần dùng đầu).</summary>
        public Transform Container => _container;

        /// <summary>Pool đang sống xuyên scene.</summary>
        public bool IsPersistent => _persistent;

        /// <summary>Giới hạn tổng số clone (0 = không giới hạn).</summary>
        public int Capacity
        {
            get => _capacity;
            set => _capacity = value;
        }

        /// <summary>Số clone đang được sử dụng.</summary>
        public int ActiveCount => _active.Count;

        /// <summary>Số clone đang chờ trong pool.</summary>
        public int InactiveCount => _inactive.Count;

        /// <summary>Tổng số clone (active + inactive).</summary>
        public int TotalCount => _active.Count + _inactive.Count;

        /// <summary>Tạo container, áp persistence, prewarm. Gọi bởi service lúc Initialize / khi tạo pool runtime.</summary>
        public void Init(Transform persistentRoot, Scene activeScene)
        {
            if (_prefab == null)
            {
                this.LogWarning("Init — prefab null, bỏ qua.");
                return;
            }

            EnsureContainer();
            SetPersistent(_persistent, persistentRoot, activeScene);

            if (_prewarm > 0)
                Prewarm(_prewarm);
        }

        /// <summary>Lấy clone từ pool (hoặc Instantiate mới), đặt transform rồi active.</summary>
        public GameObject Spawn(Vector3 position, Quaternion rotation, Transform parent)
        {
            GameObject clone = null;

            // Lấy từ cuối (LIFO), bỏ qua clone đã bị destroy ngoài ý muốn.
            while (_inactive.Count > 0)
            {
                var last = _inactive.Count - 1;
                clone = _inactive[last];
                _inactive.RemoveAt(last);
                if (clone != null)
                    break;
                clone = null;
            }

            if (clone == null)
            {
                if (_capacity > 0 && TotalCount >= _capacity)
                {
                    this.LogWarning($"'{_prefab.name}' đạt capacity {_capacity}, Spawn trả null.");
                    return null;
                }

                clone = Object.Instantiate(_prefab);
                clone.name = _prefab.name;
                CachePoolables(clone);
            }

            var cloneTransform = clone.transform;
            cloneTransform.SetParent(parent, false);
            cloneTransform.SetPositionAndRotation(position, rotation);

            // Persistent + không có parent → giữ clone sống xuyên scene.
            if (parent == null && _persistent && Application.isPlaying)
                Object.DontDestroyOnLoad(clone);

            clone.SetActive(true);
            _active.Add(clone);

            InvokeOnSpawn(clone);
            return clone;
        }

        /// <summary>
        /// Trả clone về pool: gọi <see cref="IPoolable.OnDespawn"/>, deactivate, đưa về container.
        /// Clone không ở trạng thái active (double-despawn) sẽ bị bỏ qua kèm warning — không làm bẩn pool.
        /// </summary>
        public void Despawn(GameObject clone)
        {
            if (clone == null)
                return;

            if (!_active.Remove(clone))
            {
                this.LogWarning($"Despawn — {clone.name.Color("red")} không ở trạng thái active (double despawn?) — bỏ qua.");
                return;
            }

            InvokeOnDespawn(clone);

            clone.SetActive(false);
            EnsureContainer();
            clone.transform.SetParent(_container, false);
            _inactive.Add(clone);
        }

        /// <summary>Tạo sẵn <paramref name="count"/> clone inactive (tôn trọng capacity).</summary>
        public void Prewarm(int count)
        {
            EnsureContainer();

            for (var i = 0; i < count; i++)
            {
                if (_capacity > 0 && TotalCount >= _capacity)
                    break;

                var clone = Object.Instantiate(_prefab, _container);
                clone.name = _prefab.name;
                clone.SetActive(false);
                CachePoolables(clone);
                _inactive.Add(clone);
            }
        }

        /// <summary>Chuyển pool sang persistent (container dưới <paramref name="persistentRoot"/> DDOL) hoặc scene-scoped.</summary>
        public void SetPersistent(bool persistent, Transform persistentRoot, Scene activeScene)
        {
            _persistent = persistent;

            EnsureContainer();

            if (persistent)
            {
                _container.SetParent(persistentRoot, false);
            }
            else
            {
                _container.SetParent(null, false);
                SceneManager.MoveGameObjectToScene(_container.gameObject, activeScene);
            }

            // Đồng bộ các clone đang active ở root cho khớp loại pool.
            foreach (var clone in _active)
            {
                if (clone == null || clone.transform.parent != null)
                    continue;

                if (persistent)
                {
                    if (Application.isPlaying)
                        Object.DontDestroyOnLoad(clone);
                }
                else
                {
                    SceneManager.MoveGameObjectToScene(clone, activeScene);
                }
            }
        }

        /// <summary>
        /// Bỏ mọi clone đã bị destroy (vd: scene chứa chúng unload) khỏi tracking.
        /// Container đã chết sẽ tự tạo lại ở lần dùng kế tiếp, trong scene active lúc đó.
        /// </summary>
        public void PruneDestroyed()
        {
            _active.RemoveWhere(c => c == null);
            _inactive.RemoveAll(c => c == null);
            PruneDeadPoolables();
        }

        /// <summary>Destroy toàn bộ clone + container (teardown).</summary>
        public void Dispose()
        {
            foreach (var clone in _active)
            {
                if (clone != null)
                    Object.Destroy(clone);
            }

            _active.Clear();

            foreach (var clone in _inactive)
            {
                if (clone != null)
                    Object.Destroy(clone);
            }

            _inactive.Clear();
            _poolablesByClone.Clear();

            if (_container != null)
                Object.Destroy(_container.gameObject);
            _container = null;
        }

        private void EnsureContainer()
        {
            if (_container == null)
            {
                // GameObject mới luôn thuộc scene active hiện tại.
                var go = new GameObject($"Pool - {_prefab.name}");
                _container = go.transform;
            }
        }

        private void CachePoolables(GameObject clone)
        {
            _poolablesByClone[clone] = clone.GetComponentsInChildren<IPoolable>(true);
        }

        private IPoolable[] GetPoolables(GameObject clone)
        {
            if (!_poolablesByClone.TryGetValue(clone, out var poolables))
            {
                poolables = clone.GetComponentsInChildren<IPoolable>(true);
                _poolablesByClone[clone] = poolables;
            }

            return poolables;
        }

        private void PruneDeadPoolables()
        {
            if (_poolablesByClone.Count == 0)
                return;

            List<GameObject> dead = null;
            foreach (var clone in _poolablesByClone.Keys)
            {
                if (clone == null)
                    (dead ??= new List<GameObject>()).Add(clone);
            }

            if (dead == null)
                return;

            foreach (var clone in dead)
                _poolablesByClone.Remove(clone);
        }

        private void InvokeOnSpawn(GameObject clone)
        {
            var poolables = GetPoolables(clone);
            for (var i = 0; i < poolables.Length; i++)
                poolables[i].OnSpawn();
        }

        private void InvokeOnDespawn(GameObject clone)
        {
            var poolables = GetPoolables(clone);
            for (var i = 0; i < poolables.Length; i++)
                poolables[i].OnDespawn();
        }
    }
}
