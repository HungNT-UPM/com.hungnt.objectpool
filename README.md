# com.hungnt.objectpool

Pool GameObject: dùng spawn/despawn tái sử dụng thay cho Instantiate/Destroy.

## Yêu cầu

`com.hungnt.core` 2.0.0 và **VContainer** (cài thủ công qua Git URL — xem README của core).

## Cài đặt vào container

```csharp
builder.InstallObjectPool();
```

Service đăng ký dạng entry point nên container tự chạy vòng xử lý despawn có delay và tự `Dispose` khi scope kết thúc.

## Sử dụng

Bộ overload của `Spawn` khớp với `Object.Instantiate` để dùng quen tay:

```csharp
public class Turret : MonoBehaviour
{
    [SerializeField] private GameObject _bulletPrefab;

    [Inject] private IObjectPoolService _objectPool;

    private void Fire()
    {
        var bullet = _objectPool.Spawn(_bulletPrefab, transform.position, transform.rotation);
        _objectPool.Despawn(bullet, delay: 3f);
    }
}
```

Pool tự tạo ở lần spawn đầu tiên nên không bắt buộc khai báo trước.

## Dựng sẵn pool

Prewarm từng prefab:

```csharp
_objectPool.Prewarm(_bulletPrefab, 20);
```

Hoặc cả danh sách cấu hình sẵn — nguồn tuỳ ý, có thể là list trên LifetimeScope, một ScriptableObject, hay dữ liệu vừa tải về:

```csharp
_objectPool.Prewarm(_prewarmPools);
```

Mỗi `ObjectPool` khai prefab, số lượng prewarm, capacity, và có sống xuyên scene hay không.

## Vòng đời

Pool mặc định thuộc scene: container của nó nằm trong scene active lúc pool được tạo, scene đó unload thì clone và container chết theo, service tự dọn tracking.

Chuyển sang xuyên scene lúc nào cũng được:

```csharp
_objectPool.SetPersistent(_bulletPrefab, true);
```

Nên pool prefab ở nơi việc **tái sử dụng** diễn ra, không phải nơi spawn lần đầu. Prefab chỉ dùng trong một màn thì để pool theo scene; prefab dùng lại qua nhiều màn (đạn, damage number, VFX chung) thì đặt persistent, nếu không sẽ prewarm lại mỗi lần load scene.

## Callback

Component trên clone implement `IPoolable` sẽ nhận `OnSpawn` / `OnDespawn` để reset trạng thái giữa các lần tái sử dụng:

```csharp
public class Bullet : MonoBehaviour, IPoolable
{
    public void OnSpawn() { }

    public void OnDespawn() { }
}
```

Danh sách `IPoolable` của mỗi clone được cache lúc tạo, nên spawn/despawn không phải duyệt lại hierarchy.

## Lưu ý

Despawn hai lần cùng một clone sẽ bị bỏ qua kèm cảnh báo, không làm hỏng pool. Despawn một object không thuộc pool nào sẽ fallback sang `Destroy`.
