namespace HungNT.ObjectPool
{
    /// <summary>
    /// Implement trên component của prefab pooled để nhận callback khi clone được spawn/despawn.
    /// <see cref="IObjectPoolService"/> tự gọi cho mọi component (root + children) implement interface này.
    /// </summary>
    public interface IPoolable
    {
        /// <summary>Gọi mỗi khi clone được lấy ra khỏi pool (đã active, đã đặt transform).</summary>
        void OnSpawn();

        /// <summary>Gọi ngay trước khi clone được trả về pool (trước khi deactivate).</summary>
        void OnDespawn();
    }
}
