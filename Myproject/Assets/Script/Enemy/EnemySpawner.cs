using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemySpawner : MonoBehaviour
{
    [SerializeField] Enemy[] enemys;

    [SerializeField] Transform[] enemySpawnPoints;

    int enemyCount = 20; 

    int enemyIdCounter = 0;

    // Start is called before the first frame update
    void Start()
    {
        SpawnEnemy(enemySpawnPoints);
    }

    void SpawnEnemy(Transform[] spawnPoints, float radius = 30f)
    {
        for (int i = 0; i < enemyCount; i++)
        {
            Transform randomPoint = spawnPoints[Random.Range(0, spawnPoints.Length)];

            Vector3 randomSpawnPoint = randomPoint.position + Random.insideUnitSphere * radius;

            randomSpawnPoint.y = randomPoint.position.y;

            Enemy newEnemy = Instantiate(enemys[Random.Range(0, enemys.Length)], randomSpawnPoint, randomPoint.rotation);
            newEnemy.EnemyID = enemyIdCounter++;
        }
        return;
    }
}