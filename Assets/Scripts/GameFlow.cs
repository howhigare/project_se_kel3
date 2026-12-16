using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// Mengatur alur:
// - Mode Jelajah: di dekat pos, jalan WASD, isyarat mati, mobil belum muncul.
// - Mode Atur   : di tengah persimpangan, tidak bisa jalan, isyarat aktif.
//                 Mobil baru muncul setelah pemain menekan Mulai (Enter / tombol panel).
//                 Sesi berakhir saat waktu habis atau pemain menekan Selesai (F),
//                 lalu ringkasan ditampilkan. Enter lagi = ulangi sesi.
// Pasang di GameObject kosong bernama "GameManager".
public class GameFlow : MonoBehaviour
{
    public static GameFlow Instance { get; private set; }

    public enum Mode { Jelajah, Atur }
    public Mode ModeSekarang { get; private set; } = Mode.Jelajah;

    // Dicek oleh TrafficSignalController dan penerima isyarat
    public bool BolehIsyarat => ModeSekarang == Mode.Atur && !sedangPindah && !GameOverAktif;

    public bool GameOverAktif { get; private set; }

    // Dicek oleh CarSpawner
    public bool SimulasiBerjalan { get; private set; }

    // true setelah sesi selesai dan ringkasan sedang ditampilkan
    public bool SesiSelesai { get; private set; }

    // Sisa waktu sesi dalam detik (tak terbatas kalau durasiSesi = 0)
    public float SisaWaktu { get; private set; }
    public bool PakaiBatasWaktu => durasiSesi > 0f;

    // Diisi kalau sesi berakhir karena gagal (misalnya terlalu banyak tabrakan), kosong kalau selesai normal
    public string AlasanSelesai { get; private set; } = "";

    // Event untuk skrip lain (misalnya SkorSimulasi dan panel)
    public event Action SimulasiDimulai;
    public event Action<bool> SimulasiBerakhir;   // true = tampilkan ringkasan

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
    public KeyCode tombolKembali = KeyCode.Y;
    public KeyCode tombolMulai = KeyCode.Return;    // Enter (juga untuk mengulang sesi)
    public KeyCode tombolSelesai = KeyCode.F;       // Finish
    public float durasiFade = 0.25f;

    [Header("Sesi")]
    [Tooltip("Lama satu sesi dalam detik. Isi 0 kalau tidak mau ada batas waktu.")]
    public float durasiSesi = 180f;
    [Tooltip("Detik ringkasan ditampilkan sebelum pemain dikembalikan ke pos saat sesi gagal")]
    public float jedaSebelumKembali = 3f;
    [Tooltip("Detik sebelum pemain otomatis kembali ke pos awal setelah terjadi tabrakan")]
    public float jedaKembaliSetelahTabrakan = 7f;


    bool sedangPindah;
    SkinnedMeshRenderer[] badan;
    TrafficSignalController sinyal;
    Coroutine kembaliPosRoutine;
    bool tabrakanSesiIni;


    void OnEnable()
    {
        CarAgent.Bertabrakan += SaatAdaTabrakan;
    }

    void OnDisable()
    {
        CarAgent.Bertabrakan -= SaatAdaTabrakan;
    }

    void Awake()
    {
        Instance = this;
        badan = pemain.GetComponentsInChildren<SkinnedMeshRenderer>();
    }

    void Start()
    {
        sinyal = FindObjectOfType<TrafficSignalController>();
        if (titikPos != null) pemain.PindahKe(titikPos);
        if (layarFade != null) layarFade.alpha = 0f;
        TerapkanMode(Mode.Jelajah);
    }

    void Update()
    {
        // Hitung mundur sesi
        if (SimulasiBerjalan && PakaiBatasWaktu)
        {
            SisaWaktu -= Time.deltaTime;
            if (SisaWaktu <= 0f)
            {
                SisaWaktu = 0f;
                SelesaiSimulasi();
            }
        }

        if (sedangPindah) return;
        if (GameOverAktif)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                KembaliSetelahGameOver();
            return;
        }

        if (ModeSekarang == Mode.Jelajah && Input.GetKeyDown(tombolTeleport))
        {
            StartCoroutine(Pindah(Mode.Atur));
        }
        else if (ModeSekarang == Mode.Atur)
        {
            if (!SimulasiBerjalan && (Input.GetKeyDown(tombolMulai) || Input.GetKeyDown(KeyCode.KeypadEnter)))
                MulaiSimulasi();
            else if (SimulasiBerjalan && Input.GetKeyDown(tombolSelesai))
                SelesaiSimulasi();
            else if (Input.GetKeyDown(tombolKembali))
                StartCoroutine(Pindah(Mode.Jelajah));
        }
    }

    // Bisa dipanggil dari OnClick tombol di panel
    public void MasukModeAtur()
    {
        if (!sedangPindah && ModeSekarang == Mode.Jelajah) StartCoroutine(Pindah(Mode.Atur));
    }

    // Bisa dipanggil dari OnClick tombol Mulai di panel. Juga dipakai untuk mengulang sesi.
    public void MulaiSimulasi()
    {
        if (ModeSekarang != Mode.Atur || sedangPindah || SimulasiBerjalan || GameOverAktif) return;

        Time.timeScale = 1f;
        AlasanSelesai = "";
        CarAgent.HapusSemua();          // bersihkan mobil sisa sesi sebelumnya
        SesiSelesai = false;
        SisaWaktu = durasiSesi;
        SimulasiBerjalan = true;

        // Semua arah mulai dari berhenti: pemain yang memberi aba-aba pertama
        if (sinyal == null) sinyal = FindObjectOfType<TrafficSignalController>();
        sinyal?.ApplySignal(PoliceSignal.StopAll);

        SimulasiDimulai?.Invoke();
        Debug.Log("[GameFlow] Simulasi dimulai");
    }

    // Bisa dipanggil dari OnClick tombol Selesai di panel
    public void SelesaiSimulasi()
    {
        if (!SimulasiBerjalan) return;
        AlasanSelesai = "";
        tabrakanSesiIni = false;
        if (kembaliPosRoutine != null) { StopCoroutine(kembaliPosRoutine); kembaliPosRoutine = null; }

        AkhiriSesi(true);
        Debug.Log("[GameFlow] Simulasi selesai");
    }

    // Sesi gagal (misalnya tabrakan sudah mencapai batas): tampilkan ringkasan,
    // lalu setelah jeda pemain dikembalikan ke pos (mode jalan kaki).
private void SaatAdaTabrakan(CarAgent a, CarAgent b, float impact)
    {
        // Tabrakan individu hanya dihitung oleh SkorSimulasi; sesi berakhir saat batas tercapai.
    }

    IEnumerator TanganiTabrakan()
    {
        yield return null;
        if (SimulasiBerjalan)
            GagalSesi("Tabrakan", jedaKembaliSetelahTabrakan);
        else if (kembaliPosRoutine == null && ModeSekarang == Mode.Atur)
            kembaliPosRoutine = StartCoroutine(KembaliKePosSetelahJeda(jedaKembaliSetelahTabrakan));
    }

    public void GagalSesi(string alasan)
    {
        GagalSesi(alasan, jedaSebelumKembali);
    }

    public void GagalSesi(string alasan, float jeda)
    {
        if (!SimulasiBerjalan) return;
        AlasanSelesai = alasan;
        AkhiriSesi(true);
        Debug.Log("[GameFlow] Sesi gagal: " + alasan);
        if (kembaliPosRoutine != null) StopCoroutine(kembaliPosRoutine);
        kembaliPosRoutine = StartCoroutine(KembaliKePosSetelahJeda(jeda));
    }

    public void GagalKarenaBatasTabrakan(string alasan, float jeda)
    {
        if (!SimulasiBerjalan) return;

        GagalSesi(alasan, jeda);
        GameOverAktif = true;
    }

    public void KembaliSetelahGameOver()
    {
        if (!GameOverAktif || sedangPindah || ModeSekarang != Mode.Atur) return;

        if (kembaliPosRoutine != null)
        {
            StopCoroutine(kembaliPosRoutine);
            kembaliPosRoutine = null;
        }

        StartCoroutine(Pindah(Mode.Jelajah));
    }

    IEnumerator KembaliKePosSetelahJeda(float jeda)
    {
        yield return new WaitForSecondsRealtime(jeda);
        while (sedangPindah) yield return null;
        kembaliPosRoutine = null;
        if (ModeSekarang == Mode.Atur && !SimulasiBerjalan)
            StartCoroutine(Pindah(Mode.Jelajah));
    }

    void AkhiriSesi(bool tampilkanRingkasan)
    {
        if (!SimulasiBerjalan && !SesiSelesai) return;

        bool masihBerjalan = SimulasiBerjalan;
        SimulasiBerjalan = false;          // CarSpawner berhenti memunculkan mobil
        SesiSelesai = tampilkanRingkasan;

        if (masihBerjalan)
        {
            if (sinyal == null) sinyal = FindObjectOfType<TrafficSignalController>();
            sinyal?.ApplySignal(PoliceSignal.StopAll);
            SimulasiBerakhir?.Invoke(tampilkanRingkasan);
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
        bool atur = mode == Mode.Atur;

        // Kembali ke pos = sesi dibatalkan tanpa ringkasan, jalan dibersihkan
        if (!atur)
        {
            AkhiriSesi(false);
            SesiSelesai = false;
            GameOverAktif = false;
            CarAgent.HapusSemua();
            FindObjectOfType<CrashFeedbackManager>()?.HentikanSirene();

        }

        ModeSekarang = mode;
        bool pakaiKameraTengah = atur && kameraTengah != null;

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
        if (kam == null) return;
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
