using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// Runtime pool shared by all prefab instances. Pools are created lazily and
/// survive scene changes, so callers only need a prefab reference.
/// </summary>
public sealed class ObjectPoolManager : MonoBehaviour
{
    private const int DefaultMaximumSize = 32;

    private static ObjectPoolManager instance;
    private readonly Dictionary<GameObject, PrefabPool> pools =
        new Dictionary<GameObject, PrefabPool>();

    public static ObjectPoolManager Instance
    {
        get
        {
            if (instance != null)
                return instance;

            GameObject host = new GameObject(nameof(ObjectPoolManager));
            instance = host.AddComponent<ObjectPoolManager>();
            DontDestroyOnLoad(host);
            return instance;
        }
    }

    public void Prewarm(GameObject prefab, int count, int maximumSize = DefaultMaximumSize)
    {
        if (prefab == null || count <= 0)
            return;

        GetOrCreatePool(prefab, maximumSize).Prewarm(count);
    }

    public GameObject Spawn(
        GameObject prefab,
        Vector3 position,
        Quaternion rotation,
        float autoReturnDelay = -1f,
        int maximumSize = DefaultMaximumSize)
    {
        if (prefab == null)
            return null;

        PooledObject pooledObject = GetOrCreatePool(prefab, maximumSize).Spawn(position, rotation);
        if (pooledObject == null)
            return null;

        if (autoReturnDelay >= 0f)
            pooledObject.ScheduleReturn(autoReturnDelay);

        return pooledObject.gameObject;
    }

    public static bool Despawn(GameObject instanceToReturn)
    {
        if (instanceToReturn == null ||
            !instanceToReturn.TryGetComponent(out PooledObject pooledObject))
        {
            return false;
        }

        pooledObject.ReturnNow();
        return true;
    }

    private PrefabPool GetOrCreatePool(GameObject prefab, int maximumSize)
    {
        if (pools.TryGetValue(prefab, out PrefabPool pool))
            return pool;

        pool = new PrefabPool(prefab, transform, Mathf.Max(1, maximumSize));
        pools[prefab] = pool;
        return pool;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;

        pools.Clear();
    }

    private sealed class PrefabPool
    {
        public GameObject Prefab { get; }

        private readonly Stack<PooledObject> available = new Stack<PooledObject>();
        private readonly Transform root;
        private readonly int maximumSize;
        private int createdCount;

        public PrefabPool(GameObject prefab, Transform managerRoot, int maximumSize)
        {
            Prefab = prefab;
            this.maximumSize = maximumSize;

            GameObject poolRoot = new GameObject($"{prefab.name} Pool");
            root = poolRoot.transform;
            root.SetParent(managerRoot, false);
        }

        public void Prewarm(int count)
        {
            int targetCount = Mathf.Min(count, maximumSize);
            while (createdCount < targetCount)
            {
                PooledObject item = Create();
                item.gameObject.SetActive(false);
                available.Push(item);
            }
        }

        public PooledObject Spawn(Vector3 position, Quaternion rotation)
        {
            PooledObject item = null;
            while (available.Count > 0 && item == null)
                item = available.Pop();

            if (item == null)
            {
                if (createdCount >= maximumSize)
                    return null;

                item = Create();
            }

            item.Activate(position, rotation);
            return item;
        }

        public void Return(PooledObject item)
        {
            if (item == null || !item.IsOwnedBy(this) || !item.gameObject.activeSelf)
                return;

            item.Deactivate(root);
            available.Push(item);
        }

        private PooledObject Create()
        {
            GameObject instance = Object.Instantiate(Prefab, root);
            instance.name = Prefab.name;
            PooledObject item = instance.GetComponent<PooledObject>();
            if (item == null)
                item = instance.AddComponent<PooledObject>();

            item.Initialize(this, Return);
            createdCount++;
            return item;
        }
    }
}

/// <summary>Runtime marker responsible for returning one instance to its pool.</summary>
internal sealed class PooledObject : MonoBehaviour
{
    private object owner;
    private System.Action<PooledObject> returnAction;
    private ParticleSystem[] particleSystems;
    private Tween returnTween;

    public void Initialize(object newOwner, System.Action<PooledObject> newReturnAction)
    {
        owner = newOwner;
        returnAction = newReturnAction;
        particleSystems = GetComponentsInChildren<ParticleSystem>(true);
    }

    public bool IsOwnedBy(object expectedOwner)
    {
        return ReferenceEquals(owner, expectedOwner);
    }

    public void Activate(Vector3 position, Quaternion rotation)
    {
        KillReturnTween();
        transform.SetParent(null, false);
        transform.SetPositionAndRotation(position, rotation);
        gameObject.SetActive(true);

        for (int i = 0; i < particleSystems.Length; i++)
        {
            particleSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particleSystems[i].Play(true);
        }
    }

    public void ScheduleReturn(float delay)
    {
        KillReturnTween();
        Tween tween = DOVirtual.DelayedCall(Mathf.Max(0f, delay), ReturnNow, false)
            .SetTarget(this);
        returnTween = tween;
    }

    public void ReturnNow()
    {
        returnAction?.Invoke(this);
    }

    public void Deactivate(Transform poolRoot)
    {
        KillReturnTween();

        for (int i = 0; i < particleSystems.Length; i++)
            particleSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        transform.SetParent(poolRoot, false);
        gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        KillReturnTween();
    }

    private void KillReturnTween()
    {
        Tween tween = returnTween;
        returnTween = null;

        if (tween != null && tween.IsActive())
            tween.Kill(false);
    }
}
