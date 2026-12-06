using UnityEngine;

public class PolantasAnimasi : MonoBehaviour
{
    [SerializeField] TrafficSignalController signals;
    [SerializeField] Animator animator;

    static readonly int Isyarat = Animator.StringToHash("isyarat");

    void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (signals == null) signals = FindObjectOfType<TrafficSignalController>();
    }

    void OnEnable()  { if (signals != null) signals.SignalApplied += Putar; }
    void OnDisable() { if (signals != null) signals.SignalApplied -= Putar; }

    // StopAll → 1, AllowSouth → 2, AllowEast → 3, AllowWest → 4, AllowAll → 5
    void Putar(PoliceSignal s) => animator.SetInteger(Isyarat, (int)s + 1);

    void Update()
    {
        // Di luar mode Atur (jalan-jalan di pos), kembali ke Idle
        if (GameFlow.Instance != null && GameFlow.Instance.ModeSekarang != GameFlow.Mode.Atur)
            animator.SetInteger(Isyarat, 0);
    }
}