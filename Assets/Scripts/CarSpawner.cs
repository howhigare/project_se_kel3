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
    [SerializeField] private float carSpeed = 14f;
    [SerializeField] private float respawnDelayAfterDespawn = 1.2f;
    [Tooltip("Jarak waktu minimum antar spawn untuk tiap prefab")]
    [SerializeField] private float minimumSpawnInterval = 0.8f;
    [Tooltip("Jarak waktu maksimum antar spawn untuk tiap prefab")]
    [SerializeField] private float maximumSpawnInterval = 4f;
    [Tooltip("Jarak kosong di titik muncul sebelum mobil baru boleh muncul (minimal 12 m dipaksa dari kode)")]
    [SerializeField] private float spawnClearanceRadius = 12f;

    private void Start()
    {
        if (carPrefabs == null || carPrefabs.Length == 0) { Debug.LogWarning("[CarSpawner] No car prefabs assigned."); return; }
        if (routes == null || routes.Length == 0) { Debug.LogWarning("[CarSpawner] No traffic routes assigned."); return; }
        for (int i = 0; i < carPrefabs.Length; i++)
            if (carPrefabs[i] != null) StartCoroutine(CarLifecycleRoutine(carPrefabs[i], i));
    }

    [Header("Cek mobil (sementara)")]
    [SerializeField] private KeyCode tombolCekMobil = KeyCode.K;

    private void Update()
    {
        if (!Input.GetKeyDown(tombolCekMobil)) return;
        Debug.Log($"[CekMobil] ===== {CarAgent.ActiveCars.Count} mobil aktif =====");
        foreach (var car in CarAgent.ActiveCars)
        {
            if (car == null) continue;
            Debug.Log($"[CekMobil] {car.name} | asal {car.Asal} | kecepatan {car.KecepatanNyata:0.0} m/s | " +
                      $"lewat garis: {car.SudahLewatGaris} | tabrakan: {car.Crashed} | {car.AlasanBerhenti}");
        }
    }

    private bool SimulasiAktif()
    {
        return GameFlow.Instance == null || GameFlow.Instance.SimulasiBerjalan;
    }

private IEnumerator CarLifecycleRoutine(GameObject prefab, int index)
    {
        while (!SimulasiAktif()) yield return null;
        if (index > 0)
            yield return new WaitForSeconds(Random.Range(0.2f, Mathf.Max(0.25f, maximumSpawnInterval)));
        TrafficRoute currentRoute = PickRandomRoute(null);
        while (true)
        {
            while (!SimulasiAktif()) yield return null;
            currentRoute = PickRandomRoute(currentRoute);
            if (currentRoute == null || !currentRoute.HasValidPath) yield break;
            Vector3 spawnPos = currentRoute.waypoints[0].position;
            int clearanceAttempts = 0;
            while (!IsSpawnPointClear(spawnPos))
            {
                if (!SimulasiAktif()) yield break;
                yield return new WaitForSeconds(0.15f);
                currentRoute = PickRandomRoute(currentRoute);
                if (currentRoute != null && currentRoute.HasValidPath) spawnPos = currentRoute.waypoints[0].position;
                clearanceAttempts++;
                if (clearanceAttempts > 200) yield break;
            }
            Vector3 lookDir = currentRoute.waypoints[1].position - spawnPos; lookDir.y = 0f;
            Quaternion spawnRot = lookDir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(lookDir.normalized, Vector3.up) : Quaternion.identity;
            GameObject carObj = Instantiate(prefab, spawnPos, spawnRot);
            CarAgent agent = carObj.GetComponent<CarAgent>();
            if (agent == null) agent = carObj.AddComponent<CarAgent>();
            bool finished = false;
            agent.Initialize(currentRoute, signalController, carSpeed, _ => { finished = true; });
            while (!finished && SimulasiAktif()) yield return null;
            if (!SimulasiAktif()) yield break;
            float interval = Random.Range(Mathf.Max(0.1f, minimumSpawnInterval), Mathf.Max(minimumSpawnInterval, maximumSpawnInterval));
            yield return new WaitForSeconds(Mathf.Max(respawnDelayAfterDespawn, interval));
        }
    }

    private bool IsSpawnPointClear(Vector3 spawnPos)
    {
        // Minimal 12 m: kira-kira dua panjang mobil + jarak aman. Nilai lebih kecil di Inspector
        // membuat mobil baru muncul menempel di ekor antrean lalu langsung bertabrakan.
        float radius = Mathf.Max(spawnClearanceRadius, 12f);
        for (int i = 0; i < CarAgent.ActiveCars.Count; i++)
        {
            CarAgent car = CarAgent.ActiveCars[i];
            if (car != null)
            {
                Vector3 diff = car.transform.position - spawnPos;
                diff.y = 0f;
                if (diff.sqrMagnitude < radius * radius)
                    return false;
            }
        }
        return true;
    }

    private TrafficRoute PickNextRoute(TrafficRoute previousRoute) => PickRandomRoute(previousRoute);

    private TrafficRoute PickRandomRoute(TrafficRoute previousRoute)
    {
        List<TrafficRoute> candidates = new List<TrafficRoute>();
        for (int i = 0; i < routes.Length; i++)
        {
            TrafficRoute r = routes[i];
            if (r != null && r.HasValidPath && r != previousRoute) candidates.Add(r);
        }
        if (candidates.Count == 0)
            for (int i = 0; i < routes.Length; i++)
                if (routes[i] != null && routes[i].HasValidPath) candidates.Add(routes[i]);
        if (candidates.Count == 0) return null;
        int chosen = Random.Range(0, candidates.Count);
        if (candidates.Count > 1 && previousRoute != null && candidates[chosen] == previousRoute && Random.value < 0.85f)
        {
            chosen = (chosen + Random.Range(1, candidates.Count)) % candidates.Count;
        }
        return candidates[chosen];
    }
}