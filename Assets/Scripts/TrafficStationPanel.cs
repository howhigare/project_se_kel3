using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class TrafficStationPanel : MonoBehaviour
{
    [SerializeField] private TrafficSignalController signals;
    [SerializeField] private Camera viewCamera;

    private static readonly Color Accent = new Color32(122, 107, 216, 255);
    private RectTransform surface;
    private Font font;
    private Text lanes;
    private Text tracking;
    private Text metrics;
    private ProfilerRecorder triangles;
    private float elapsed;
    private int frames;

    private void Start()
    {
        if (signals == null) signals = FindObjectOfType<TrafficSignalController>();
        if (viewCamera == null) viewCamera = Camera.main;

        var canvasObject = new GameObject("Panel Persimpangan", typeof(RectTransform),
            typeof(Canvas), typeof(GraphicRaycaster));
        surface = (RectTransform)canvasObject.transform;
        surface.SetParent(transform, false);
        surface.sizeDelta = new Vector2(720, 580);
        surface.localScale = Vector3.one * 0.0025f;
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = viewCamera;

        if (FindObjectOfType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var background = canvasObject.AddComponent<Image>();
        background.color = Accent;
        background.raycastTarget = false;

        Label(surface, "KONTROL PERSIMPANGAN", 0, 245, 670, 50, 38, true);
        Label(surface, "Klik tombol atau tekan 1–5 untuk memberi aba-aba.", 0, 193, 670, 36, 24);
        lanes = Label(surface, "", 0, 151, 670, 38, 23, true);
        AddButton("1   Stop semua", PoliceSignal.StopAll, 0, 88, 640);
        AddButton("2   Buka selatan", PoliceSignal.AllowSouth, -165, 8, 310);
        AddButton("3   Buka timur", PoliceSignal.AllowEast, 165, 8, 310);
        AddButton("4   Buka barat", PoliceSignal.AllowWest, -165, -72, 310);
        AddButton("5   Buka semua", PoliceSignal.AllowAll, 165, -72, 310);
        tracking = Label(surface, "Gestur belum terhubung · kontrol manual tersedia",
            0, -135, 670, 36, 22);
        Label(surface, "F3   Tampilkan/sembunyikan kinerja", 0, -173, 670, 36, 22);
        metrics = Label(surface, "", 0, -225, 670, 65, 24, true);
        metrics.gameObject.SetActive(false);
    }

    private void OnEnable()
    {
        triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
    }

    private void OnDisable()
    {
        triangles.Dispose();
    }

    private void Update()
    {
        if (signals != null)
        {
            lanes.text = $"Selatan: {Status(signals.SouthAllowed)}   •   " +
                $"Timur: {Status(signals.EastAllowed)}   •   Barat: {Status(signals.WestAllowed)}";
        }
        else
        {
            lanes.text = "Pengatur lalu lintas belum terpasang";
        }

        if (Input.GetKeyDown(KeyCode.F3))
        {
            metrics.gameObject.SetActive(!metrics.gameObject.activeSelf);
            elapsed = 0;
            frames = 0;
            metrics.text = "Mengukur kinerja…";
        }

        if (!metrics.gameObject.activeSelf) return;
        elapsed += Time.unscaledDeltaTime;
        frames++;
        if (elapsed < 0.5f) return;

        string triangleCount = triangles.Valid && triangles.Count > 0
            ? $"{triangles.LastValue:N0}"
            : "tidak tersedia";
        metrics.text = $"Waktu per bingkai: {elapsed * 1000f / frames:F1} ms\n" +
            $"Segitiga dirender: {triangleCount} · Anggaran: 180.000";
        elapsed = 0;
        frames = 0;
    }

    // Panggil dari penerima data Unity pada thread utama, dengan skor 0–1 dari pelacak.
    public void SetTrackingStatus(bool trackingAvailable, float confidence)
    {
        if (tracking == null) return;
        tracking.text = trackingAvailable
            ? $"Pelacakan aktif · Keyakinan {Mathf.Clamp01(confidence):P0}"
            : "Pelacakan terputus · gunakan kontrol manual";
    }

    private static string Status(bool allowed) => allowed ? "Jalan" : "Stop";

    private void AddButton(string caption, PoliceSignal signal, float x, float y, float width)
    {
        var rect = Element(surface, caption, x, y, width, 66);
        var face = rect.gameObject.AddComponent<Image>();
        face.color = new Color32(35, 29, 71, 255);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = face;
        button.interactable = signals != null;
        button.onClick.AddListener(() => signals.ApplySignal(signal));
        Label(rect, caption, 0, 0, width, 66, 28, true);
    }

    private Text Label(RectTransform parent, string caption, float x, float y,
        float width, float height, int size, bool bold = false)
    {
        var label = Element(parent, "Teks", x, y, width, height).gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        label.color = Color.white;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        label.text = caption;
        return label;
    }

    private static RectTransform Element(RectTransform parent, string name, float x, float y,
        float width, float height)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }
}
