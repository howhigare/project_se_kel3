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

    private TrafficRoute route;
    private TrafficSignalController signalController;
    private float maxSpeed = 12f;
    private float currentSpeed;
    private int currentWaypointIndex = 1;
    private bool hasPassedStopLine;
    private Vector3 approachDirectionXZ;
    private Action<CarAgent> onDespawnCallback;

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

        // 1. Garis stop zebra cross
        if (!hasPassedStopLine && route.stopPoint != null && signalController != null)
        {
            Vector3 toStop = route.stopPoint.position - transform.position;
            toStop.y = 0f;
            float distCenterToStop = Vector3.Dot(toStop, approachDirectionXZ);

            if (distCenterToStop < -0.25f)
            {
                hasPassedStopLine = true;
            }
            else if (!signalController.IsDirectionAllowed(route.originDirection))
            {
                float distBumperToStop = distCenterToStop - FrontExtent - stopMarginBeforeZebra;
                targetSpeed = Mathf.Min(targetSpeed, SpeedToStopWithin(distBumperToStop));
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

    private void Despawn()
    {
        ActiveCars.Remove(this);
        onDespawnCallback?.Invoke(this);
        Destroy(gameObject);
    }
}