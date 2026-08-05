using UnityEngine;

public class InstantiateEnemy : MonoBehaviour
{
    [Header("Spawn Settings")]
    [Tooltip("Enemy prefab to instantiate")]
    public GameObject enemyPrefab;

    [Tooltip("Number of enemies to spawn")]
    public int numberOfEnemies = 5;

    [Tooltip("Spawn radius from the reference position")]
    public float spawnRadius = 10f;

    [Header("Reference")]
    [Tooltip("Reference transform for spawn center. Uses this object's position if null.")]
    public Transform referencePoint;

    void Start()
    {
        SpawnEnemies();
    }

    /// <summary>
    /// Spawns n enemies at random positions within the specified radius
    /// from the reference point.
    /// </summary>
    public void SpawnEnemies()
    {
        if (enemyPrefab == null)
        {
            Debug.LogWarning("InstantiateEnemy: Enemy prefab is not assigned!");
            return;
        }

        // Use this object's position if no reference point is set
        Vector3 center = referencePoint != null ? referencePoint.position : transform.position;

        for (int i = 0; i < numberOfEnemies; i++)
        {
            // Random point inside a circle, projected on the XZ plane
            Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
            Vector3 spawnPosition = center + new Vector3(randomCircle.x, 0f, randomCircle.y);

            Instantiate(enemyPrefab, spawnPosition, Quaternion.identity);
        }

        Debug.Log($"InstantiateEnemy: Spawned {numberOfEnemies} enemies within radius {spawnRadius}.");
    }
}
