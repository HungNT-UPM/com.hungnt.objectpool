using System.Collections.Generic;
using UnityEngine;

namespace HungNT.ObjectPool
{
    /// <summary>
    /// Dùng spawn/despawn tái sử dụng thay cho Instantiate/Destroy. Mỗi prefab có một
    /// <see cref="ObjectPool"/> + container riêng, tạo tự động ở lần spawn đầu tiên.
    /// <para>Bộ overload của <c>Spawn</c> khớp với <see cref="Object.Instantiate(Object)"/> để dùng quen tay.</para>
    /// <para>Pool mặc định sống theo scene; chuyển sang xuyên scene bằng <see cref="SetPersistent"/>.</para>
    /// </summary>
    public interface IObjectPoolService
    {
        /// <summary>Tạo sẵn <paramref name="count"/> clone inactive cho <paramref name="prefab"/> (tạo pool nếu chưa có).</summary>
        void Prewarm(GameObject prefab, int count);

        /// <summary>
        /// Tạo sẵn nhiều pool một lượt theo cấu hình có sẵn.
        /// Nguồn danh sách tuỳ ý: list trên LifetimeScope, ScriptableObject config, hay dữ liệu vừa tải về.
        /// </summary>
        void Prewarm(List<ObjectPool> pools);

        /// <summary>Lấy một clone theo transform mặc định của prefab.</summary>
        GameObject Spawn(GameObject prefab);

        /// <summary>Lấy một clone đặt dưới <paramref name="parent"/>, giữ transform local của prefab.</summary>
        GameObject Spawn(GameObject prefab, Transform parent);

        /// <summary>
        /// Lấy một clone đặt dưới <paramref name="parent"/>.
        /// <paramref name="worldPositionStays"/> = true thì giữ nguyên vị trí world hiện có.
        /// </summary>
        GameObject Spawn(GameObject prefab, Transform parent, bool worldPositionStays);

        /// <summary>Lấy một clone tại vị trí/hướng world cho trước.</summary>
        GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation);

        /// <summary>Lấy một clone tại vị trí/hướng world cho trước, đặt dưới <paramref name="parent"/>.</summary>
        GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent);

        /// <summary>Trả clone về pool. <paramref name="delay"/> &gt; 0 sẽ despawn sau số giây đó.</summary>
        void Despawn(GameObject clone, float delay = 0f);

        /// <summary>
        /// Đặt một pool là persistent (sống xuyên scene) hay scene-scoped. Tạo pool nếu chưa có — cho phép
        /// đánh dấu persistent rồi spawn lazy về sau (không cần prewarm toàn bộ lúc vào game).
        /// </summary>
        void SetPersistent(GameObject prefab, bool persistent);

        /// <summary>Pool của <paramref name="prefab"/> có đang persistent không.</summary>
        bool IsPersistent(GameObject prefab);

        /// <summary>Huỷ pool của một prefab: destroy mọi clone + container.</summary>
        void Clear(GameObject prefab);

        /// <summary>Huỷ toàn bộ pool và destroy mọi clone.</summary>
        void ClearAll();
    }
}