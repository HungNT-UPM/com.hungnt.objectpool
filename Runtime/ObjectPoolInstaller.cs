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
        /// <param name="settings">
        /// Danh sách pool dựng sẵn ngay khi vào game. Bỏ trống thì pool tự tạo ở lần spawn đầu tiên.
        /// </param>
        public static void InstallObjectPool(this IContainerBuilder builder)
        {
            builder.RegisterEntryPoint<ObjectPoolService>();
        }
    }
}