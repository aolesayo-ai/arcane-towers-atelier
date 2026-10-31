using UnityEngine;

public class UnitSpawner : MonoBehaviour
{
    [Header("Список юнітів для спавну")]
    public GameObject[] unitPrefabs;
    public Transform spawnPoint;
    public float spawnInterval = 4f;

    private float timer = 0f;
    private int currentSpawnIndex = 0;
    private bool hasSpawnedAll = false; // Прапорець, щоб зупинити спавн після першої хвилі

    void Update()
    {
        // Якщо вже випустили всю четвірку — нічого не робимо (зупиняємось)
        if (hasSpawnedAll || unitPrefabs == null || unitPrefabs.Length == 0) return;

        timer += Time.deltaTime;

        if (timer >= spawnInterval)
        {
            SpawnNextUnit();
            timer = 0f;
        }
    }

    void SpawnNextUnit()
    {
        if (currentSpawnIndex < unitPrefabs.Length)
        {
            GameObject prefabToSpawn = unitPrefabs[currentSpawnIndex];

            if (prefabToSpawn != null)
            {
                Transform point = spawnPoint != null ? spawnPoint : transform;
                Instantiate(prefabToSpawn, point.position, point.rotation);
            }

            currentSpawnIndex++;
        }

        // КОЛИ ВИПУСТИЛИ ВСІХ 4 — ЗУПИНЯЄМО СПАВН НАЗАВЖДИ
        if (currentSpawnIndex >= unitPrefabs.Length)
        {
            hasSpawnedAll = true;
        }
    }
}