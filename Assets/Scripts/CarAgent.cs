using System;
using System.Collections.Generic;
using UnityEngine;

// Mobil yang mengikuti rute, berhenti di garis stop sesuai izin dari TrafficSignalController,
// menjaga jarak dengan mobil di depannya, dan bisa bertabrakan (Rigidbody sungguhan).
// Tabrakan dilaporkan lewat event Bertabrakan supaya bisa dicatat sebagai pelanggaran.
public class CarAgent : MonoBehaviour
{
    public static readonly List<CarAgent> ActiveCars = new List<CarAgent>();

    // Dipakai SkorSimulasi untuk mencatat hasil
    public static event Action<CarAgent, CarAgent, float> Bertabrakan;   // (mobil ini, mobil lain, kecepatan benturan)
    public static event Action<CarAgent> SampaiTujuan;

    [Header("Movement")]
    [SerializeField] float turnSpeed = 120f;
    [SerializeField] float waypointReachDistance = 2.5f;
    [SerializeField] float acceleration = 8f;
    [Tooltip("Perlambatan saat mengerem (m/s^2). 7-8 terasa halus, di atas 12 terasa seperti rem mendadak.")]
    [SerializeField] float deceleration = 8f;
    [SerializeField] float cornerSlowFactor = 0.45f;

    [Header("Zebra & Following")]
    [SerializeField] float stopMarginBeforeZebra = 0.6f;
    [SerializeField] float minFollowGap = 2f;
    [SerializeField] float laneCheckHalfWidth = 1.8f;
    [SerializeField, Range(0.35f, 0.8f)] float commitPastStopFraction = 0.55f;

    [Header("Bantuan celah aman (opsional)")]
    [Tooltip("Kalau dicentang, mobil menunggu sampai persimpangan kosong dari mobil arah lain sebelum masuk. " +
             "Biarkan mati supaya tabrakan tetap bisa terjadi akibat aba-aba yang salah.")]
    [SerializeField] bool bantuanCelahAman = false;

    [Header("Crash")]
    [Tooltip("Kecepatan benturan minimum (m/s) supaya dihitung sebagai tabrakan")]
    [SerializeField] float crashRelativeSpeed = 3f;
    [SerializeField] float crashImpulseScale = 1.15f;
    [Tooltip("Variasi kecepatan antar mobil (m/s). Ditentukan sekali saat mobil muncul, bukan tiap frame.")]
    [SerializeField] float speedJitter = 1.5f;

    [Header("Waktu tunggu")]
    [Tooltip("Di bawah kecepatan ini (m/s) mobil dianggap sedang menunggu")]
    [SerializeField] float batasKecepatanMenunggu = 1f;

    TrafficRoute route;
    TrafficSignalController signalController;
    Rigidbody body;
    float maxSpeed, currentSpeed;
    int currentWaypointIndex = 1;
    bool committedPastCross, crashed, despawnNotified;
    Vector3 approachDirectionXZ;
    Action<CarAgent> onDespawnCallback;

    public float FrontExtent { get; private set; } = 2f;
    public float BackExtent { get; private set; } = 2f;
    public bool Crashed => crashed;
    public bool SudahLewatGaris => committedPastCross;
    public float WaktuTunggu { get; private set; }
    public TrafficDirection Asal => route != null ? route.originDirection : default;

    // Untuk mengecek kenapa mobil berhenti (tekan K saat Play, lihat Console)
    public float Kecepatan => currentSpeed;
    public float KecepatanNyata => body != null ? new Vector3(body.velocity.x, 0f, body.velocity.z).magnitude : currentSpeed;
    enum Alasan { Jalan, MenungguIzin, MenungguPersimpangan, Antre, Tersangkut }
    Alasan alasan = Alasan.Jalan;
    CarAgent mobilDiDepan;
    float jarakMobilDiDepan;
    string kontakTerakhir = "-";
    float waktuTersangkut;

    // Selama berjalan normal, mobil hanya bertumbukan dengan mobil lain. Benda lain (jalan, zebra, trotoar)
    // diabaikan supaya mobil tidak tersangkut di sambungan collider. Setelah tabrakan, diaktifkan lagi
    // supaya bangkainya mendarat di jalan.
    readonly List<Collider> bendaDiabaikan = new List<Collider>();
    Collider[] colliderSendiri;

    public string AlasanBerhenti
    {
        get
        {
            switch (alasan)
            {
                case Alasan.MenungguIzin: return $"menunggu izin (asal {Asal})";
                case Alasan.MenungguPersimpangan: return "menunggu persimpangan kosong (bantuan celah aman)";
                case Alasan.Antre:
                    return mobilDiDepan != null
                        ? $"antre di belakang {mobilDiDepan.name} (jarak {jarakMobilDiDepan:0.0} m)"
                        : "antre";
                case Alasan.Tersangkut: return "TERSANGKUT benda fisik, kontak terakhir: " + kontakTerakhir;
                default: return "jalan";
            }
        }
    }

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        colliderSendiri = GetComponentsInChildren<Collider>();
    }

    void AbaikanBenda(Collider benda)
    {
        if (benda == null || bendaDiabaikan.Contains(benda)) return;
        if (colliderSendiri == null) colliderSendiri = GetComponentsInChildren<Collider>();
        foreach (var c in colliderSendiri)
            if (c != null && !c.isTrigger) Physics.IgnoreCollision(c, benda, true);
        bendaDiabaikan.Add(benda);
    }

    void PulihkanBendaDiabaikan()
    {
        if (colliderSendiri == null) return;
        foreach (var benda in bendaDiabaikan)
        {
            if (benda == null) continue;
            foreach (var c in colliderSendiri)
                if (c != null && !c.isTrigger) Physics.IgnoreCollision(c, benda, false);
        }
        bendaDiabaikan.Clear();
    }

    // Senggolan dengan benda bukan mobil selama masih berjalan normal: catat namanya lalu abaikan
    bool TanganiBendaBukanMobil(Collision collision)
    {
        if (collision == null || collision.collider == null) return false;
        if (collision.gameObject.GetComponentInParent<CarAgent>() != null) return false;
        if (!crashed) AbaikanBenda(collision.collider);
        return true;
    }

    void OnCollisionStay(Collision collision)
    {
        if (!crashed) TanganiBendaBukanMobil(collision);
    }
    void OnEnable() { if (!ActiveCars.Contains(this)) ActiveCars.Add(this); }
    void OnDisable() { ActiveCars.Remove(this); }

    public void Initialize(TrafficRoute assignedRoute, TrafficSignalController signal, float speed, Action<CarAgent> onDespawn)
    {
        // Tiap mobil dapat kecepatan sendiri yang tetap, supaya tidak "ngerem-ngegas" tiap frame
        float variasi = speedJitter > 0f ? UnityEngine.Random.Range(-speedJitter, speedJitter) : 0f;
        route = assignedRoute; signalController = signal;
        maxSpeed = Mathf.Max(1f, speed + variasi); currentSpeed = maxSpeed;
        PulihkanBendaDiabaikan();
        onDespawnCallback = onDespawn; currentWaypointIndex = 1;
        committedPastCross = false; crashed = false; despawnNotified = false; WaktuTunggu = 0f;

        body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = false; body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        }

        CalculateCarExtents();
        if (route != null && route.stopPoint != null && route.waypoints != null && route.waypoints.Length > 0)
        {
            Vector3 dir = route.stopPoint.position - route.waypoints[0].position; dir.y = 0f;
            approachDirectionXZ = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
        }
        else { approachDirectionXZ = transform.forward; approachDirectionXZ.y = 0f; approachDirectionXZ.Normalize(); }

        // Kecepatan awal disesuaikan dengan keadaan di depan (antrean / garis stop),
        // supaya mobil yang baru muncul tidak langsung menabrak ekor antrean.
        if (route != null && route.HasValidPath)
            currentSpeed = Mathf.Min(maxSpeed, ComputeAllowedSpeed());
    }

    void CalculateCarExtents()
    {
        var renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { FrontExtent = BackExtent = 2f; return; }
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        float front = float.MinValue, back = float.MaxValue;
        for (int x = 0; x <= 1; x++) for (int y = 0; y <= 1; y++) for (int z = 0; z <= 1; z++)
        {
            Vector3 c = new Vector3(x == 0 ? b.min.x : b.max.x, y == 0 ? b.min.y : b.max.y, z == 0 ? b.min.z : b.max.z);
            float localZ = transform.InverseTransformPoint(c).z; front = Mathf.Max(front, localZ); back = Mathf.Min(back, localZ);
        }
        FrontExtent = Mathf.Max(0.5f, front); BackExtent = Mathf.Max(0.5f, -back);
    }

    void FixedUpdate()
    {
        if (crashed || route == null || !route.HasValidPath) return;
        if (currentWaypointIndex >= route.waypoints.Length) { SelesaiRute(); return; }

        Transform wp = route.waypoints[currentWaypointIndex];
        Vector3 delta = wp.position - transform.position; delta.y = 0f;
        if (delta.magnitude <= waypointReachDistance)
        {
            currentWaypointIndex++;
            if (currentWaypointIndex >= route.waypoints.Length) { SelesaiRute(); return; }
            wp = route.waypoints[currentWaypointIndex]; delta = wp.position - transform.position; delta.y = 0f;
        }
        if (delta.sqrMagnitude < 0.0001f) return;

        Vector3 desired = delta.normalized;
        float angle = Vector3.Angle(transform.forward, desired);
        float allowed = ComputeAllowedSpeed();

        // Boleh jalan tapi kenyataannya diam lebih dari 1 detik = tersangkut benda fisik
        if (allowed > 2f && KecepatanNyata < 0.3f) waktuTersangkut += Time.fixedDeltaTime;
        else waktuTersangkut = 0f;
        if (waktuTersangkut > 1f) alasan = Alasan.Tersangkut;

        allowed *= Mathf.Lerp(1f, cornerSlowFactor, Mathf.Clamp01(angle / 60f));
        allowed = Mathf.Clamp(allowed, 0f, maxSpeed);
        currentSpeed = Mathf.MoveTowards(currentSpeed, allowed, (allowed > currentSpeed ? acceleration : deceleration) * Time.fixedDeltaTime);

        // Hitung waktu menunggu sebelum garis stop
        if (!committedPastCross && currentSpeed < batasKecepatanMenunggu)
            WaktuTunggu += Time.fixedDeltaTime;

        Quaternion target = Quaternion.LookRotation(desired, Vector3.up);
        Quaternion rotation = Quaternion.RotateTowards(body != null ? body.rotation : transform.rotation, target, turnSpeed * Time.fixedDeltaTime);
        Vector3 forward = rotation * Vector3.forward;
        if (body != null && !body.isKinematic)
        {
            body.MoveRotation(rotation);
            body.velocity = new Vector3(forward.x * currentSpeed, 0f, forward.z * currentSpeed);
        }
        else transform.SetPositionAndRotation(transform.position + forward * currentSpeed * Time.fixedDeltaTime, rotation);
    }

    float SpeedToStopWithin(float distance) => distance <= 0f ? 0f : Mathf.Sqrt(2f * deceleration * distance);

    float ComputeAllowedSpeed()
    {
        alasan = Alasan.Jalan;
        if (committedPastCross)
            return maxSpeed;

        float target = maxSpeed;
        if (route.stopPoint != null && signalController != null)
        {
            Vector3 toStop = route.stopPoint.position - transform.position; toStop.y = 0f;
            float centerToStop = Vector3.Dot(toStop, approachDirectionXZ);
            float bumperGap = centerToStop - FrontExtent - stopMarginBeforeZebra;
            float crossed = Vector3.Dot(transform.position - route.stopPoint.position, approachDirectionXZ) + FrontExtent;
            if (crossed >= (FrontExtent + BackExtent) * commitPastStopFraction)
            {
                committedPastCross = true;
                return maxSpeed;
            }

            bool tidakDiizinkan = !signalController.IsDirectionAllowed(route.originDirection);
            bool persimpanganTerisi = bantuanCelahAman && AdaMobilArahLainDiPersimpangan();
            if (tidakDiizinkan || persimpanganTerisi)
            {
                target = Mathf.Min(target, SpeedToStopWithin(bumperGap));
                alasan = tidakDiizinkan ? Alasan.MenungguIzin : Alasan.MenungguPersimpangan;
            }
        }

        // Jaga jarak dengan mobil di depan pada lajur yang sama
        Vector3 fwd = transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude > 0.0001f) fwd.Normalize();
        Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
        for (int i = 0; i < ActiveCars.Count; i++)
        {
            CarAgent other = ActiveCars[i];
            if (other == null || other == this || other.crashed || Vector3.Dot(fwd, other.transform.forward) < 0.5f) continue;
            Vector3 toOther = other.transform.position - transform.position; toOther.y = 0f;
            float ahead = Vector3.Dot(toOther, fwd);
            if (ahead <= 0f || Mathf.Abs(Vector3.Dot(toOther, right)) > laneCheckHalfWidth) continue;
            float gap = ahead - FrontExtent - other.BackExtent;
            float batas = SpeedToStopWithin(gap - minFollowGap);
            if (batas < target)
            {
                target = batas;
                alasan = Alasan.Antre;
                mobilDiDepan = other;
                jarakMobilDiDepan = gap;
            }
        }
        return target;
    }

    bool AdaMobilArahLainDiPersimpangan()
    {
        if (signalController == null || signalController.PusatPersimpangan == null) return false;
        Vector3 pusat = signalController.PusatPersimpangan.position;
        float r = signalController.RadiusPersimpangan;
        for (int i = 0; i < ActiveCars.Count; i++)
        {
            CarAgent other = ActiveCars[i];
            if (other == null || other == this || other.crashed || other.route == null) continue;
            if (other.Asal == Asal) continue;
            Vector3 d = other.transform.position - pusat; d.y = 0f;
            if (d.magnitude < r) return true;
        }
        return false;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision != null && collision.collider != null)
        {
            Transform induk = collision.collider.transform.parent;
            kontakTerakhir = collision.collider.name + (induk != null ? " (induk: " + induk.name + ")" : "");
        }
        if (crashed || collision == null) return;
        if (TanganiBendaBukanMobil(collision)) return;
        CarAgent otherCar = collision.gameObject.GetComponentInParent<CarAgent>();
        if (otherCar == null) return;
        // Hanya benturan yang benar-benar keras yang dihitung tabrakan (bukan senggolan pelan di antrean)
        float impact = collision.relativeVelocity.magnitude;
        if (impact < crashRelativeSpeed) return;

        crashed = true; currentSpeed = 0f;
        PulihkanBendaDiabaikan();          // bangkai mobil kembali bisa mendarat di jalan
        if (body == null) body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = false; body.useGravity = true; body.constraints = RigidbodyConstraints.None;
            Vector3 contactPoint = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            Vector3 normal = collision.contactCount > 0 ? collision.GetContact(0).normal : -transform.forward;
            body.AddForceAtPosition(normal * impact * body.mass * crashImpulseScale, contactPoint, ForceMode.Impulse);
        }

        Bertabrakan?.Invoke(this, otherCar, impact);

        var fx = GetComponent<CarCrashEffects>(); if (fx != null) fx.TriggerCrash(impact);
    }

    public void NotifyCrashDespawn()
    {
        if (despawnNotified) return;
        despawnNotified = true;
        ActiveCars.Remove(this);
        onDespawnCallback?.Invoke(this);
    }

    // Mobil berhasil sampai ujung rute
    void SelesaiRute()
    {
        if (!despawnNotified) SampaiTujuan?.Invoke(this);
        Despawn();
    }

    void Despawn() { NotifyCrashDespawn(); Destroy(gameObject); }

    // Menghapus mobil tanpa dihitung lewat maupun tabrakan (dipakai saat sesi diulang)
    public void HapusDariJalan() { Despawn(); }

    public static void HapusSemua()
    {
        var salinan = new List<CarAgent>(ActiveCars);
        foreach (var c in salinan)
            if (c != null) c.HapusDariJalan();
        ActiveCars.Clear();
    }
}