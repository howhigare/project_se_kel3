using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class TrafficStationPanel : MonoBehaviour
{
    [SerializeField] private TrafficSignalController signals;
    private static readonly Color Purple = new Color32(122,107,216,247);
    private static readonly Color Dark = new Color32(47,39,88,235);
    private readonly Text[] states = new Text[3];
    private readonly Image[] choices = new Image[5];
    private Canvas hud;
    private GameObject normalPanels;
    private GameObject gameOverPanel;
    private CanvasGroup prompt;
    private AudioSource audioSource;
    private AudioClip click;
    private Texture2D texture;
    private Sprite rounded;
    private Font font;
    private bool started;

    private void Start()
    {
        if (!signals) signals = FindObjectOfType<TrafficSignalController>();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        rounded = MakeRoundedSprite();
        var root = new GameObject("Panel Persimpangan", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        hud = root.GetComponent<Canvas>();
        hud.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(933,568);
        scaler.matchWidthOrHeight = 0;
        if (!FindObjectOfType<EventSystem>())
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        var canvasRect = (RectTransform)root.transform;
        var surface = Element(canvasRect, "Panel simulasi", 0, 0, 0, 0);
        surface.anchorMin = Vector2.zero;
        surface.anchorMax = Vector2.one;
        normalPanels = surface.gameObject;

        var gameOver = Box(canvasRect, "Game Over", 0, 0, 300, 150, Purple);
        Label(gameOver, "Simulasi Berakhir", 0, 43, 280, 40, 28, true);
        var kembali = ButtonAt(gameOver, "Kembali", 0, -2, 146, 42, 20);
        kembali.onClick.AddListener(() => GameFlow.Instance?.KembaliSetelahGameOver());
        Label(gameOver, "Tekan \"Enter\" untuk kembali ke pos awal", 0, -45, 280, 24, 13);
        gameOverPanel = gameOver.gameObject;
        gameOverPanel.SetActive(false);
        var status = Box(surface,"Status jalur",0,0,314,110,Purple);
        Anchor(status, new Vector2(0.5f, 1f), 0f, -8f);
        status.localScale = Vector3.one * 0.74f;
        Label(status,"Status jalur",0,32,300,36,16,true);
        Box(status,"Garis",0,11,312,1,new Color(1,1,1,0.4f));
        string[] names = {"Selatan","Timur","Barat"};
        for (int i=0;i<names.Length;i++)
        {
            float x = (i-1)*103;
            Label(status,names[i],x,-12,100,24,16,true);
            states[i] = Label(status,"",x,-34,100,24,16,true);
        }
        var bar = Box(surface,"Kontrol jalur",0,0,708,58,new Color32(122,107,216,196));
        Anchor(bar,new Vector2(0.5f,0),0,4);
        bar.localScale = Vector3.one * 0.9f;
        string[] captions = {"Stop semua","Buka selatan","Buka timur","Buka barat","Buka semua"};
        for (int i=0;i<captions.Length;i++)
        {
            var signal = (PoliceSignal)i;
            var button = ButtonAt(bar,(i+1)+" · "+captions[i],(i-2)*140,0,134,42,14);
            choices[i] = (Image)button.targetGraphic;
            button.onClick.AddListener(() => { if (signals) signals.ApplySignal(signal); });
        }
        var center = Element(surface,"Mulai simulasi",0,0,220,90);
        prompt = center.gameObject.AddComponent<CanvasGroup>();
        var start = ButtonAt(center,"Mulai",0,0,146,46,22);
        start.targetGraphic.color = Purple;
        start.onClick.AddListener(Begin);
        var hint = Label(center,"klik tombol mulai/tekan enter",0,-36,220,22,13);
        hint.gameObject.AddComponent<Shadow>();
        audioSource = root.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        var samples = new float[2646];
        for (int i=0;i<samples.Length;i++)
        {
            float t = i/44100f;
            samples[i] = 0.4f * Mathf.Sin(2*Mathf.PI*(900*t-3000*t*t)) *
                Mathf.Min(1,i/32f) * Mathf.Exp(-100*t);
        }
        click = AudioClip.Create("Klik Mulai",samples.Length,1,44100,false);
        click.SetData(samples,0);
    }

    private void Begin()
    {
        if (started) return;
        var flow = GameFlow.Instance;
        if (flow)
        {
            if (!flow.BolehIsyarat) return;
            if (!flow.SimulasiBerjalan) flow.MulaiSimulasi();
        }
        started = true;
        prompt.blocksRaycasts = prompt.interactable = false;
        audioSource.PlayOneShot(click);
    }

    private void LateUpdate()
    {
        var flow = GameFlow.Instance;
        bool gameOver = flow && flow.GameOverAktif;
        gameOverPanel.SetActive(gameOver);
        normalPanels.SetActive(!gameOver);
        hud.enabled = gameOver || !flow || flow.BolehIsyarat;
        if (gameOver || !hud.enabled)
        {
            if (flow && !flow.SimulasiBerjalan)
            {
                started = false;
                prompt.alpha = 1;
                prompt.blocksRaycasts = prompt.interactable = true;
            }
            return;
        }
        if ((flow && flow.SimulasiBerjalan) || Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter)) Begin();
        if (started) prompt.alpha = Mathf.MoveTowards(prompt.alpha,0,Time.unscaledDeltaTime/0.22f);
        int mask = 0;
        for (int i=0;i<3;i++)
        {
            TrafficDirection dir = (TrafficDirection)i;
            bool terobos = signals && signals.IsDirectionTerobos(dir);
            bool open = signals && (i==0 ? signals.SouthAllowed : i==1 ? signals.EastAllowed : signals.WestAllowed);
            if (open) mask |= 1 << i;
            states[i].text = !signals ? "–" : (terobos ? "Terobos!" : (open ? "Buka" : "Tutup"));
            states[i].color = terobos ? new Color32(255,140,90,255) : (open ? new Color32(143,255,211,255) : new Color32(255,201,222,255));
        }
        int active = mask==7 ? 4 : mask==4 ? 3 : mask;
        for (int i=0;i<choices.Length;i++) choices[i].color = signals && i==active ? Purple : Dark;
    }

    private Button ButtonAt(RectTransform parent,string caption,float x,float y,float w,float h,int size)
    {
        var rect = Box(parent,caption,x,y,w,h,Dark);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.targetGraphic.raycastTarget = true;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        Label(rect,caption,0,0,w,h,size,true);
        return button;
    }

    private RectTransform Box(RectTransform parent,string name,float x,float y,float w,float h,Color color)
    {
        var rect = Element(parent,name,x,y,w,h);
        var face = rect.gameObject.AddComponent<Image>();
        face.sprite = rounded;
        face.type = Image.Type.Sliced;
        face.color = color;
        face.raycastTarget = false;
        return rect;
    }

    private static void Anchor(RectTransform rect,Vector2 corner,float x,float y)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = corner;
        rect.anchoredPosition = new Vector2(x,y);
    }

    private Sprite MakeRoundedSprite()
    {
        const int size = 32;
        texture = new Texture2D(size,size,TextureFormat.RGBA32,false);
        texture.wrapMode = TextureWrapMode.Clamp;
        for (int y=0;y<size;y++)
            for (int x=0;x<size;x++)
            {
                var d = new Vector2(Mathf.Max(0,Mathf.Abs(x-15.5f)-3.5f),
                    Mathf.Max(0,Mathf.Abs(y-15.5f)-3.5f));
                texture.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(12.5f-d.magnitude)));
            }
        texture.Apply();
        return Sprite.Create(texture,new Rect(0,0,size,size),Vector2.one*0.5f,100,0,
            SpriteMeshType.FullRect,Vector4.one*13);
    }

    private void OnDisable() { if (hud) hud.gameObject.SetActive(false); }
    private void OnEnable() { if (hud) hud.gameObject.SetActive(true); }
    private void OnDestroy()
    {
        if (hud) Destroy(hud.gameObject);
        if (click) Destroy(click);
        if (rounded) Destroy(rounded);
        if (texture) Destroy(texture);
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
