using System;
using System.Collections.Generic;
using UnityEngine;

public class CarAgent : MonoBehaviour
{
    public static readonly List<CarAgent> ActiveCars = new List<CarAgent>();
    private static CarAgent activeCrashA;
    private static CarAgent activeCrashB;
    private static bool crashPairLocked;

    public static event Action<CarAgent, CarAgent, float> Bertabrakan;
    public static event Action<CarAgent> SampaiTujuan;

    [Header("Movement")]
    [SerializeField] float turnSpeed = 120f;
    [SerializeField] float waypointReachDistance = 2.5f;
    [SerializeField] float acceleration = 8f;
    [SerializeField] float deceleration = 8f;
    [SerializeField] float cornerSlowFactor = 0.45f;

    [Header("Zebra & Following")]
    [SerializeField] float stopMarginBeforeZebra = 0.6f;
    [SerializeField] float minFollowGap = 2f;
    [SerializeField] float laneCheckHalfWidth = 1.8f;
    [SerializeField, Range(0.35f, 0.8f)] float commitPastStopFraction = 0.55f;
    [SerializeField] bool bantuanCelahAman = false;

    [Header("Crash")]
    [SerializeField] float crashRelativeSpeed = 3f;
    [SerializeField] float crashImpulseScale = 1.15f;
    [SerializeField] float speedJitter = 1.5f;
    [SerializeField] float emergencyBrakeDeceleration = 30f;


    [Header("Queue Escape & Audio")]
    [SerializeField] float batasKecepatanMenunggu = 1f;
    [SerializeField] float waktuKlaksonPertama = 7f;
    [SerializeField] float waktuKlaksonKedua = 14f;
    [SerializeField] float batasTungguMenerobos = 15f;
    [SerializeField] AudioClip audioKlakson;
    [SerializeField] AudioSource sumberAudioKlakson;

    TrafficRoute route;
    TrafficSignalController signalController;
    Rigidbody body;
    float maxSpeed, currentSpeed;
    int currentWaypointIndex = 1;
    
    bool colliderDisabledAfterExit;
bool committedPastCross, crashed, despawnNotified, menerobos;
    bool klaksonPertama, klaksonKedua;
    float waktuBerhentiPadaGaris, waktuTersangkut;
    Vector3 approachDirectionXZ;
    Action<CarAgent> onDespawnCallback;
    readonly List<Collider> bendaDiabaikan = new List<Collider>();
    Collider[] colliderSendiri;
    float jarakMobilDiDepan;
    CarAgent mobilDiDepan;
    string kontakTerakhir = "-";
    enum Alasan { Jalan, MenungguIzin, MenungguPersimpangan, Antre, Tersangkut }
    Alasan alasan = Alasan.Jalan;

    public float FrontExtent { get; private set; } = 2f;
    public float BackExtent { get; private set; } = 2f;
    public bool Crashed => crashed;
    public static bool IsCrashPairLocked => crashPairLocked;
    public bool SudahLewatGaris => committedPastCross;
    public bool Menerobos => menerobos;
    public float WaktuTunggu { get; private set; }
    public TrafficDirection Asal => route != null ? route.originDirection : default;
    public float Kecepatan => currentSpeed;
    public float KecepatanNyata => body != null ? new Vector3(body.velocity.x, 0f, body.velocity.z).magnitude : currentSpeed;
    public string AlasanBerhenti => alasan == Alasan.MenungguIzin ? $"menunggu izin (asal {Asal})" : alasan == Alasan.MenungguPersimpangan ? "menunggu persimpangan kosong" : alasan == Alasan.Antre ? $"antre di belakang {mobilDiDepan?.name} (jarak {jarakMobilDiDepan:0.0} m)" : alasan == Alasan.Tersangkut ? "TERSANGKUT: " + kontakTerakhir : "jalan";

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        colliderSendiri = GetComponentsInChildren<Collider>();
        PastikanAudio();
    }
    void OnEnable() { if (!ActiveCars.Contains(this)) ActiveCars.Add(this); }
    void OnDisable() { if (colliderDisabledAfterExit) SetCarCollidersEnabled(true); ActiveCars.Remove(this); if (activeCrashA == this) activeCrashA = null; if (activeCrashB == this) activeCrashB = null; if (activeCrashA == null || activeCrashB == null) { activeCrashA = null; activeCrashB = null; crashPairLocked = false; } }

    void PastikanAudio()
    {
        if (sumberAudioKlakson == null) sumberAudioKlakson = GetComponent<AudioSource>();
        if (sumberAudioKlakson == null) sumberAudioKlakson = gameObject.AddComponent<AudioSource>();
        sumberAudioKlakson.playOnAwake = false;
        sumberAudioKlakson.spatialBlend = 1f;
    }
    void BunyikanKlakson()
    {
        if (sumberAudioKlakson == null) return;
        if (audioKlakson != null)
            sumberAudioKlakson.PlayOneShot(audioKlakson);
        else if (sumberAudioKlakson.clip != null)
            sumberAudioKlakson.Play();
    }

    public void Initialize(TrafficRoute assignedRoute, TrafficSignalController signal, float speed, Action<CarAgent> onDespawn)
    {
        route = assignedRoute; signalController = signal;
        maxSpeed = Mathf.Max(1f, speed + (speedJitter > 0f ? UnityEngine.Random.Range(-speedJitter, speedJitter) : 0f));
        currentSpeed = maxSpeed; onDespawnCallback = onDespawn; currentWaypointIndex = 1;
        committedPastCross = crashed = despawnNotified = menerobos = false;
        colliderDisabledAfterExit = false;
        klaksonPertama = klaksonKedua = false; waktuBerhentiPadaGaris = WaktuTunggu = waktuTersangkut = 0f;
        mobilDiDepan = null; alasan = Alasan.Jalan; PastikanAudio(); PulihkanBendaDiabaikan();
        body = GetComponent<Rigidbody>();
        if (body != null)
        {
                        body.isKinematic = false; body.useGravity = false; body.drag = 0f; body.angularDrag = 0.05f;
            body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate; body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        }
        
        SetCarCollidersEnabled(true);
CalculateCarExtents();
        approachDirectionXZ = transform.forward; approachDirectionXZ.y = 0f; approachDirectionXZ.Normalize();
        if (route != null && route.stopPoint != null && route.waypoints != null && route.waypoints.Length > 0)
        {
            Vector3 d = route.stopPoint.position - route.waypoints[0].position; d.y = 0f;
            if (d.sqrMagnitude > 0.001f) approachDirectionXZ = d.normalized;
        }
        if (route != null && route.HasValidPath) currentSpeed = Mathf.Min(maxSpeed, ComputeAllowedSpeed());
    }

    void CalculateCarExtents()
    {
        var renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { FrontExtent = BackExtent = 2f; return; }
        Bounds b = renderers[0].bounds; for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        float front = float.MinValue, back = float.MaxValue;
        for (int x = 0; x <= 1; x++) for (int y = 0; y <= 1; y++) for (int z = 0; z <= 1; z++)
        { Vector3 c = new Vector3(x == 0 ? b.min.x : b.max.x, y == 0 ? b.min.y : b.max.y, z == 0 ? b.min.z : b.max.z); float localZ = transform.InverseTransformPoint(c).z; front = Mathf.Max(front, localZ); back = Mathf.Min(back, localZ); }
        FrontExtent = Mathf.Max(0.5f, front); BackExtent = Mathf.Max(0.5f, -back);
    }

    void FixedUpdate()
    {
        
        if (!crashed && route != null && route.HasValidPath) UpdateDestinationCrossingColliderState();
if (crashed || route == null || !route.HasValidPath) return;
        if (crashPairLocked)
        {
            float brakeRate = Mathf.Max(deceleration * 3.5f, emergencyBrakeDeceleration);
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeRate * Time.fixedDeltaTime);
            Vector3 fwd = transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude > 0.0001f) fwd.Normalize();
            if (body != null && !body.isKinematic)
            {
                body.velocity = new Vector3(fwd.x * currentSpeed, 0f, fwd.z * currentSpeed);
                body.angularVelocity = Vector3.zero;
            }
            else transform.position += fwd * currentSpeed * Time.fixedDeltaTime;
            return;
        }

        if (currentWaypointIndex >= route.waypoints.Length) { SelesaiRute(); return; }
        Transform wp = route.waypoints[currentWaypointIndex]; Vector3 delta = wp.position - transform.position; delta.y = 0f;
        if (delta.magnitude <= waypointReachDistance) { currentWaypointIndex++; if (currentWaypointIndex >= route.waypoints.Length) { SelesaiRute(); return; } wp = route.waypoints[currentWaypointIndex]; delta = wp.position - transform.position; delta.y = 0f; }
        if (delta.sqrMagnitude < 0.0001f) return;
        Vector3 desired = delta.normalized; float angle = Vector3.Angle(transform.forward, desired); float allowed = ComputeAllowedSpeed();
        bool menungguIzin = !menerobos && !committedPastCross && alasan == Alasan.MenungguIzin && allowed < batasKecepatanMenunggu;
        if (menungguIzin)
        {
            waktuBerhentiPadaGaris += Time.fixedDeltaTime; WaktuTunggu += Time.fixedDeltaTime;
            if (!klaksonPertama && waktuBerhentiPadaGaris >= waktuKlaksonPertama) { BunyikanKlakson(); klaksonPertama = true; }
            if (!klaksonKedua && waktuBerhentiPadaGaris >= waktuKlaksonKedua) { BunyikanKlakson(); klaksonKedua = true; }
            if (waktuBerhentiPadaGaris >= batasTungguMenerobos)
            {
                menerobos = true;
                signalController?.TandaiJalurMenerobos(Asal);
                Debug.LogWarning($"[CarAgent] {name} menerobos setelah {waktuBerhentiPadaGaris:0.0} detik.");
                allowed = maxSpeed;
            }
        }
        else if (!menerobos && !committedPastCross) { waktuBerhentiPadaGaris = 0f; klaksonPertama = klaksonKedua = false; }
        allowed *= Mathf.Lerp(1f, cornerSlowFactor, Mathf.Clamp01(angle / 60f)); allowed = Mathf.Clamp(allowed, 0f, maxSpeed);
        float rate = allowed > currentSpeed ? acceleration : (alasan == Alasan.Antre && mobilDiDepan != null && jarakMobilDiDepan < minFollowGap * 1.25f ? Mathf.Max(deceleration * 2.5f, emergencyBrakeDeceleration) : deceleration);
        currentSpeed = Mathf.MoveTowards(currentSpeed, allowed, rate * Time.fixedDeltaTime);
        Quaternion target = Quaternion.LookRotation(desired, Vector3.up); Quaternion rotation = Quaternion.RotateTowards(body != null ? body.rotation : transform.rotation, target, turnSpeed * Time.fixedDeltaTime); Vector3 forward = rotation * Vector3.forward;
        if (body != null && !body.isKinematic) { body.MoveRotation(rotation); body.velocity = new Vector3(forward.x * currentSpeed, 0f, forward.z * currentSpeed); }
        else transform.SetPositionAndRotation(transform.position + forward * currentSpeed * Time.fixedDeltaTime, rotation);
    }

        Vector3 ArahPerjalanan()
    {
        if (route != null && route.waypoints != null && currentWaypointIndex < route.waypoints.Length && route.waypoints[currentWaypointIndex] != null)
        {
            Vector3 d = route.waypoints[currentWaypointIndex].position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.001f) return d.normalized;
        }
        Vector3 f = transform.forward;
        f.y = 0f;
        return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
    }

    bool SatuArusDengan(CarAgent other)
    {
        if (other == null || route == null || other.route == null) return false;
        return route.destinationDirection == other.route.destinationDirection && Vector3.Dot(ArahPerjalanan(), other.ArahPerjalanan()) > 0.45f;
    }

float SpeedToStopWithin(float distance) => distance <= 0f ? 0f : Mathf.Sqrt(2f * deceleration * distance);
float ComputeAllowedSpeed()
    {
        alasan = Alasan.Jalan; mobilDiDepan = null; if (committedPastCross) return maxSpeed; float target = maxSpeed;
        if (crashPairLocked) return 0f;

        bool jalurMenerobos = menerobos || (signalController != null && signalController.IsDirectionTerobos(Asal));
        if (!jalurMenerobos && route.stopPoint != null && signalController != null)
        {
            Vector3 toStop = route.stopPoint.position - transform.position; toStop.y = 0f; float centerToStop = Vector3.Dot(toStop, approachDirectionXZ); float bumperGap = centerToStop - FrontExtent - stopMarginBeforeZebra; float crossed = Vector3.Dot(transform.position - route.stopPoint.position, approachDirectionXZ) + FrontExtent;
            if (crossed >= (FrontExtent + BackExtent) * commitPastStopFraction) { committedPastCross = true; return maxSpeed; }
            bool notAllowed = !signalController.IsDirectionAllowed(route.originDirection); bool occupied = bantuanCelahAman && AdaMobilArahLainDiPersimpangan();
            if (notAllowed || occupied) { target = Mathf.Min(target, SpeedToStopWithin(bumperGap)); alasan = notAllowed ? Alasan.MenungguIzin : Alasan.MenungguPersimpangan; }
        }

        // Follow the route tangent rather than the car's rotating body heading. Extend the
        // detection range to cover braking distance so newly merged cars are seen early.
        Vector3 fwd = ArahPerjalanan();
        if (fwd.sqrMagnitude < 0.001f) fwd = transform.forward;
        fwd.y = 0f; fwd.Normalize();
        Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
        foreach (CarAgent other in ActiveCars)
        {
            if (other == null || other == this || other.crashed || other.route == null) continue;
            Vector3 otherFwd = other.ArahPerjalanan();
            otherFwd.y = 0f;
            if (otherFwd.sqrMagnitude < 0.001f) continue;
            otherFwd.Normalize();
            // Same destination lane and compatible travel direction, including cars merging
            // from different origins onto the same final lane.
            bool sameFlow = route.destinationDirection == other.route.destinationDirection && Vector3.Dot(fwd, otherFwd) > 0.25f;
            if (!sameFlow && Vector3.Dot(fwd, otherFwd) < 0.55f) continue;
            Vector3 toOther = other.transform.position - transform.position; toOther.y = 0f;
            float ahead = Vector3.Dot(toOther, fwd);
            if (ahead <= 0f) continue;
            float lateral = Mathf.Abs(Vector3.Dot(toOther, right));
            float lateralLimit = sameFlow ? laneCheckHalfWidth * 1.75f : laneCheckHalfWidth;
            if (lateral > lateralLimit) continue;
            float gap = ahead - FrontExtent - other.BackExtent;
            // Keep a time headway as well as a minimum spatial gap; account for closing speed.
            float closingSpeed = Mathf.Max(0f, currentSpeed - other.KecepatanNyata);
            float safetyGap = minFollowGap + currentSpeed * 0.8f + closingSpeed * 0.6f;
            float limit = SpeedToStopWithin(gap - safetyGap);
            if (limit < target) { target = limit; alasan = Alasan.Antre; mobilDiDepan = other; jarakMobilDiDepan = gap; }
        }
        return target;
    }
    
    void SetCarCollidersEnabled(bool enabled)
    {
        if (colliderSendiri == null) return;
        foreach (Collider c in colliderSendiri)
            if (c != null && !c.isTrigger) c.enabled = enabled;
    }

    void UpdateDestinationCrossingColliderState()
    {
        if (colliderDisabledAfterExit || route == null || !route.HasValidPath || route.destinationCrossingPoint == null || currentWaypointIndex < route.waypoints.Length - 1)
            return;
        Vector3 exitDirection = route.GetDestinationExitDirection();
        if (exitDirection.sqrMagnitude < 0.001f) return;
        Vector3 fromCrossing = transform.position - route.destinationCrossingPoint.position;
        fromCrossing.y = 0f;
        float crossingPlaneDistance = Vector3.Dot(fromCrossing, exitDirection);
        float rearClearance = crossingPlaneDistance - BackExtent;
        float crossingHalfWidth = Mathf.Max(BackExtent, laneCheckHalfWidth);
        bool clearedCrossing = rearClearance > 0f && Mathf.Abs(crossingPlaneDistance) <= crossingHalfWidth + BackExtent;
        if (clearedCrossing)
        {
            SetCarCollidersEnabled(false);
            colliderDisabledAfterExit = true;
        }
    }
bool DiDalamPersimpangan()
    {
        if (signalController == null || signalController.PusatPersimpangan == null) return true;
        Vector3 d = transform.position - signalController.PusatPersimpangan.position;
        d.y = 0f;
        return d.magnitude <= signalController.RadiusPersimpangan;
    }
    bool AdaMobilArahLainDiPersimpangan()
    {
        if (signalController == null || signalController.PusatPersimpangan == null) return false; Vector3 center = signalController.PusatPersimpangan.position;
        foreach (CarAgent other in ActiveCars) { if (other == null || other == this || other.crashed || other.route == null || other.Asal == Asal) continue; Vector3 d = other.transform.position - center; d.y = 0f; if (d.magnitude < signalController.RadiusPersimpangan) return true; }
        return false;
    }
    void AbaikanBenda(Collider benda) { if (benda == null || bendaDiabaikan.Contains(benda)) return; foreach (var c in colliderSendiri) if (c != null && !c.isTrigger) Physics.IgnoreCollision(c, benda, true); bendaDiabaikan.Add(benda); }
    void PulihkanBendaDiabaikan() { foreach (var benda in bendaDiabaikan) if (benda != null) foreach (var c in colliderSendiri) if (c != null && !c.isTrigger) Physics.IgnoreCollision(c, benda, false); bendaDiabaikan.Clear(); }
    void OnCollisionStay(Collision collision)
    {
        if (crashed || collision == null) return;
        CarAgent other = collision.gameObject.GetComponentInParent<CarAgent>();
        if (crashPairLocked || other == null) { AbaikanBenda(collision.collider); return; }
        if (other != this && SatuArusDengan(other) &&
            Vector3.Dot(ArahPerjalanan(), other.ArahPerjalanan()) > 0.25f &&
            !DiDalamPersimpangan() && !other.DiDalamPersimpangan())
            AbaikanBenda(collision.collider);
    }
void OnCollisionEnter(Collision collision)
    {
        if (collision == null || collision.collider == null || crashed) return;
        if (crashPairLocked) { AbaikanBenda(collision.collider); return; }
        kontakTerakhir = collision.collider.name;
        CarAgent other = collision.gameObject.GetComponentInParent<CarAgent>();
        if (other == null || other == this || other.crashed) { if (other == null) AbaikanBenda(collision.collider); return; }
        bool searah = SatuArusDengan(other);
        // Treat contact in a shared outbound flow as non-crash, including the merge tail
        // just outside the nominal intersection radius. Followers should already brake.
        if (searah && Vector3.Dot(ArahPerjalanan(), other.ArahPerjalanan()) > 0.25f &&
            !DiDalamPersimpangan() && !other.DiDalamPersimpangan())
        {
            AbaikanBenda(collision.collider);
            return;
        }

        if ((activeCrashA != null && activeCrashA != other) || (activeCrashB != null && activeCrashB != other)) return;
        float impact = collision.relativeVelocity.magnitude;
        if (impact < crashRelativeSpeed) return;
        crashPairLocked = true; activeCrashA = this; activeCrashB = other;
        crashed = true; other.crashed = true; currentSpeed = 0f; other.currentSpeed = 0f;
        PulihkanBendaDiabaikan(); other.PulihkanBendaDiabaikan();
        ApplyNaturalCrashResponse(this, other, collision, impact);
        Bertabrakan?.Invoke(this, other, impact);
        GetComponent<CarCrashEffects>()?.TriggerCrash(impact);
        other.GetComponent<CarCrashEffects>()?.TriggerCrash(impact);
    }

    private static void ApplyNaturalCrashResponse(CarAgent first, CarAgent second, Collision collision, float impact)
    {
        Vector3 normal = collision.contactCount > 0 ? collision.GetContact(0).normal : (first.transform.position - second.transform.position).normalized;
        normal.y = 0f; if (normal.sqrMagnitude < 0.001f) normal = first.transform.forward; normal.Normalize();
        Vector3 tangent = Vector3.ProjectOnPlane(first.transform.forward, normal).normalized;
        if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.Cross(Vector3.up, normal).normalized;
        ApplyCrashBody(first, -normal, tangent, impact); ApplyCrashBody(second, normal, tangent, impact);
    }

    private static void ApplyCrashBody(CarAgent car, Vector3 away, Vector3 tangent, float impact)
    {
        if (car.body == null) return;
        car.body.isKinematic = false; car.body.useGravity = false;
        car.body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        Vector3 velocity = new Vector3(car.body.velocity.x, 0f, car.body.velocity.z);
        car.body.velocity = velocity * 0.22f + tangent * Mathf.Clamp(Vector3.Dot(velocity, tangent) * 0.10f, -1.5f, 1.5f) + away * Mathf.Clamp(impact * 0.18f, 0.35f, 2.2f);
                car.body.drag = 2.8f;
        car.body.angularDrag = 4f;
        car.body.angularVelocity = Vector3.up * Mathf.Clamp(Vector3.Dot(velocity, tangent) * 0.12f, -1.4f, 1.4f);
    }
    void SelesaiRute() { if (!despawnNotified) SampaiTujuan?.Invoke(this); Despawn(); }
    public void NotifyCrashDespawn() { if (despawnNotified) return; despawnNotified = true; ActiveCars.Remove(this); onDespawnCallback?.Invoke(this); }
    void Despawn() { NotifyCrashDespawn(); Destroy(gameObject); }
    public void HapusDariJalan() { Despawn(); }
    public static void HapusSemua() { foreach (var c in new List<CarAgent>(ActiveCars)) if (c != null) c.HapusDariJalan(); ActiveCars.Clear(); activeCrashA = null; activeCrashB = null; crashPairLocked = false; }
}