// =============================================================================
// PanelKinerja.cs - Kelompok 3, Komponen 4.5 Pengukuran dan Anggaran
// Menampilkan waktu per bingkai (ms) dan jumlah segitiga adegan,
// dibandingkan dengan anggaran kelompok (180.000 segitiga, 90 Hz).
//
// F1 : tampilkan / sembunyikan panel
// F2 : catat titik ukur ke Console (untuk tabel sebelum-sesudah)
// =============================================================================
using UnityEngine;
using Unity.Profiling;

public class PanelKinerja : MonoBehaviour
{
    public static PanelKinerja Instance { get; private set; }

    [Header("Anggaran Kelompok 3 (Pedoman Bagian 3)")]
    public int anggaranSegitiga = 180000;
    [Range(30f, 120f)] public float targetFps = 90f;
    [Tooltip("VR menggambar adegan dua kali (satu per mata).")]
    public bool hitungDuaMata = false;

    [Header("Kontrol")]
    public KeyCode tombolPanel = KeyCode.F1;
    public KeyCode tombolTitikUkur = KeyCode.F2;
    public bool tampilkanPanel = true;
    [Tooltip("Label yang ikut dicetak saat F2, misal: Sebelum - tanpa static")]
    public string labelTitikUkur = "Sebelum optimasi";

    [Header("Penghitungan")]
    [Range(0.25f, 5f)] public float jedaHitungSegitiga = 1f;

    // --- nilai yang boleh dibaca script lain (mis. panel Antarmuka) ---
    public float FrameTimeMs { get; private set; }
    public int JumlahSegitiga { get; private set; }
    public int BebanSegitiga => hitungDuaMata ? JumlahSegitiga * 2 : JumlahSegitiga;
    public float PersenAnggaran => anggaranSegitiga > 0 ? (float)BebanSegitiga / anggaranSegitiga : 0f;
    public float AnggaranMs => 1000f / targetFps;

    int _jumlahMesh;
    float _akumulasi, _waktuHitungBerikut;
    int _hitunganFrame;
    ProfilerRecorder _batches, _setPass;

    void Awake() => Instance = this;

    void OnEnable()
    {
        _batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
    }

    void OnDisable()
    {
        _batches.Dispose();
        _setPass.Dispose();
    }

    void Start() => HitungSegitiga();

    void Update()
    {
        if (Input.GetKeyDown(tombolPanel)) tampilkanPanel = !tampilkanPanel;
        if (Input.GetKeyDown(tombolTitikUkur)) CatatTitikUkur();

        // Frame time dirata-rata tiap 0,25 detik (cara Pertemuan 7)
        _akumulasi += Time.unscaledDeltaTime;
        _hitunganFrame++;
        if (_akumulasi >= 0.25f)
        {
            FrameTimeMs = (_akumulasi / _hitunganFrame) * 1000f;
            _akumulasi = 0f;
            _hitunganFrame = 0;
        }

        if (Time.unscaledTime >= _waktuHitungBerikut) HitungSegitiga();
    }

    [ContextMenu("Hitung Ulang")]
    public void HitungSegitiga()
    {
        _waktuHitungBerikut = Time.unscaledTime + jedaHitungSegitiga;
        long total = 0;
        int mesh = 0;

        foreach (var mf in FindObjectsOfType<MeshFilter>())
        {
            var m = mf.sharedMesh;
            var r = mf.GetComponent<MeshRenderer>();
            if (m == null || r == null || !r.enabled) continue;

            // Objek yang ikut static batching memakai satu mesh gabungan;
            // hitung hanya sub-mesh miliknya agar tidak terhitung berulang.
            int awal = r.isPartOfStaticBatch ? r.subMeshStartIndex : 0;
            int banyak = r.isPartOfStaticBatch ? r.sharedMaterials.Length : m.subMeshCount;
            total += HitungSubMesh(m, awal, banyak);
            mesh++;
        }

        foreach (var sr in FindObjectsOfType<SkinnedMeshRenderer>())
        {
            var m = sr.sharedMesh;
            if (m == null || !sr.enabled) continue;
            total += HitungSubMesh(m, 0, m.subMeshCount);
            mesh++;
        }

        JumlahSegitiga = (int)total;
        _jumlahMesh = mesh;
    }

    static long HitungSubMesh(Mesh m, int awal, int banyak)
    {
        long t = 0;
        int akhir = Mathf.Min(awal + banyak, m.subMeshCount);
        for (int i = awal; i < akhir; i++) t += m.GetIndexCount(i) / 3;
        return t;
    }

    string TeksBatches => _batches.Valid ? _batches.LastValue.ToString() : "n/a";
    string TeksSetPass => _setPass.Valid ? _setPass.LastValue.ToString() : "n/a";

    void CatatTitikUkur()
    {
        Debug.Log($"[TITIK UKUR] {labelTitikUkur} | frame {FrameTimeMs:F2} ms | " +
                  $"segitiga {JumlahSegitiga:N0} ({PersenAnggaran:P1} anggaran) | " +
                  $"batches {TeksBatches} | setpass {TeksSetPass}");
    }

    void OnGUI()
    {
        if (!tampilkanPanel) return;

        bool msAman = FrameTimeMs <= AnggaranMs;
        float p = PersenAnggaran;
        string warnaMs = msAman ? "#00d1b2" : "#ff6b6b";
        string warnaTri = p < 0.7f ? "#00d1b2" : p < 1f ? "#f0a821" : "#ff6b6b";
        string status = p < 0.7f ? "masih lapang" : p < 1f ? "mendekati batas" : "MELAMPAUI ANGGARAN";
        float fps = FrameTimeMs > 0.01f ? 1000f / FrameTimeMs : 0f;

        string teks =
            "<color=#7A6BD8><b>PANEL KINERJA - KELOMPOK 3</b></color>\n\n" +
            $"Waktu per bingkai : <color={warnaMs}><b>{FrameTimeMs:F2} ms</b></color>" +
            $"  (anggaran {AnggaranMs:F2} ms @ {targetFps:F0} Hz)\n" +
            $"Laju              : {fps:F0} FPS\n" +
            $"Segitiga adegan   : <b>{JumlahSegitiga:N0}</b> dari {_jumlahMesh} mesh\n" +
            (hitungDuaMata ? $"Beban VR (x2)     : {BebanSegitiga:N0}\n" : "") +
            $"Anggaran segitiga : {anggaranSegitiga:N0}  ->  " +
            $"<color={warnaTri}>{p:P1} ({status})</color>\n" +
            $"Batches / SetPass : {TeksBatches} / {TeksSetPass}\n\n" +
            "<size=11>F1 sembunyikan panel  ·  F2 catat titik ukur</size>";

        var gaya = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.UpperLeft,
            fontSize = 13,
            richText = true,
            padding = new RectOffset(10, 10, 8, 8)
        };
        GUI.Box(new Rect(10, 10, 470, hitungDuaMata ? 190 : 172), teks, gaya);
    }
}
