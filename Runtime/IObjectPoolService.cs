using UnityEngine;

namespace HungNT.ObjectPool
{
    /// <summary>
    /// Service pool GameObject: thay <see cref="Object.Instantiate(Object)"/> / <see cref="Object.Destroy(Object)"/>
    /// bằng spawn/despawn tái sử dụng. Mỗi prefab có một bucket (<see cref="GameObjectPool"/>) + container riêng,
    /// tạo tự động ở lần spawn đầu tiên (mặc định scene-scoped). Pool có thể chuyển sang persistent (xuyên scene)
    /// bất cứ lúc nào qua <see cref="SetPersistent"/>.
    /// </summary>
    public interface IObjectPoolService : IService
    {
        /// <summary>Lấy một clone của <paramref name="prefab"/> tại vị trí/hướng cho trước.</summary>
        GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null);

        /// <summary>Lấy một clone của <paramref name="prefab"/> theo transform mặc định của prefab.</summary>
        GameObject Spawn(GameObject prefab, Transform parent = null);

        /// <summary>Lấy một clone và trả về component <typeparamref name="T"/> trên root của clone.</summary>
        T Spawn<T>(T prefab, Vector3 position, Quaternion rotation, Transform parent = null) where T : Component;

        /// <summary>Lấy một clone (transform mặc định) và trả về component <typeparamref name="T"/> trên root.</summary>
        T Spawn<T>(T prefab, Transform parent = null) where T : Component;

        /// <summary>Trả clone về pool. <paramref name="delay"/> &gt; 0 sẽ despawn sau số giây đó.</summary>
        void Despawn(GameObject clone, float delay = 0f);

        /// <summary>Trả clone về pool theo component. <paramref name="delay"/> &gt; 0 sẽ despawn sau số giây đó.</summary>
        void Despawn(Component clone, float delay = 0f);

        /// <summary>Tạo sẵn <paramref name="count"/> clone inactive cho <paramref name="prefab"/> (tạo pool nếu chưa có).</summary>
        void Prewarm(GameObject prefab, int count);

        /// <summary>
        /// Đặt một pool là persistent (sống xuyên scene) hay scene-scoped. Tạo pool nếu chưa có — cho phép
        /// đánh dấu persistent rồi spawn lazy về sau (không cần prewarm toàn bộ lúc vào game).
        /// </summary>
        void SetPersistent(GameObject prefab, bool persistent);

        /// <summary>Pool của <paramref name="prefab"/> có đang persistent không.</summary>
        bool IsPersistent(GameObject prefab);

        /// <summary>Huỷ bucket của một prefab: destroy mọi clone + container.</summary>
        void Clear(GameObject prefab);

        /// <summary>Huỷ toàn bộ pool và destroy mọi clone.</summary>
        void ClearAll();

        /// <summary>Số clone đang chờ (inactive) của <paramref name="prefab"/>.</summary>
        int CountInactive(GameObject prefab);

        /// <summary>Số clone đang được sử dụng (active) của <paramref name="prefab"/>.</summary>
        int CountActive(GameObject prefab);
    }
}
