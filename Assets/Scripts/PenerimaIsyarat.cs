using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

// Lapis pemakai data (Unity) untuk isyarat tubuh.
// Menerima 4 nilai dari lapis isyarat (pose.py) lewat UDP/JSON:
//   gesture_id (0 = tidak ada, 1..5), confidence (0..1), body_detected, timestamp
// lalu memutuskan kapan bertindak dan kapan menahan diri.
//
// Aturan keputusan:
//   - Bertindak hanya jika keyakinan >= ambangBertindak, isyaratnya BERBEDA dari yang terakhir
//     diterapkan, dan sudah lewat jedaMinimum sejak perubahan terakhir.
//   - Tubuh tidak terlihat atau isyarat 0: tahan keputusan terakhir (tidak mengubah apa pun).
//   - Data berhenti datang (lapis isyarat mati/terputus): terapkan "Stop semua" satu kali
//     karena itu kesalahan yang paling aman.
// Keyboard 1-5 di TrafficSignalController tetap berfungsi sebagai jalan lain.
//
// Pasang di GameObject kosong bernama "PenerimaIsyarat".
public class PenerimaIsyarat : MonoBehaviour
{
#pragma warning disable 0649   // field diisi oleh JsonUtility, bukan oleh kode
    [Serializable]
    private class DataIsyarat
    {
        public int gesture_id;
        public float confidence;
        public bool body_detected;
        public double timestamp;
    }
#pragma warning restore 0649

    [Header("Sambungan")]
    [SerializeField] private int port = 5065;
    [Tooltip("Centang kalau lapis isyarat dijalankan di komputer lain dalam satu jaringan")]
    [SerializeField] private bool terimaDariJaringan = false;
    [Tooltip("Detik tanpa data sebelum dianggap terputus")]
    [SerializeField] private float batasPutus = 1.0f;

    [Header("Keputusan")]
    [SerializeField] private TrafficSignalController signalController;
    [Range(0f, 1f)]
    [SerializeField] private float ambangBertindak = 0.65f;
    [Tooltip("Jeda minimum (detik) antara dua perubahan isyarat")]
    [SerializeField] private float jedaMinimum = 0.5f;
    [SerializeField] private bool stopSemuaSaatTerputus = true;

    [Header("Arti tiap isyarat (urutan 1 sampai 5)")]
    [SerializeField] private PoliceSignal[] petaIsyarat =
    {
        PoliceSignal.StopAll,     // 1 lengan kanan ke atas
        PoliceSignal.AllowSouth,  // 2 lengan kanan ke depan
        PoliceSignal.AllowEast,   // 3 lengan kiri ke samping
        PoliceSignal.AllowWest,   // 4 lengan kanan ke samping
        PoliceSignal.AllowAll     // 5 kedua lengan ke samping
    };

    [Header("Tampilan status (sementara, sampai panel menampilkannya)")]
    [SerializeField] private bool tampilkanStatus = true;
    [SerializeField] private KeyCode tombolStatus = KeyCode.F1;

    // ---- Nilai yang bisa dibaca skrip lain (misalnya panel UI) ----
    public bool Terhubung { get; private set; }
    public bool TubuhTerlihat { get; private set; }
    public int IsyaratTerbaca { get; private set; }
    public float Keyakinan { get; private set; }
    public int IsyaratDiterapkan { get; private set; }
    public string StatusKeputusan { get; private set; } = "Menunggu lapis isyarat";

    public static readonly string[] NamaIsyarat =
    {
        "-", "Stop semua", "Buka selatan", "Buka timur", "Buka barat", "Buka semua"
    };

    public event Action<int, PoliceSignal> IsyaratBerubah;

    // ---- Penerimaan di thread terpisah ----
    private UdpClient udp;
    private Thread thread;
    private volatile bool berjalan;
    private readonly object kunci = new object();
    private DataIsyarat dataTerbaru;
    private bool adaDataBaru;

    private float waktuDataTerakhir = -999f;
    private float waktuTerapTerakhir = -999f;
    private int isyaratTerakhirDiterapkan;
    private GUIStyle gayaStatus;

    private void OnEnable()
    {
        if (signalController == null)
            signalController = FindObjectOfType<TrafficSignalController>();

        if (petaIsyarat == null || petaIsyarat.Length != 5)
            Debug.LogWarning("[PenerimaIsyarat] Peta isyarat harus berisi tepat 5 nilai.");

        MulaiTerima();
    }

    private void OnDisable()
    {
        BerhentiTerima();
    }

    private void OnApplicationQuit()
    {
        BerhentiTerima();
    }

    private void MulaiTerima()
    {
        try
        {
            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            var alamat = terimaDariJaringan ? IPAddress.Any : IPAddress.Loopback;
            udp.Client.Bind(new IPEndPoint(alamat, port));
        }
        catch (Exception e)
        {
            Debug.LogError($"[PenerimaIsyarat] Port {port} tidak bisa dibuka: {e.Message}");
            udp = null;
            return;
        }

        berjalan = true;
        thread = new Thread(LoopTerima) { IsBackground = true, Name = "PenerimaIsyarat" };
        thread.Start();
        Debug.Log($"[PenerimaIsyarat] Mendengarkan UDP di port {port}");
    }

    private void BerhentiTerima()
    {
        berjalan = false;
        try { udp?.Close(); } catch { /* sudah tertutup */ }
        udp = null;

        if (thread != null && thread.IsAlive)
            thread.Join(200);
        thread = null;
    }

    private void LoopTerima()
    {
        var pengirim = new IPEndPoint(IPAddress.Any, 0);
        while (berjalan)
        {
            try
            {
                byte[] bytes = udp.Receive(ref pengirim);
                string json = Encoding.UTF8.GetString(bytes);
                var data = JsonUtility.FromJson<DataIsyarat>(json);
                if (data == null) continue;

                lock (kunci)
                {
                    dataTerbaru = data;
                    adaDataBaru = true;
                }
            }
            catch (SocketException) { if (!berjalan) break; }
            catch (ObjectDisposedException) { break; }
            catch (ArgumentException) { /* JSON rusak: abaikan paket ini */ }
            catch (Exception e)
            {
                if (berjalan) Debug.LogWarning($"[PenerimaIsyarat] Paket diabaikan: {e.Message}");
            }
        }
    }

    // ---- Keputusan di thread utama ----
    private void Update()
    {
        if (Input.GetKeyDown(tombolStatus)) tampilkanStatus = !tampilkanStatus;

        float sekarang = Time.unscaledTime;
        DataIsyarat data = null;

        lock (kunci)
        {
            if (adaDataBaru)
            {
                data = dataTerbaru;
                adaDataBaru = false;
            }
        }

        if (data != null)
        {
            waktuDataTerakhir = sekarang;
            Terhubung = true;
            TubuhTerlihat = data.body_detected;
            IsyaratTerbaca = data.gesture_id;
            Keyakinan = Mathf.Clamp01(data.confidence);
            Putuskan(data, sekarang);
        }
        else if (Terhubung && sekarang - waktuDataTerakhir > batasPutus)
        {
            Terhubung = false;
            TubuhTerlihat = false;
            IsyaratTerbaca = 0;
            Keyakinan = 0f;
            isyaratTerakhirDiterapkan = 0;
            StatusKeputusan = "Lapis isyarat terputus";

            if (stopSemuaSaatTerputus)
                Terapkan(1, sekarang, "Terputus: berhenti semua (aman)");
        }
    }

    private void Putuskan(DataIsyarat data, float sekarang)
    {
        if (!data.body_detected)
        {
            isyaratTerakhirDiterapkan = 0;    // isyarat yang sama boleh diterapkan lagi nanti
            StatusKeputusan = "Tubuh tidak terlihat: menahan keputusan terakhir";
            return;
        }

        if (data.gesture_id < 1 || data.gesture_id > 5)
        {
            isyaratTerakhirDiterapkan = 0;
            StatusKeputusan = "Tidak ada isyarat: menahan keputusan terakhir";
            return;
        }

        if (data.confidence < ambangBertindak)
        {
            StatusKeputusan = $"Ragu ({data.confidence:0.00} < {ambangBertindak:0.00}): menahan";
            return;
        }

        if (data.gesture_id == isyaratTerakhirDiterapkan)
        {
            StatusKeputusan = "Isyarat sama: tidak ada perubahan";
            return;
        }

        if (sekarang - waktuTerapTerakhir < jedaMinimum)
        {
            StatusKeputusan = "Menunggu jeda minimum";
            return;
        }

        if (GameFlow.Instance != null && !GameFlow.Instance.BolehIsyarat)
        {
            StatusKeputusan = "Isyarat belum aktif (pindah ke tengah dulu)";
            return;
        }

        Terapkan(data.gesture_id, sekarang, "Diterapkan");
    }

    private void Terapkan(int gestureId, float sekarang, string keterangan)
    {
        if (signalController == null)
        {
            StatusKeputusan = "TrafficSignalController belum diisi";
            return;
        }
        if (petaIsyarat == null || gestureId < 1 || gestureId > petaIsyarat.Length)
            return;
        if (GameFlow.Instance != null && !GameFlow.Instance.BolehIsyarat)
            return;

        PoliceSignal sinyal = petaIsyarat[gestureId - 1];
        signalController.ApplySignal(sinyal);

        isyaratTerakhirDiterapkan = gestureId;
        IsyaratDiterapkan = gestureId;
        waktuTerapTerakhir = sekarang;
        StatusKeputusan = $"{keterangan}: {NamaIsyarat[gestureId]}";

        IsyaratBerubah?.Invoke(gestureId, sinyal);
    }

    // ---- Tampilan status sederhana (bisa dimatikan dengan F1) ----
    private void OnGUI()
    {
        if (!tampilkanStatus || GameFlow.Instance?.GameOverAktif == true) return;

        if (gayaStatus == null)
        {
            var latar = new Texture2D(1, 1);
            latar.SetPixel(0, 0, new Color(0.478f, 0.420f, 0.847f, 0.9f)); // 7A6BD8
            latar.Apply();
            gayaStatus = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 14,
                wordWrap = true,
                padding = new RectOffset(10, 10, 8, 8),
                normal = { background = latar, textColor = Color.white }
            };
        }

        string koneksi = Terhubung ? "Terhubung" : "Terputus (jalankan pose.py)";
        string tubuh = Terhubung ? (TubuhTerlihat ? "terlihat" : "tidak terlihat") : "-";
        string terbaca = IsyaratTerbaca > 0 && IsyaratTerbaca < NamaIsyarat.Length
            ? NamaIsyarat[IsyaratTerbaca] : "-";

        string teks =
            $"Lapis isyarat: {koneksi}\n" +
            $"Tubuh: {tubuh}\n" +
            $"Isyarat terbaca: {terbaca}\n" +
            $"Keyakinan: {Keyakinan:0.00}  (ambang {ambangBertindak:0.00})\n" +
            $"Keputusan: {StatusKeputusan}\n" +
            $"F1: sembunyikan";

        var isi = new GUIContent(teks);
        float lebar = Mathf.Min(Mathf.Ceil(gayaStatus.CalcSize(isi).x), Screen.width * 0.36f);
        float tinggi = Mathf.Ceil(gayaStatus.CalcHeight(isi, lebar));
        GUI.Box(new Rect(10f, 10f, lebar, tinggi), isi, gayaStatus);
    }
}
