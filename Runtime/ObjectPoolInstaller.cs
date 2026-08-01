using System.Collections.Generic;
using VContainer;
using VContainer.Unity;

namespace HungNT.ObjectPool
{
    /// <summary>Đăng ký <see cref="IObjectPoolService"/>. Gọi ở scope gốc.</summary>
    public static class ObjectPoolInstaller
    {
        /// <summary>
        /// <c>RegisterEntryPoint</c> để container tự chạy <c>Tick</c> (despawn có delay) và <c>Dispose</c>.
        /// </summary>
        /// <param name="initialPools">
        /// Pool khai báo sẵn (tuỳ chọn) — thay cho danh sách <c>[SerializeField]</c> trên component cũ.
        /// Bỏ trống thì pool được tạo lazy ở lần <c>Spawn</c> đầu tiên.
        /// </param>
        public static IContainerBuilder InstallObjectPool(
            this IContainerBuilder builder,
            IEnumerable<GameObjectPool> initialPools = null)
        {
            builder.RegisterEntryPoint<ObjectPoolService>()
                .WithParameter("initialPools", initialPools);

            return builder;
        }
    }
}
