using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CarSpawner : MonoBehaviour
{
    [Header("Car Prefabs (Assets/Mobil/Object)")]
    [SerializeField] private GameObject[] carPrefabs;

    [Header("Scene References")]
    [SerializeField] private TrafficRoute[] routes;
    [SerializeField] private TrafficSignalController signalController;

    [Header("Spawn & Movement Settings")]
    [SerializeField] private float carSpeed = 12f;
    [SerializeField] private float respawnDelayAfterDespawn = 5f;
    [SerializeField] private float initialStaggerInterval = 1.5f;
    [SerializeField] private float spawnClearanceRadius = 8f;

    private void Start()
    {
        if (carPrefabs == null || carPrefabs.Length == 0)
        {
            Debug.LogWarning("[CarSpawner] No car prefabs assigned.");
            return;
        }

        if (routes == null || routes.Length == 0)
        {
            Debug.LogWarning("[CarSpawner] No traffic routes assigned.");
            return;
        }

        for (int i = 0; i < carPrefabs.Length; i++)
        {
            if (carPrefabs[i] != null)
            {
                StartCoroutine(CarLifecycleRoutine(carPrefabs[i], i));
            }
        }
    }

    // Mobil hanya dimunculkan saat simulasi berjalan.
    // Kalau tidak ada GameFlow di scene (misalnya scene uji), mobil tetap muncul seperti biasa.
    private bool SimulasiAktif()
    {
        return GameFlow.Instance == null || GameFlow.Instance.SimulasiBerjalan;
    }

    private IEnumerator CarLifecycleRoutine(GameObject prefab, int index)
    {
        // Tunggu sampai pemain menekan Mulai
        while (!SimulasiAktif())
        {
            yield return null;
        }

        // Jeda bergiliran dihitung sejak Mulai ditekan
        if (index > 0 && initialStaggerInterval > 0f)
        {
            yield return new WaitForSeconds(index * initialStaggerInterval);
        }

        TrafficRoute currentRoute = routes[index % routes.Length];

        while (true)
        {
            // Berhenti memunculkan mobil kalau simulasi dihentikan (pemain kembali ke pos)
            while (!SimulasiAktif())
            {
                yield return null;
            }

            if (currentRoute == null || !currentRoute.HasValidPath)
            {
                yield break;
            }

            Vector3 spawnPos = currentRoute.waypoints[0].position;

            // Wait until the spawn area is clear so cars never spawn on top of each other
            while (!IsSpawnPointClear(spawnPos))
            {
                yield return new WaitForSeconds(0.5f);
            }

            Vector3 lookDir = currentRoute.waypoints[1].position - spawnPos;
            lookDir.y = 0f;
            Quaternion spawnRot = lookDir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                : Quaternion.identity;

            GameObject carObj = Instantiate(prefab, spawnPos, spawnRot);
            CarAgent agent = carObj.GetComponent<CarAgent>();
            if (agent == null)
            {
                agent = carObj.AddComponent<CarAgent>();
            }

            bool hasDespawned = false;
            agent.Initialize(currentRoute, signalController, carSpeed, _ => { hasDespawned = true; });

            // Wait until this car reaches the end of its route and despawns
            while (!hasDespawned)
            {
                yield return null;
            }

            // Wait after despawn before spawning at a different origin and route
            yield return new WaitForSeconds(respawnDelayAfterDespawn);

            currentRoute = PickNextRoute(currentRoute);
        }
    }

    private bool IsSpawnPointClear(Vector3 spawnPos)
    {
        for (int i = 0; i < CarAgent.ActiveCars.Count; i++)
        {
            CarAgent car = CarAgent.ActiveCars[i];
            if (car != null)
            {
                Vector3 diff = car.transform.position - spawnPos;
                diff.y = 0f;
                if (diff.sqrMagnitude < spawnClearanceRadius * spawnClearanceRadius)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private TrafficRoute PickNextRoute(TrafficRoute previousRoute)
    {
        List<TrafficRoute> candidates = new List<TrafficRoute>();

        for (int i = 0; i < routes.Length; i++)
        {
            TrafficRoute r = routes[i];
            if (r != null && r.HasValidPath && r != previousRoute && r.originDirection != previousRoute.originDirection)
            {
                candidates.Add(r);
            }
        }

        if (candidates.Count == 0)
        {
            for (int i = 0; i < routes.Length; i++)
            {
                if (routes[i] != null && routes[i].HasValidPath && routes[i] != previousRoute)
                    candidates.Add(routes[i]);
            }
        }

        if (candidates.Count == 0)
            return previousRoute;

        return candidates[Random.Range(0, candidates.Count)];
    }
}