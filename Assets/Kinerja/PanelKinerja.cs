// =============================================================================
// PanelKinerja.cs - Kelompok 3, Komponen 4.5 Pengukuran dan Anggaran
// Menampilkan waktu per bingkai (ms), jumlah segitiga yang digambar, dan efek LOD,
// dibandingkan dengan anggaran kelompok (180.000 segitiga, 90 Hz).
//
// F3 : tampilkan / sembunyikan panel
// F2 : catat titik ukur ke Console (untuk tabel sebelum-sesudah)
// Panel dibuat otomatis saat Play di scene Nyoba, jadi scene tidak perlu diubah.
// =============================================================================
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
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
    public KeyCode tombolPanel = KeyCode.F3;
    public KeyCode tombolTitikUkur = KeyCode.F2;
    public bool tampilkanPanel = true;
    [Tooltip("Label yang ikut dicetak saat F2, misal: Sebelum LOD / Sesudah LOD")]
    public string labelTitikUkur = "Sebelum LOD";

    [Header("Tampilan")]
    public float posisiY = 8f; // jarak dari tepi atas layar

    [Header("Penghitungan")]
    [Range(0.25f, 5f)] public float jedaHitungSegitiga = 0.5f;

    // --- nilai yang boleh dibaca script lain ---
    public float FrameTimeMs { get; private set; }
    public int JumlahSegitiga { get; private set; }   // yang benar-benar digambar (sudah kena LOD)
    public int SegitigaTanpaLod { get; private set; } // seandainya semua objek ber-LOD pakai LOD0
    public int JumlahGrupLod { get; private set; }
    public int JumlahGrupCulled { get; private set; }
    public int BebanSegitiga => hitungDuaMata ? JumlahSegitiga * 2 : JumlahSegitiga;
    public float PersenAnggaran => anggaranSegitiga > 0 ? (float)BebanSegitiga / anggaranSegitiga : 0f;
    public float AnggaranMs => 1000f / targetFps;
    public float PersenHemat => SegitigaTanpaLod > 0 ? 1f - (float)JumlahSegitiga / SegitigaTanpaLod : 0f;

    int _jumlahMesh;
    float _akumulasi, _waktuHitungBerikut;
    int _hitunganFrame;
    ProfilerRecorder _batches, _setPass;
    readonly HashSet<Renderer> _rendererLod = new HashSet<Renderer>();
    Texture2D _latar;

    // Panel dibuat otomatis saat Play di scene Nyoba (tidak perlu ditaruh di Hierarchy)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void BuatOtomatis()
    {
        if (SceneManager.GetActiveScene().name != "Nyoba") return;
        if (FindObjectOfType<PanelKinerja>() != null) return;
        new GameObject("PanelKinerja (otomatis)").AddComponent<PanelKinerja>();
    }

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
        long digambar = 0, tanpaLod = 0;
        int mesh = 0, grupAktif = 0, culled = 0;
        _rendererLod.Clear();
        Camera cam = KameraAktif();

        // 1) Objek yang punya LOD Group: hitung hanya tingkat yang sedang aktif
        foreach (var g in FindObjectsOfType<LODGroup>())
        {
            if (!g.enabled) continue;
            LOD[] lods = g.GetLODs();
            if (lods.Length == 0) continue;
            grupAktif++;

            foreach (var lod in lods)
                foreach (var r in lod.renderers)
                    if (r != null) _rendererLod.Add(r);

            tanpaLod += HitungRenderer(lods[0].renderers, ref mesh, false);

            int tingkat = TingkatAktif(g, lods, cam);
            if (tingkat < 0) culled++; // terlalu jauh, tidak digambar
            else digambar += HitungRenderer(lods[tingkat].renderers, ref mesh, true);
        }

        // 2) Objek biasa (tanpa LOD Group)
        foreach (var r in FindObjectsOfType<Renderer>())
        {
            if (_rendererLod.Contains(r)) continue;
            long t = SegitigaDari(r);
            if (t <= 0) continue;
            digambar += t;
            tanpaLod += t;
            mesh++;
        }

        JumlahSegitiga = (int)digambar;
        SegitigaTanpaLod = (int)tanpaLod;
        JumlahGrupLod = grupAktif;
        JumlahGrupCulled = culled;
        _jumlahMesh = mesh;
    }

    static long HitungRenderer(Renderer[] rs, ref int mesh, bool tambahMesh)
    {
        long total = 0;
        foreach (var r in rs)
        {
            long t = SegitigaDari(r);
            if (t <= 0) continue;
            total += t;
            if (tambahMesh) mesh++;
        }
        return total;
    }

    static long SegitigaDari(Renderer r)
    {
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return 0;

        if (r is SkinnedMeshRenderer sr)
            return sr.sharedMesh != null ? HitungSubMesh(sr.sharedMesh, 0, sr.sharedMesh.subMeshCount) : 0;

        if (r is MeshRenderer mr)
        {
            var mf = mr.GetComponent<MeshFilter>();
            var m = mf != null ? mf.sharedMesh : null;
            if (m == null) return 0;
            // Objek static batching memakai satu mesh gabungan; hitung sub-mesh miliknya saja
            int awal = mr.isPartOfStaticBatch ? mr.subMeshStartIndex : 0;
            int banyak = mr.isPartOfStaticBatch ? mr.sharedMaterials.Length : m.subMeshCount;
            return HitungSubMesh(m, awal, banyak);
        }
        return 0;
    }

    // Ambil kamera yang sedang aktif (FPS di pos, KameraAtas di tengah)
    static Camera KameraAktif()
    {
        if (Camera.main != null) return Camera.main;
        Camera terpilih = null;
        foreach (var k in Camera.allCameras)
            if (terpilih == null || k.depth > terpilih.depth) terpilih = k;
        return terpilih;
    }

    // Menentukan tingkat LOD yang aktif dari ukuran objek di layar (meniru cara Unity)
    static int TingkatAktif(LODGroup g, LOD[] lods, Camera cam)
    {
        if (cam == null) return 0;
        Transform t = g.transform;
        Vector3 s = t.lossyScale;
        float skala = Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
        float ukuran = g.size * skala;
        float jarak = Mathf.Max(0.001f,
            Vector3.Distance(cam.transform.position, t.TransformPoint(g.localReferencePoint)));

        float tinggiRelatif = cam.orthographic
            ? ukuran / (2f * cam.orthographicSize)
            : ukuran / (2f * jarak * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
        tinggiRelatif *= QualitySettings.lodBias;

        for (int i = 0; i < lods.Length; i++)
            if (tinggiRelatif >= lods[i].screenRelativeTransitionHeight) return i;
        return -1; // culled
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
                  $"segitiga digambar {JumlahSegitiga:N0} ({PersenAnggaran:P1} anggaran) | " +
                  $"tanpa LOD {SegitigaTanpaLod:N0} | hemat {PersenHemat:P1} | " +
                  $"grup LOD {JumlahGrupLod} (culled {JumlahGrupCulled}) | " +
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
            "<b>PANEL KINERJA - KELOMPOK 3</b>\n\n" +
            $"Waktu per bingkai : <color={warnaMs}><b>{FrameTimeMs:F2} ms</b></color>" +
            $"  (anggaran {AnggaranMs:F2} ms @ {targetFps:F0} Hz)\n" +
            $"Laju              : {fps:F0} FPS\n" +
            $"Segitiga digambar : <b>{JumlahSegitiga:N0}</b> dari {_jumlahMesh} mesh\n" +
            $"Tanpa LOD (LOD0)  : {SegitigaTanpaLod:N0}  ->  hemat {PersenHemat:P1}\n" +
            $"Grup LOD          : {JumlahGrupLod} (culled {JumlahGrupCulled})\n" +
            (hitungDuaMata ? $"Beban VR (x2)     : {BebanSegitiga:N0}\n" : "") +
            $"Anggaran segitiga : {anggaranSegitiga:N0}  ->  " +
            $"<color={warnaTri}>{p:P1} ({status})</color>\n" +
            $"Batches / SetPass : {TeksBatches} / {TeksSetPass}\n\n" +
            "<size=11>F3 sembunyikan panel  ·  F2 catat titik ukur</size>";

        if (_latar == null)
        {
            _latar = new Texture2D(1, 1);
            _latar.SetPixel(0, 0, new Color32(122, 107, 216, 230)); // ungu seperti panel Sayyid
            _latar.Apply();
        }

        var gaya = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.UpperLeft,
            fontSize = 13,
            richText = true,
            padding = new RectOffset(10, 10, 8, 8)
        };
        gaya.normal.background = _latar;
        gaya.normal.textColor = Color.white;

        float lebar = 470f, tinggi = hitungDuaMata ? 232f : 215f;
        float skala = Mathf.Min(0.82f, Screen.width * 0.35f / lebar);
        float posisiX = Screen.width - lebar * skala - 10f;
        Matrix4x4 matriksAwal = GUI.matrix;
        try
        {
            GUIUtility.ScaleAroundPivot(Vector2.one * skala, new Vector2(posisiX, posisiY));
            GUI.Box(new Rect(posisiX, posisiY, lebar, tinggi), teks, gaya);
        }
        finally
        {
            GUI.matrix = matriksAwal;
        }
    }
}
