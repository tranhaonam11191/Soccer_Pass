using UnityEngine;

/// <summary>
/// Global entry point for combat VFX. It loads shared effects once from
/// Resources and delegates instance reuse to ObjectPoolManager.
/// </summary>
public sealed class VfxManager : MonoBehaviour
{
    private const string HitEffectResourcePath = "VFX/Hit_03";
    private const int HitEffectPrewarmCount = 4;
    private const int HitEffectPoolSize = 16;
    private const float HitEffectLifetime = 1.25f;

    private static VfxManager instance;
    private GameObject hitEffectPrefab;

    public static VfxManager Instance
    {
        get
        {
            if (instance == null)
                Bootstrap();

            return instance;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null)
            return;

        GameObject host = new GameObject(nameof(VfxManager));
        instance = host.AddComponent<VfxManager>();
        DontDestroyOnLoad(host);
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        LoadResources();
    }

    public GameObject PlayHit(Vector3 position, Quaternion rotation)
    {
        if (hitEffectPrefab == null)
            return null;

        return ObjectPoolManager.Instance.Spawn(
            hitEffectPrefab,
            position,
            rotation,
            HitEffectLifetime,
            HitEffectPoolSize);
    }

    private void LoadResources()
    {
        hitEffectPrefab = Resources.Load<GameObject>(HitEffectResourcePath);
        if (hitEffectPrefab == null)
        {
            Debug.LogError(
                $"[{nameof(VfxManager)}] Cannot load hit effect at Resources/{HitEffectResourcePath}.",
                this);
            return;
        }

        ObjectPoolManager.Instance.Prewarm(
            hitEffectPrefab,
            HitEffectPrewarmCount,
            HitEffectPoolSize);
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }
}
