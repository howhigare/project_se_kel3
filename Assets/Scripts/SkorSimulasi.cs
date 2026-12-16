using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Mencatat hasil satu sesi dan menampilkannya di panel skor (world-space, tidak ikut kepala).
//   - Mobil lewat        : mobil yang sampai ujung rute dengan selamat
//   - Tabrakan           : dari fisika (Rigidbody + Collider) di CarAgent, dihitung sekali per pasang mobil
//   - Menunggu terlalu lama : mobil yang menunggu di garis stop lebih dari batasTunggu detik
// Saat sesi selesai (waktu habis / tombol F), panel berganti jadi ringkasan + pesan edukasi.
// Pasang di GameObject kosong bernama "SkorSimulasi".
public class SkorSimulasi : MonoBehaviour
{
    public static SkorSimulasi Instance { get; private set; }

    [Header("Aturan skor")]
    [SerializeField] private int poinMobilLewat = 10;
    [SerializeField] private int penaltiTabrakan = 50;
    [SerializeField] private int penaltiMenungguLama = 5;
    [Tooltip("Detik menunggu di garis stop sebelum dianggap terlalu lama")]
    [SerializeField] private float batasTunggu = 20f;
    [Tooltip("Sesi langsung berakhir (gagal) saat jumlah tabrakan mencapai angka ini. Isi 0 untuk mematikan.")]
    [SerializeField] private int batasTabrakan = 3;
    [Tooltip("Jeda dalam detik setelah batas tabrakan tercapai sebelum pemain kembali ke pos awal.")]
    [SerializeField, Min(0f)] private float jedaKembaliSetelahBatasTabrakan = 7f;

    [Header("Panel")]
    [Tooltip("Opsional. Empty yang menentukan letak papan skor (misalnya di pos polisi). " +
             "Arahkan panah biru (Z) Empty ini KE ARAH PEMAIN. Kalau kosong, papan ditaruh di depan pandangan saat sesi dimulai.")]
    [SerializeField] private Transform posisiPanel;
    [Tooltip("Kalau dicentang dan Posisi Panel diisi, papan selalu terlihat (juga sebelum mulai dan setelah kembali ke pos)")]
    [SerializeField] private bool selaluTampil = true;
    [SerializeField] private float jarakDariPandangan = 3f;
    [SerializeField] private float geserKeAtas = 0.9f;
    [SerializeField] private float geserKeSamping = -1.6f;

    // ---- Nilai yang bisa dibaca skrip lain (misalnya panel Sayyid) ----
    public int MobilLewat { get; private set; }
    public int Tabrakan { get; private set; }
    public int MenungguLama { get; private set; }
    public float RataRataTunggu => jumlahMobilDiukur > 0 ? totalTunggu / jumlahMobilDiukur : 0f;
    public int Skor => MobilLewat * poinMobilLewat - Tabrakan * penaltiTabrakan - MenungguLama * penaltiMenungguLama;

    private bool merekam;
    private float totalTunggu;
    private int jumlahMobilDiukur;
    private readonly HashSet<long> pasanganTabrakan = new HashSet<long>();
    private readonly HashSet<CarAgent> sudahDihitungLama = new HashSet<CarAgent>();

    private static readonly Color Ungu = new Color32(122, 107, 216, 235);   // 7A6BD8
    private Canvas canvas;
    private Text judul, isi;

    private bool PapanTetap => posisiPanel != null && selaluTampil;

    private void Awake()
    {
        Instance = this;
        BuatPanel();
        if (PapanTetap)
        {
            TaruhPanel();
            TampilkanSambutan();
        }
        else canvas.gameObject.SetActive(false);
    }

    private void OnEnable()
    {
        CarAgent.Bertabrakan += SaatTabrakan;
        CarAgent.SampaiTujuan += SaatSampai;
    }

    private void Start()
    {
        // GameFlow.Instance sudah pasti terisi di Start
        if (GameFlow.Instance != null)
        {
            GameFlow.Instance.SimulasiDimulai += SaatMulai;
            GameFlow.Instance.SimulasiBerakhir += SaatBerakhir;
        }
    }

    private void OnDisable()
    {
        CarAgent.Bertabrakan -= SaatTabrakan;
        CarAgent.SampaiTujuan -= SaatSampai;
    }

    private void OnDestroy()
    {
        if (GameFlow.Instance != null)
        {
            GameFlow.Instance.SimulasiDimulai -= SaatMulai;
            GameFlow.Instance.SimulasiBerakhir -= SaatBerakhir;
        }
    }

    // ---------------- Pencatatan ----------------

    private void SaatMulai()
    {
        MobilLewat = Tabrakan = MenungguLama = 0;
        totalTunggu = 0f;
        jumlahMobilDiukur = 0;
        pasanganTabrakan.Clear();
        sudahDihitungLama.Clear();
        merekam = true;

        TaruhPanel();
        canvas.gameObject.SetActive(true);
    }

    private void SaatBerakhir(bool tampilkanRingkasan)
    {
        if (!merekam) return;

        // Mobil yang masih menunggu saat sesi berakhir ikut dihitung waktu tunggunya
        foreach (var car in CarAgent.ActiveCars)
        {
            if (car == null || car.Crashed || car.SudahLewatGaris) continue;
            CatatTunggu(car);
        }
        merekam = false;

        // Papan tetap: selalu tunjukkan hasil sesi terakhir, termasuk kalau sesi dibatalkan (Y)
        if (tampilkanRingkasan || PapanTetap) TampilkanRingkasan(!tampilkanRingkasan);
        else canvas.gameObject.SetActive(false);
    }

    private void SaatSampai(CarAgent car)
    {
        if (!merekam || car == null) return;
        MobilLewat++;
        CatatTunggu(car);
    }

private void SaatTabrakan(CarAgent a, CarAgent b, float kecepatan)
    {
        if (!merekam || a == null || b == null) return;
        int idA = a.GetInstanceID(), idB = b.GetInstanceID();
        long kunci = ((long)Mathf.Min(idA, idB) << 32) ^ (uint)Mathf.Max(idA, idB);
        if (!pasanganTabrakan.Add(kunci)) return;

        Tabrakan++;
        if (batasTabrakan > 0 && Tabrakan >= batasTabrakan && GameFlow.Instance != null)
            GameFlow.Instance.GagalKarenaBatasTabrakan($"Batas {batasTabrakan} tabrakan tercapai", jedaKembaliSetelahBatasTabrakan);
    }

    private void CatatTunggu(CarAgent car)
    {
        totalTunggu += car.WaktuTunggu;
        jumlahMobilDiukur++;
        if (car.WaktuTunggu > batasTunggu && sudahDihitungLama.Add(car))
            MenungguLama++;
    }

    private void Update()
    {
        if (!merekam) return;

        // Mobil yang sedang menunggu lewat batas langsung dihitung, supaya terlihat di panel saat itu juga
        foreach (var car in CarAgent.ActiveCars)
        {
            if (car == null || car.Crashed || car.SudahLewatGaris) continue;
            if (car.WaktuTunggu > batasTunggu && sudahDihitungLama.Add(car))
                MenungguLama++;
        }

        judul.text = "SKOR SESI";
        string waktu = GameFlow.Instance != null && GameFlow.Instance.PakaiBatasWaktu
            ? FormatWaktu(GameFlow.Instance.SisaWaktu) : "-";
        isi.text =
            $"Skor               {Skor}\n" +
            $"Sisa waktu         {waktu}\n" +
            $"Mobil lewat        {MobilLewat}\n" +
            $"Tabrakan           {Tabrakan}" + (batasTabrakan > 0 ? $" / {batasTabrakan}" : "") + "\n" +
            $"Menunggu > {batasTunggu:0} dtk   {MenungguLama}\n\n" +
            "F: selesai";
    }

    private void LateUpdate()
    {
        if (canvas != null)
            canvas.enabled = GameFlow.Instance?.GameOverAktif != true;
    }

    private void TampilkanSambutan()
    {
        canvas.gameObject.SetActive(true);
        judul.text = "PAPAN INFORMASI";
        isi.text =
            "Belum ada sesi.\n\n" +
            "T  : ke tengah persimpangan\n" +
            "Enter : mulai mengatur\n" +
            "F  : selesai\n\n" +
            "Hindari tabrakan: kosongkan persimpangan\nsebelum membuka arah lain.";
    }

    private void TampilkanRingkasan(bool dibatalkan = false)
    {
        canvas.gameObject.SetActive(true);
        string alasanGagal = GameFlow.Instance != null ? GameFlow.Instance.AlasanSelesai : "";
        bool gagal = !string.IsNullOrEmpty(alasanGagal);
        judul.text = gagal ? $"SESI GAGAL: {alasanGagal.ToUpper()}"
                   : dibatalkan ? "SESI DIBATALKAN" : "RINGKASAN SESI";
        isi.text =
            $"Skor akhir         {Skor}\n" +
            $"Mobil lewat        {MobilLewat}\n" +
            $"Tabrakan           {Tabrakan}\n" +
            $"Menunggu > {batasTunggu:0} dtk   {MenungguLama}\n" +
            $"Rata-rata tunggu   {RataRataTunggu:0.0} dtk\n\n" +
            PesanEdukasi() + "\n\n" +
            (gagal ? "kamu kembali ke pos!! rematch? teleport lalu Enter"
             : dibatalkan ? "T: ke tengah   |   Enter: mulai lagi"
             : "Enter: ulangi   |   Y: kembali ke pos");
    }

    private string PesanEdukasi()
    {
        if (Tabrakan > 0)
            return $"Terjadi {Tabrakan} tabrakan.";
        if (MenungguLama > 0)
            return $"{MenungguLama} mobil menunggu terlalu lama.\nBagi giliran tiap arah lebih merata.";
        if (MobilLewat == 0)
            return "Belum ada mobil yang lewat.\nBeri isyarat supaya arus berjalan.";
        return "Bagus! Arus lancar tanpa tabrakan.";
    }

    private static string FormatWaktu(float detik)
    {
        int d = Mathf.CeilToInt(Mathf.Max(0f, detik));
        return $"{d / 60}:{d % 60:00}";
    }

    // ---------------- Panel world-space ----------------

    private void BuatPanel()
    {
        var go = new GameObject("Panel Skor", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(560, 470);
        rt.localScale = Vector3.one * 0.0025f;          // 560 px = 1,4 m

        var latar = go.AddComponent<Image>();
        latar.color = Ungu;
        latar.raycastTarget = false;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        judul = BuatTeks(rt, font, 40, FontStyle.Bold, new Vector2(0, 190), new Vector2(520, 60), TextAnchor.MiddleCenter);
        isi = BuatTeks(rt, font, 26, FontStyle.Normal, new Vector2(0, -30), new Vector2(500, 370), TextAnchor.UpperLeft);
    }

    private static Text BuatTeks(RectTransform parent, Font font, int ukuran, FontStyle gaya,
                                 Vector2 posisi, Vector2 besar, TextAnchor rata)
    {
        var go = new GameObject("Teks", typeof(RectTransform), typeof(Text));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchoredPosition = posisi;
        rt.sizeDelta = besar;
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = ukuran;
        t.fontStyle = gaya;
        t.alignment = rata;
        t.color = Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    // Panel diletakkan sekali saat sesi dimulai, lalu diam di dunia (world-locked)
    private void TaruhPanel()
    {
        Transform t = canvas.transform;
        if (posisiPanel != null)
        {
            // Panah biru Empty menunjuk ke pemain, jadi papan diputar 180 derajat supaya tulisannya terbaca
            t.SetPositionAndRotation(posisiPanel.position, posisiPanel.rotation * Quaternion.Euler(0f, 180f, 0f));
            return;
        }

        Camera pandangan = Camera.main;
        foreach (var c in Camera.allCameras)
            if (c.isActiveAndEnabled) { pandangan = c; break; }
        if (pandangan == null) return;

        // Diletakkan di depan pandangan yang sedang aktif (orang pertama maupun pandangan atas),
        // menghadap pandangan itu. Setelah itu panel diam di tempatnya.
        Transform p = pandangan.transform;
        Vector3 pos = p.position + p.forward * jarakDariPandangan
                      + p.up * geserKeAtas + p.right * geserKeSamping;
        t.SetPositionAndRotation(pos, Quaternion.LookRotation(p.forward, p.up));
    }
}   