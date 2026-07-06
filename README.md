# com.hungnt.objectpool

Lightweight **GameObject pooling** cho Unity. Thay `Instantiate`/`Destroy` bằng spawn/despawn tái sử dụng — giảm GC, giảm hitch khi bắn đạn, sinh VFX, spawn enemy.

- **Namespace:** `HungNT.ObjectPool`
- **Dependency:** `com.hungnt.core` (IService, ServiceLocator, DebugEx)
- **Odin:** không bắt buộc — live-view runtime trong Inspector bật khi có Odin (`#if ODIN_INSPECTOR`).
- **License:** MIT

> Implementation **clean-room** (tự viết), không phụ thuộc asset bên thứ ba nào.

## Tính năng

- Spawn/Despawn theo `GameObject` và generic `Component`.
- Despawn có **delay** (tự trả về pool sau `t` giây).
- **Prewarm** — tạo sẵn clone lúc loading.
- Callback `IPoolable` (`OnSpawn`/`OnDespawn`) cho root + children.
- **Một list pool duy nhất** trên `ObjectPoolService`: khai báo sẵn trong Inspector + pool tạo runtime tự thêm vào cùng list.
- Mỗi pool xem được: **prefab / prewarm / persistent / capacity** (config) và **container + active/inactive instances** (runtime, hiện khi play với Odin).
- **Persistent vs scene-scoped**: pool mặc định tự clear khi đổi scene; chuyển persistent (xuyên scene) bất cứ lúc nào — kể cả lazy-instance, không cần prewarm trước.

## Cài đặt

1. Gắn `ObjectPoolService` lên GameObject nằm dưới `ServiceRegister`. Service nên ở **bootstrap scene tồn tại xuyên scene** (như mọi cross-scene service). Khi `Initialize`, service tạo root `[ObjectPool] Persistent` (DontDestroyOnLoad) để neo các pool persistent.
2. Resolve ở runtime:

```csharp
var pool = ServiceLocator.Instance.Get<IObjectPoolService>();
```

## Khai báo pool trong Inspector

Field **Pools** (`List<GameObjectPool>`) trên `ObjectPoolService` — mỗi phần tử khai báo `Prefab` / `Prewarm` / `Persistent` / `Capacity`. Service tạo + cấu hình + prewarm lúc `Initialize`. Prefab chưa khai báo vẫn auto-create (scene-scoped) khi `Spawn` và được **thêm vào cùng list** đó. Khi play (có Odin), mỗi pool hiện thêm container + danh sách active/inactive để theo dõi.

## Sử dụng

```csharp
// Spawn
var bullet = pool.Spawn(bulletPrefab, muzzle.position, muzzle.rotation);

// Spawn rồi tự despawn sau 2 giây
pool.Despawn(bullet, 2f);

// Spawn theo Component, lấy luôn script trên root
var enemy = pool.Spawn(enemyPrefab, spawnPoint);   // enemyPrefab : EnemyController

// Prewarm lúc loading
pool.Prewarm(bulletPrefab, 30);
```

### Persistent (pooling xuyên scene)

```csharp
// Đánh dấu persistent trước, spawn lazy về sau — không cần prewarm toàn bộ lúc vào game.
pool.SetPersistent(coinPrefab, true);

// ... sau này, ở bất kỳ scene nào ...
var coin = pool.Spawn(coinPrefab, pos, Quaternion.identity); // sống xuyên scene khi parent = null

pool.Despawn(coin);  // về lại pool persistent, dùng tiếp ở scene khác
```

- **Persistent pool**: container DontDestroyOnLoad → clone despawned sống xuyên scene; clone active spawn với `parent = null` cũng được `DontDestroyOnLoad`. Spawn với `parent` cụ thể thì theo scene của parent.
- **Scene-scoped pool** (mặc định): khi đổi scene, clone bị clear và container tạo lại cho scene mới; entry config trong list được giữ nguyên.

### Nhận callback pool

```csharp
public class Projectile : MonoBehaviour, IPoolable
{
    public void OnSpawn()   { /* reset state, bật trail... */ }
    public void OnDespawn() { /* tắt particle, clear target... */ }
}
```

## Lưu ý

- `Despawn` một GameObject không sinh ra từ pool → log warning và fallback `Destroy`.
- `Capacity` > 0: khi pool đầy và không còn clone chờ, `Spawn` trả `null` — nhớ null-check nếu dùng capacity.
- `ClearAll()` là teardown toàn bộ (xoá cả entry trong list runtime; cấu hình serialize quay lại ở lần play sau).
- Demo: xem `Demo/ObjectPoolDemo.cs` + `Demo/PoolableLogger.cs`.
