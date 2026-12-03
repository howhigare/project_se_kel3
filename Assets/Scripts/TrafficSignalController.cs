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

    [Header("Keyboard (jalan lain, selain isyarat tangan)")]
    [SerializeField] private KeyCode signal1Key = KeyCode.Alpha1; // StopAll
    [SerializeField] private KeyCode signal2Key = KeyCode.Alpha2; // AllowSouth
    [SerializeField] private KeyCode signal3Key = KeyCode.Alpha3; // AllowEast
    [SerializeField] private KeyCode signal4Key = KeyCode.Alpha4; // AllowWest
    [SerializeField] private KeyCode signal5Key = KeyCode.Alpha5; // AllowAll

    private bool southAllowed;
    private bool eastAllowed;
    private bool westAllowed;

    public bool SouthAllowed => southAllowed;
    public bool EastAllowed => eastAllowed;
    public bool WestAllowed => westAllowed;

    private void Awake()
    {
        southAllowed = startAllAllowed;
        eastAllowed = startAllAllowed;
        westAllowed = startAllAllowed;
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
    public void ApplySignal(PoliceSignal signal)
    {
        if (!BolehIsyarat())
            return;

        switch (signal)
        {
            case PoliceSignal.StopAll:
                southAllowed = false;
                eastAllowed = false;
                westAllowed = false;
                break;
            case PoliceSignal.AllowSouth:
                southAllowed = true;
                break;
            case PoliceSignal.AllowEast:
                eastAllowed = true;
                break;
            case PoliceSignal.AllowWest:
                westAllowed = true;
                break;
            case PoliceSignal.AllowAll:
                southAllowed = true;
                eastAllowed = true;
                westAllowed = true;
                break;
        }

        Debug.Log($"[Signal] {signal} -> S:{southAllowed} E:{eastAllowed} W:{westAllowed}");
    }

    public bool IsDirectionAllowed(TrafficDirection direction)
    {
        switch (direction)
        {
            case TrafficDirection.South:
                return southAllowed;
            case TrafficDirection.East:
                return eastAllowed;
            case TrafficDirection.West:
                return westAllowed;
            default:
                return true;
        }
    }
}