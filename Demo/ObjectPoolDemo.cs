using UnityEngine;
using VContainer;

namespace HungNT.ObjectPool.Demo
{
    /// <summary>
    /// Demo: prewarm một prefab rồi spawn liên tục theo interval, mỗi clone tự despawn sau <see cref="_despawnDelay"/> giây.
    /// Cần đăng ký <see cref="IObjectPoolService"/> và component này ở LifetimeScope của scene.
    /// </summary>
    public class ObjectPoolDemo : MonoBehaviour
    {
        [SerializeField] private GameObject _prefab;
        [SerializeField] private int _prewarm = 5;
        [SerializeField] private float _spawnInterval = 0.5f;
        [SerializeField] private float _despawnDelay = 2f;
        [SerializeField] private float _spawnRadius = 3f;

        private IObjectPoolService _objectPool;
        private float _timer;

        [Inject]
        public void Construct(IObjectPoolService objectPool)
        {
            _objectPool = objectPool;
        }

        private void Start()
        {
            if (_prefab != null)
                _objectPool.Prewarm(_prefab, _prewarm);
        }

        private void Update()
        {
            if (_prefab == null)
                return;

            _timer -= Time.deltaTime;
            if (_timer > 0f)
                return;

            _timer = _spawnInterval;

            var position = transform.position + Random.insideUnitSphere * _spawnRadius;
            var clone = _objectPool.Spawn(_prefab, position, Quaternion.identity);

            _objectPool.Despawn(clone, _despawnDelay);
        }
    }
}
