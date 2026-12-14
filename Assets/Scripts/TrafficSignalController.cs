using UnityEngine;

public enum PoliceSignal
{
    StopAll,     // 1
    AllowSouth,  // 2
    AllowEast,   // 3
    AllowWest,   // 4
    AllowAll     // 5
}

public class TrafficSignalController : MonoBehaviour
{
    [Header("Initial State")]
    [Tooltip("Matikan supaya mobil berhenti sampai pemain memberi isyarat (kalau ragu, mobil berhenti)")]
    [SerializeField] private bool startAllAllowed = false;

    [Header("Persimpangan (supaya mobil dari arah berbeda tidak masuk bersamaan)")]
    [Tooltip("GameObject kosong yang diletakkan tepat di tengah persimpangan")]
    [SerializeField] private Transform pusatPersimpangan;
    [Tooltip("Jari-jari area persimpangan (meter). Harus menutupi seluruh kotak persimpangan")]
    [SerializeField] private float radiusPersimpangan = 10f;

    [Header("Audio Peluit Petugas")]
    [SerializeField] private AudioClip audioPeluit;
    [SerializeField] private AudioSource sumberAudioPeluit;
    [Header("Keyboard (jalan lain, selain isyarat tangan)")]
    [SerializeField] private KeyCode signal1Key = KeyCode.Alpha1; // StopAll
    [SerializeField] private KeyCode signal2Key = KeyCode.Alpha2; // AllowSouth
    [SerializeField] private KeyCode signal3Key = KeyCode.Alpha3; // AllowEast
    [SerializeField] private KeyCode signal4Key = KeyCode.Alpha4; // AllowWest
    [SerializeField] private KeyCode signal5Key = KeyCode.Alpha5; // AllowAll

    private bool southAllowed;
    private bool eastAllowed;
    private bool westAllowed;
    private readonly bool[] jalurTerobos = new bool[3];

    public bool SouthAllowed => southAllowed;
    public bool EastAllowed => eastAllowed;
    public bool WestAllowed => westAllowed;

    public Transform PusatPersimpangan => pusatPersimpangan;
    public float RadiusPersimpangan => radiusPersimpangan;

    // Dipanggil setiap kali isyarat diterapkan (dipakai PolantasAnimasi untuk memutar pose)
    public event System.Action<PoliceSignal> SignalApplied;
    public event System.Action<TrafficDirection> JalurMenerobos;

    private void Awake()
    {
        PastikanAudioPeluit();
        southAllowed = startAllAllowed;
        eastAllowed = startAllAllowed;
        westAllowed = startAllAllowed;
    }

    private void Start()
    {
        if (GameFlow.Instance != null)
        {
            GameFlow.Instance.SimulasiDimulai += ResetJalurTerobos;
            GameFlow.Instance.SimulasiBerakhir += SaatSimulasiBerakhir;
        }
    }

    private void OnDestroy()
    {
        if (GameFlow.Instance != null)
        {
            GameFlow.Instance.SimulasiDimulai -= ResetJalurTerobos;
            GameFlow.Instance.SimulasiBerakhir -= SaatSimulasiBerakhir;
        }
    }

    private void SaatSimulasiBerakhir(bool _)
    {
        ResetJalurTerobos();
    }

    private void PastikanAudioPeluit()
    {
        if (sumberAudioPeluit == null) sumberAudioPeluit = GetComponent<AudioSource>();
        if (sumberAudioPeluit == null) sumberAudioPeluit = gameObject.AddComponent<AudioSource>();
        sumberAudioPeluit.playOnAwake = false;
        sumberAudioPeluit.loop = false;
        sumberAudioPeluit.spatialBlend = 0f;
    }

    private void BunyikanPeluit()
    {
        if (sumberAudioPeluit == null) return;
        if (audioPeluit != null)
            sumberAudioPeluit.PlayOneShot(audioPeluit);
        else if (sumberAudioPeluit.clip != null)
            sumberAudioPeluit.Play();
    }

    public void ResetJalurTerobos()
    {
        for (int i = 0; i < jalurTerobos.Length; i++)
            jalurTerobos[i] = false;
        SetArah(startAllAllowed, startAllAllowed, startAllAllowed);
    }

    public void TandaiJalurMenerobos(TrafficDirection direction)
    {
        int idx = (int)direction;
        if (idx < 0 || idx >= jalurTerobos.Length || jalurTerobos[idx]) return;

        jalurTerobos[idx] = true;
        SetArah(southAllowed, eastAllowed, westAllowed);
        Debug.LogWarning($"[Signal] Jalur {direction} menerobos dan tidak bisa diberhentikan kembali!");
        JalurMenerobos?.Invoke(direction);
    }

    public bool IsDirectionTerobos(TrafficDirection direction)
    {
        int idx = (int)direction;
        return idx >= 0 && idx < jalurTerobos.Length && jalurTerobos[idx];
    }

    // Isyarat hanya berlaku setelah pemain di tengah.
    // Kalau tidak ada GameFlow di scene (misalnya scene uji), tombol tetap aktif.
    private bool BolehIsyarat()
    {
        return GameFlow.Instance == null || GameFlow.Instance.BolehIsyarat;
    }

    private void Update()
    {
        if (!BolehIsyarat())
            return;

        if (Input.GetKeyDown(signal1Key)) ApplySignal(PoliceSignal.StopAll);
        if (Input.GetKeyDown(signal2Key)) ApplySignal(PoliceSignal.AllowSouth);
        if (Input.GetKeyDown(signal3Key)) ApplySignal(PoliceSignal.AllowEast);
        if (Input.GetKeyDown(signal4Key)) ApplySignal(PoliceSignal.AllowWest);
        if (Input.GetKeyDown(signal5Key)) ApplySignal(PoliceSignal.AllowAll);
    }

    // Dipanggil dari keyboard sekarang, nanti juga dari penerima isyarat (data dari Python).
    // Setiap isyarat MENGGANTI keadaan sebelumnya (tidak menumpuk).
    public void ApplySignal(PoliceSignal signal)
    {
        if (!BolehIsyarat())
            return;

        switch (signal)
        {
            case PoliceSignal.StopAll:    SetArah(false, false, false); break;
            case PoliceSignal.AllowSouth: SetArah(true,  false, false); break;
            case PoliceSignal.AllowEast:  SetArah(false, true,  false); break;
            case PoliceSignal.AllowWest:  SetArah(false, false, true);  break;
            case PoliceSignal.AllowAll:   SetArah(true,  true,  true);  break;
        }

        Debug.Log($"[Signal] {signal} -> S:{southAllowed} E:{eastAllowed} W:{westAllowed}");
        BunyikanPeluit();
        SignalApplied?.Invoke(signal);
    }

    private void SetArah(bool south, bool east, bool west)
    {
        // Jalur yang sudah menerobos tidak bisa diberhentikan kembali selama sesi berjalan
        southAllowed = south || jalurTerobos[(int)TrafficDirection.South];
        eastAllowed = east || jalurTerobos[(int)TrafficDirection.East];
        westAllowed = west || jalurTerobos[(int)TrafficDirection.West];
    }

    public bool IsDirectionAllowed(TrafficDirection direction)
    {
        switch (direction)
        {
            case TrafficDirection.South: return southAllowed;
            case TrafficDirection.East:  return eastAllowed;
            case TrafficDirection.West:  return westAllowed;
            default: return true;
        }
    }

    private void OnDrawGizmos()
    {
        if (pusatPersimpangan == null) return;
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.8f);
        Gizmos.DrawWireSphere(pusatPersimpangan.position, radiusPersimpangan);
    }
}