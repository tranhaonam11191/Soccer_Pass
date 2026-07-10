using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PoolManager : Singleton<PoolManager>
{
    [SerializeField] List<GameObject> m_Prefabs;
    [SerializeField] List<int> m_PreCacheAmounts;

    Dictionary<string, List<GameObject>> m_Pool = new Dictionary<string, List<GameObject>>();

    protected override void OnAwake()
    {
        PreCache();
    }

    private void PreCache()
    {
        for (int i = 0; i < m_Prefabs.Count; i++)
        {
            var key = m_Prefabs[i].name;

            m_Pool[key] = new List<GameObject>();

            for (int j = 0; j < m_PreCacheAmounts[i]; j++)
            {
                var go = Instantiate(m_Prefabs[i], transform);

                go.name = key;
                go.SetActive(false);

                m_Pool[key].Add(go);
            }
        }
    }
    private Dictionary<string, GameObject> m_DynamicPrefabs = new Dictionary<string, GameObject>();
    
    public void RegisterPool(GameObject prefab, int cacheAmount)
    {
        if (prefab == null) return;
        string key = prefab.name;
        
        if (!m_Pool.ContainsKey(key))
        {
            m_Pool[key] = new List<GameObject>();
            
            if (!m_DynamicPrefabs.ContainsKey(key))
            {
                m_DynamicPrefabs.Add(key, prefab);
            }
            
            for (int j = 0; j < cacheAmount; j++)
            {
                var go = Instantiate(prefab, transform);
                go.name = key;
                go.SetActive(false);
                m_Pool[key].Add(go);
            }
        }
    }

    public void UnregisterPool(string key)
    {
        if (m_Pool.TryGetValue(key, out List<GameObject> poolList))
        {
            foreach (var go in poolList)
            {
                if (go != null) Destroy(go);
            }
            m_Pool.Remove(key);
        }
        
        if (m_DynamicPrefabs.ContainsKey(key))
        {
            m_DynamicPrefabs.Remove(key);
        }
    }

    public GameObject PullFromPool(string key, Transform parent)
    {
        GameObject go;

        // Found in the pool
        if (m_Pool.ContainsKey(key) && m_Pool[key].Count > 0)
        {
            go = m_Pool[key][0];
            go.SetActive(true);
            go.transform.SetParent(parent);

            m_Pool[key].RemoveAt(0);

            return go;
        }

        // Not found in the pool, get prefab
        var prefab = GetPrefab(key);
        if (prefab == null)
        {
            return null;
        }

        // then instantiate
        go = Instantiate(prefab, transform);
        go.name = key;
        go.transform.SetParent(parent);

        return go;
    }

    public T PullFromPool<T>(string key, Transform parent) where T : Component
    {
        var go = PullFromPool(key, parent);

        if (go != null)
        {
            return go.GetComponent<T>();
        }

        return null;
    }

    public void ArchiveToPool(GameObject go)
    {
        var key = go.name;

        if (m_Pool.ContainsKey(key))
        {
            go.SetActive(false);

            m_Pool[key].Add(go);

            go.transform.SetParent(transform);

            var prefab = GetPrefab(key);
            if (prefab != null)
            {
                go.transform.localScale = prefab.transform.localScale;
                go.transform.localRotation = prefab.transform.localRotation;
                go.transform.localPosition = prefab.transform.localPosition;
            }
        }
    }

    private GameObject GetPrefab(string key)
    {
        if (m_DynamicPrefabs.TryGetValue(key, out GameObject dynamicPrefab))
        {
            return dynamicPrefab;
        }

        for (int i = 0; i < m_Prefabs.Count; i++)
        {
            if (string.Compare(m_Prefabs[i].name, key) == 0)
            {
                return m_Prefabs[i];
            }
        }

        return null;
    }
}
