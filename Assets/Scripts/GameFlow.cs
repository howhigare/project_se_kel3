using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// Mengatur alur:
// - Mode Jelajah: di dekat pos, jalan WASD, isyarat mati, mobil belum muncul.
// - Mode Atur   : di tengah persimpangan, tidak bisa jalan, isyarat aktif.
//                 Mobil baru muncul setelah pemain menekan Mulai (Enter / tombol panel).
// Pasang di GameObject kosong bernama "GameManager".
public class GameFlow : MonoBehaviour
{
    public static GameFlow Instance { get; private set; }

    public enum Mode { Jelajah, Atur }
    public Mode ModeSekarang { get; private set; } = Mode.Jelajah;

    // Dicek oleh TrafficSignalController dan penerima isyarat
    public bool BolehIsyarat => ModeSekarang == Mode.Atur && !sedangPindah;

    // Dicek oleh CarSpawner
    public bool SimulasiBerjalan { get; private set; }

    [Header("Referensi")]
    public PemainFPS pemain;
    public Transform titikPos;          // posisi awal di dekat pos polisi
    public Transform titikTengah;       // posisi di tengah persimpangan
    public Camera kameraFPS;            // Main Camera di kepala karakter
    [Tooltip("Opsional. Kalau diisi, di tengah kamera pindah ke kamera ini (misalnya pandangan atas)")]
    public Camera kameraTengah;
    [Tooltip("Opsional. CanvasGroup berisi Image hitam layar penuh untuk efek memudar")]
    public CanvasGroup layarFade;

    [Header("Kontrol")]
    public KeyCode tombolTeleport = KeyCode.T;
    public KeyCode tombolKembali = KeyCode.Y;       // untuk uji, boleh dihapus nanti
    public KeyCode tombolMulai = KeyCode.Return;    // Enter
    public float durasiFade = 0.25f;

    bool sedangPindah;
    SkinnedMeshRenderer[] badan;

    void Awake()
    {
        Instance = this;
        badan = pemain.GetComponentsInChildren<SkinnedMeshRenderer>();
    }

    void Start()
    {
        if (titikPos != null) pemain.PindahKe(titikPos);
        if (layarFade != null) layarFade.alpha = 0f;
        TerapkanMode(Mode.Jelajah);
    }

    void Update()
    {
        if (sedangPindah) return;

        if (ModeSekarang == Mode.Jelajah && Input.GetKeyDown(tombolTeleport))
        {
            StartCoroutine(Pindah(Mode.Atur));
        }
        else if (ModeSekarang == Mode.Atur)
        {
            if (!SimulasiBerjalan && Input.GetKeyDown(tombolMulai))
                MulaiSimulasi();
            else if (Input.GetKeyDown(tombolKembali))
                StartCoroutine(Pindah(Mode.Jelajah));
        }
    }

    // Bisa dipanggil dari OnClick tombol di panel
    public void MasukModeAtur()
    {
        if (!sedangPindah && ModeSekarang == Mode.Jelajah) StartCoroutine(Pindah(Mode.Atur));
    }

    // Bisa dipanggil dari OnClick tombol Mulai di panel
public void MulaiSimulasi()
{
    if (ModeSekarang == Mode.Atur && !sedangPindah)
    {
        SimulasiBerjalan = true;
        FindObjectOfType<TrafficSignalController>()?.ApplySignal(PoliceSignal.AllowAll);
        Debug.Log("[GameFlow] Simulasi dimulai");
    }
}
    IEnumerator Pindah(Mode tujuan)
    {
        sedangPindah = true;
        yield return Fade(1f);

        pemain.PindahKe(tujuan == Mode.Atur ? titikTengah : titikPos);
        TerapkanMode(tujuan);

        yield return Fade(0f);
        sedangPindah = false;
    }

    void TerapkanMode(Mode mode)
    {
        ModeSekarang = mode;
        bool atur = mode == Mode.Atur;
        bool pakaiKameraTengah = atur && kameraTengah != null;

        // Kembali ke pos = simulasi berhenti (mobil berhenti dimunculkan)
        if (!atur) SimulasiBerjalan = false;

        // Di tengah tidak bisa jalan; menoleh hanya kalau masih orang pertama
        pemain.bolehJalan = !atur;
        pemain.bolehMenoleh = !pakaiKameraTengah;

        // Fisika hanya aktif di pos (berjalan). Di tengah karakter diam persis di TitikTengah.
        pemain.AturFisika(!atur);

        // Di pos kursor dikunci (orang pertama), di tengah kursor muncul untuk klik tombol panel
        pemain.AturModeKursor(!atur);

        AktifkanKamera(kameraFPS, !pakaiKameraTengah);
        if (kameraTengah != null) AktifkanKamera(kameraTengah, pakaiKameraTengah);

        // Orang pertama: badan disembunyikan (bayangan tetap ada) supaya kamera tidak "di dalam kepala"
        var modeBayangan = pakaiKameraTengah ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
        foreach (var r in badan) r.shadowCastingMode = modeBayangan;
    }

    void AktifkanKamera(Camera kam, bool aktif)
    {
        kam.enabled = aktif;
        var listener = kam.GetComponent<AudioListener>();
        if (listener != null) listener.enabled = aktif;   // hanya boleh satu yang aktif
    }

    IEnumerator Fade(float target)
    {
        if (layarFade == null) yield break;

        float awal = layarFade.alpha;
        float t = 0f;
        while (t < durasiFade)
        {
            t += Time.unscaledDeltaTime;
            layarFade.alpha = Mathf.Lerp(awal, target, t / durasiFade);
            yield return null;
        }
        layarFade.alpha = target;
    }
}