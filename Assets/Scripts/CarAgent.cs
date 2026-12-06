using System;
using System.Collections.Generic;
using UnityEngine;

public class CarAgent : MonoBehaviour
{
    public static readonly List<CarAgent> ActiveCars = new List<CarAgent>();

    [Header("Movement")]
    [SerializeField] private float turnSpeed = 120f;            // derajat/detik
    [SerializeField] private float waypointReachDistance = 2.5f;
    [SerializeField] private float acceleration = 6f;           // m/s^2
    [SerializeField] private float deceleration = 10f;          // m/s^2 (juga dipakai hitung jarak pengereman)
    [SerializeField] private float cornerSlowFactor = 0.45f;    // 0..1, makin kecil makin pelan di tikungan

    [Header("Zebra Cross & Queuing")]
    [SerializeField] private float stopMarginBeforeZebra = 0.6f;
    [SerializeField] private float minFollowGap = 2.0f;
    [SerializeField] private float laneCheckHalfWidth = 1.8f;

    [Header("Antre di Persimpangan")]
    [Tooltip("Jarak dari garis stop (meter) saat mobil mulai meminta izin masuk persimpangan. Harus lebih besar dari jarak pengereman")]
    [SerializeField] private float jarakMintaIzin = 20f;

    // ---- Izin persimpangan, dipakai bersama oleh semua mobil ----
    // Di dalam persimpangan hanya boleh ada mobil dari SATU arah asal pada satu waktu.
    private static int jumlahDiPersimpangan;
    private static TrafficDirection arahDiPersimpangan;
    private static readonly float[] terakhirMenunggu = new float[8];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        jumlahDiPersimpangan = 0;
        for (int i = 0; i < terakhirMenunggu.Length; i++) terakhirMenunggu[i] = -999f;
    }

    private TrafficRoute route;
    private TrafficSignalController signalController;
    private float maxSpeed = 12f;
    private float currentSpeed;
    private int currentWaypointIndex = 1;
    private bool hasPassedStopLine;
    private Vector3 approachDirectionXZ;
    private Action<CarAgent> onDespawnCallback;

    private bool punyaIzin;              // sudah dapat giliran masuk persimpangan
    private bool sudahDiDalam;           // sudah pernah berada di dalam area persimpangan

    public float FrontExtent { get; private set; } = 2.0f;
    public float BackExtent { get; private set; } = 2.0f;

    private void OnEnable()
    {
        if (!ActiveCars.Contains(this))
            ActiveCars.Add(this);
    }

    private void OnDisable()
    {
        ActiveCars.Remove(this);
        LepasIzin();
    }

    public void Initialize(TrafficRoute assignedRoute, TrafficSignalController signal, float speed, Action<CarAgent> onDespawn)
    {
        route = assignedRoute;
        signalController = signal;
        maxSpeed = speed;
        currentSpeed = speed;
        onDespawnCallback = onDespawn;
        currentWaypointIndex = 1;
        hasPassedStopLine = false;
        punyaIzin = false;
        sudahDiDalam = false;

        CalculateCarExtents();

        if (route != null && route.stopPoint != null && route.waypoints != null && route.waypoints.Length > 0)
        {
            Vector3 dir = route.stopPoint.position - route.waypoints[0].position;
            dir.y = 0f;
            approachDirectionXZ = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
        }
        else
        {
            approachDirectionXZ = transform.forward;
            approachDirectionXZ.y = 0f;
            approachDirectionXZ.Normalize();
        }
    }

    private void CalculateCarExtents()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            FrontExtent = 2.0f;
            BackExtent = 2.0f;
            return;
        }

        Bounds worldBounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            worldBounds.Encapsulate(renderers[i].bounds);
        }

        Vector3 min = worldBounds.min;
        Vector3 max = worldBounds.max;

        float maxLocalZ = float.MinValue;
        float minLocalZ = float.MaxValue;

        for (int x = 0; x <= 1; x++)
        {
            for (int y = 0; y <= 1; y++)
            {
                for (int z = 0; z <= 1; z++)
                {
                    Vector3 corner = new Vector3(
                        x == 0 ? min.x : max.x,
                        y == 0 ? min.y : max.y,
                        z == 0 ? min.z : max.z
                    );
                    Vector3 local = transform.InverseTransformPoint(corner);
                    if (local.z > maxLocalZ) maxLocalZ = local.z;
                    if (local.z < minLocalZ) minLocalZ = local.z;
                }
            }
        }

        FrontExtent = Mathf.Max(0.5f, maxLocalZ);
        BackExtent = Mathf.Max(0.5f, -minLocalZ);
    }

    private void Update()
    {
        if (route == null || !route.HasValidPath)
            return;

        if (currentWaypointIndex >= route.waypoints.Length)
        {
            Despawn();
            return;
        }

        // Pindah waypoint lebih awal supaya belokan membulat
        Transform targetWp = route.waypoints[currentWaypointIndex];
        Vector3 toTarget = targetWp.position - transform.position;
        toTarget.y = 0f;

        if (toTarget.magnitude <= waypointReachDistance)
        {
            currentWaypointIndex++;
            if (currentWaypointIndex >= route.waypoints.Length)
            {
                Despawn();
                return;
            }
            targetWp = route.waypoints[currentWaypointIndex];
            toTarget = targetWp.position - transform.position;
            toTarget.y = 0f;
        }

        if (toTarget.sqrMagnitude < 0.0001f)
            return;

        Vector3 desiredDir = toTarget.normalized;

        // Sudut antara arah hadap mobil dan arah target
        float angle = Vector3.Angle(transform.forward, desiredDir);

        // Kecepatan yang diizinkan, dikurangi saat tikungan tajam
        float allowedSpeed = ComputeAllowedSpeed();
        float cornerFactor = Mathf.Lerp(1f, cornerSlowFactor, Mathf.Clamp01(angle / 60f));
        allowedSpeed *= cornerFactor;

        // Akselerasi dan deselerasi dipisah
        float rate = (allowedSpeed > currentSpeed) ? acceleration : deceleration;
        currentSpeed = Mathf.MoveTowards(currentSpeed, allowedSpeed, rate * Time.deltaTime);

        // Makin cepat mobil, makin kecil kemampuan beloknya
        float speedRatio = maxSpeed > 0f ? currentSpeed / maxSpeed : 0f;
        float effectiveTurn = turnSpeed * Mathf.Lerp(1f, 0.6f, speedRatio);

        Quaternion targetRot = Quaternion.LookRotation(desiredDir, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, effectiveTurn * Time.deltaTime);

        // Gerak maju sesuai arah hadap mobil (bukan langsung ke waypoint)
        transform.position += transform.forward * currentSpeed * Time.deltaTime;

        CekKeluarPersimpangan();
    }

    // Kecepatan maksimum agar masih bisa berhenti dalam 'distance' meter
    // dengan deselerasi yang sama. Hasilnya pengereman mulus dan presisi.
    private float SpeedToStopWithin(float distance)
    {
        if (distance <= 0f)
            return 0f;
        return Mathf.Sqrt(2f * deceleration * distance);
    }

    private float ComputeAllowedSpeed()
    {
        float targetSpeed = maxSpeed;

        // 1. Garis stop zebra cross: harus dapat isyarat jalan DAN giliran masuk persimpangan
        if (!hasPassedStopLine && route.stopPoint != null && signalController != null)
        {
            Vector3 toStop = route.stopPoint.position - transform.position;
            toStop.y = 0f;
            float distCenterToStop = Vector3.Dot(toStop, approachDirectionXZ);

            if (distCenterToStop < -0.25f)
            {
                hasPassedStopLine = true;
            }
            else
            {
                float distBumperToStop = distCenterToStop - FrontExtent - stopMarginBeforeZebra;
                bool isyaratJalan = signalController.IsDirectionAllowed(route.originDirection);

                if (!isyaratJalan)
                {
                    // Isyarat berubah jadi stop sebelum melewati garis: kembalikan giliran
                    LepasIzin();
                }
                else if (!punyaIzin && distBumperToStop < jarakMintaIzin)
                {
                    punyaIzin = MintaIzin();
                }

                if (!isyaratJalan || !punyaIzin)
                {
                    targetSpeed = Mathf.Min(targetSpeed, SpeedToStopWithin(distBumperToStop));
                }
            }
        }

        // 2. Mobil di depan (antrian & hindari tabrakan)
        Vector3 forwardXZ = transform.forward;
        forwardXZ.y = 0f;
        if (forwardXZ.sqrMagnitude > 0.0001f)
            forwardXZ.Normalize();

        Vector3 rightXZ = new Vector3(forwardXZ.z, 0f, -forwardXZ.x);

        for (int i = 0; i < ActiveCars.Count; i++)
        {
            CarAgent other = ActiveCars[i];
            if (other == null || other == this)
                continue;

            // Abaikan mobil dari arah berlawanan (lajur sebelah)
            if (Vector3.Dot(forwardXZ, other.transform.forward) < -0.5f)
                continue;

            Vector3 toOther = other.transform.position - transform.position;
            toOther.y = 0f;

            float forwardDist = Vector3.Dot(toOther, forwardXZ);
            if (forwardDist <= 0f)
                continue;

            float lateralDist = Mathf.Abs(Vector3.Dot(toOther, rightXZ));
            if (lateralDist > laneCheckHalfWidth)
                continue;

            float bumperGap = forwardDist - FrontExtent - other.BackExtent;
            targetSpeed = Mathf.Min(targetSpeed, SpeedToStopWithin(bumperGap - minFollowGap));
        }

        return targetSpeed;
    }

    // ---------- Giliran persimpangan ----------

    private bool PersimpanganAktif =>
        signalController != null && signalController.PusatPersimpangan != null;

    private bool MintaIzin()
    {
        // Kalau pusat persimpangan belum diisi, fitur antre dimatikan (perilaku lama)
        if (!PersimpanganAktif)
            return true;

        TrafficDirection asal = route.originDirection;

        bool kosong = jumlahDiPersimpangan == 0;
        bool searah = jumlahDiPersimpangan > 0 && arahDiPersimpangan == asal;

        // Supaya adil: jangan ikut menyusul searah kalau ada arah lain yang sedang menunggu
        if (searah && AdaArahLainMenunggu(asal))
            searah = false;

        if (kosong || searah)
        {
            arahDiPersimpangan = asal;
            jumlahDiPersimpangan++;
            return true;
        }

        terakhirMenunggu[(int)asal] = Time.time;
        return false;
    }

    private static bool AdaArahLainMenunggu(TrafficDirection asal)
    {
        for (int i = 0; i < terakhirMenunggu.Length; i++)
        {
            if (i == (int)asal) continue;
            if (Time.time - terakhirMenunggu[i] < 0.25f) return true;
        }
        return false;
    }

    private void LepasIzin()
    {
        if (!punyaIzin)
            return;

        punyaIzin = false;
        if (PersimpanganAktif)
            jumlahDiPersimpangan = Mathf.Max(0, jumlahDiPersimpangan - 1);
    }

    // Giliran dilepas setelah mobil masuk lalu keluar lagi dari area persimpangan
    private void CekKeluarPersimpangan()
    {
        if (!punyaIzin || !hasPassedStopLine || !PersimpanganAktif)
            return;

        Vector3 d = transform.position - signalController.PusatPersimpangan.position;
        d.y = 0f;
        bool diDalam = d.magnitude < signalController.RadiusPersimpangan;

        if (diDalam)
            sudahDiDalam = true;
        else if (sudahDiDalam)
            LepasIzin();
    }

    private void Despawn()
    {
        ActiveCars.Remove(this);
        LepasIzin();
        onDespawnCallback?.Invoke(this);
        Destroy(gameObject);
    }
}