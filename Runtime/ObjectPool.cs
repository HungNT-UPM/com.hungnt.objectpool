using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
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
    public class ObjectPool
    {
        [SerializeField] private GameObject _prefab;
        [SerializeField] private bool _persistent;
        [SerializeField, Min(0)] private int _capacity = 100;
        [SerializeField, Min(0)] private int _prewarm;

        // Cha của clone đang chờ. Tạo lazy nên nó luôn thuộc scene active tại thời điểm cần tới.
        [ShowInInspector, ReadOnly] private Transform _container;

        // Đang được dùng — HashSet để Despawn kiểm tra "clone này có thật sự đang active" trong O(1).
        [ShowInInspector, ReadOnly] private readonly HashSet<GameObject> _active = new();

        // Đang chờ tái sử dụng, lấy ra từ cuối list.
        [ShowInInspector, ReadOnly] private readonly List<GameObject> _inactive = new();

        public ObjectPool()
        {
        }

        public ObjectPool(GameObject prefab, int prewarm = 0, bool persistent = false, int capacity = 100)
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

        /// <summary>
        /// Đặt clone dưới <paramref name="parent"/>. <paramref name="worldPositionStays"/> = false thì
        /// transform local trả về đúng giá trị của prefab, clone tái sử dụng hành xử như clone mới.
        /// </summary>
        public GameObject Spawn(Transform parent, bool worldPositionStays)
        {
            var clone = TakeClone();
            if (clone == null)
                return null;

            var cloneTransform = clone.transform;
            cloneTransform.SetParent(parent, worldPositionStays);

            if (!worldPositionStays)
            {
                var prefabTransform = _prefab.transform;
                cloneTransform.SetLocalPositionAndRotation(prefabTransform.localPosition, prefabTransform.localRotation);
            }

            return Activate(clone, parent);
        }

        /// <summary>Đặt clone tại vị trí/hướng world cho trước.</summary>
        public GameObject Spawn(Vector3 position, Quaternion rotation, Transform parent)
        {
            var clone = TakeClone();
            if (clone == null)
                return null;

            var cloneTransform = clone.transform;
            cloneTransform.SetParent(parent, false);
            cloneTransform.SetPositionAndRotation(position, rotation);

            return Activate(clone, parent);
        }

        /// <summary>Rút một clone chưa dùng khỏi pool, hết thì Instantiate mới. Null nếu chạm trần capacity.</summary>
        private GameObject TakeClone()
        {
            // Lấy từ cuối (LIFO) để không phải dịch phần tử. Clone bị destroy ngoài ý muốn thì bỏ qua.
            while (_inactive.Count > 0)
            {
                var last = _inactive.Count - 1;
                var candidate = _inactive[last];
                _inactive.RemoveAt(last);
                if (candidate != null)
                    return candidate;
            }

            if (_capacity > 0 && TotalCount >= _capacity)
            {
                this.LogWarning($"'{_prefab.name}' đạt capacity {_capacity}, Spawn trả null.");
                return null;
            }

            return CreateClone(null);
        }

        /// <summary>Bật clone, ghi vào danh sách active và bắn OnSpawn.</summary>
        private GameObject Activate(GameObject clone, Transform parent)
        {
            // Clone không có parent thì thuộc scene active; pool persistent phải kéo nó theo DDOL.
            if (parent == null && _persistent && Application.isPlaying)
                Object.DontDestroyOnLoad(clone);

            clone.SetActive(true);
            _active.Add(clone);

            clone.GetComponent<PooledObject>().InvokeOnSpawn();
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

            // Không nằm trong _active nghĩa là đã despawn rồi — nhận lại lần nữa sẽ nhân đôi clone trong _inactive.
            if (!_active.Remove(clone))
            {
                this.LogWarning($"Despawn — {clone.name.Color("red")} không ở trạng thái active (double despawn?) — bỏ qua.");
                return;
            }

            clone.GetComponent<PooledObject>().InvokeOnDespawn();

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

                var clone = CreateClone(_container);
                clone.SetActive(false);
                _inactive.Add(clone);
            }
        }

        /// <summary>Chuyển pool sang persistent (container dưới <paramref name="persistentRoot"/> DDOL) hoặc scene-scoped.</summary>
        public void SetPersistent(bool persistent, Transform persistentRoot, Scene activeScene)
        {
            _persistent = persistent;

            EnsureContainer();

            // Container nằm dưới root DDOL thì sống xuyên scene; trả về scene active thì chết theo scene đó.
            if (persistent)
            {
                _container.SetParent(persistentRoot, false);
            }
            else
            {
                _container.SetParent(null, false);
                SceneManager.MoveGameObjectToScene(_container.gameObject, activeScene);
            }

            // Clone đang active mà không có parent thì không nằm dưới container — phải chuyển scene riêng cho khớp.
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

            if (_container != null)
                Object.Destroy(_container.gameObject);
            _container = null;
        }

        /// <summary>Container chết theo scene chứa nó, nên mọi đường dùng tới đều phải gọi hàm này trước.</summary>
        private void EnsureContainer()
        {
            if (_container == null)
            {
                // GameObject mới luôn thuộc scene active hiện tại.
                var go = new GameObject($"Pool - {_prefab.name}");
                _container = go.transform;
            }
        }

        /// <summary>
        /// Instantiate và gắn <see cref="PooledObject"/> — quét IPoolable đúng một lần ở đây,
        /// spawn/despawn về sau chỉ đọc lại mảng đã quét.
        /// </summary>
        private GameObject CreateClone(Transform parent)
        {
            var clone = parent == null
                ? Object.Instantiate(_prefab)
                : Object.Instantiate(_prefab, parent);

            clone.name = _prefab.name;

            var pooled = clone.AddComponent<PooledObject>();
            pooled.Pool = this;
            pooled.Poolables = clone.GetComponentsInChildren<IPoolable>(true);

            return clone;
        }
    }
}