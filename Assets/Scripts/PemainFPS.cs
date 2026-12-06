using UnityEngine;

// Gerak orang pertama: WASD untuk jalan, mouse untuk menoleh.
// Fisika (CharacterController) hanya aktif saat bisa berjalan (mode Jelajah).
// Di tengah (mode Atur) karakter diletakkan persis di TitikTengah tanpa fisika.
[RequireComponent(typeof(CharacterController))]
public class PemainFPS : MonoBehaviour
{
    [Header("Referensi")]
    [Tooltip("Main Camera, dijadikan anak dari karakter di posisi mata")]
    public Transform kamera;

    [Header("Gerak")]
    public float kecepatanJalan = 3f;      // meter per detik (1 unit = 1 m)
    public float gravitasi = -9.81f;

    [Header("Menoleh")]
    public float sensitivitasMouse = 2f;
    public float batasMenunduk = 80f;      // derajat

    // Diatur oleh GameFlow
    [HideInInspector] public bool bolehJalan = true;
    [HideInInspector] public bool bolehMenoleh = true;

    bool modeKursorKunci = true;

    CharacterController cc;
    float pitch;        // sudut menunduk/mendongak kamera
    float kecepatanY;   // kecepatan jatuh

    void Awake()
    {
        cc = GetComponent<CharacterController>();

        // Ukuran kapsul diatur dari kode supaya pas dengan telapak kaki
        cc.height = 1.8f;
        cc.radius = 0.3f;
        cc.center = new Vector3(0f, 0.9f, 0f);
    }

    void Update()
    {
        if (modeKursorKunci)
        {
            // Esc melepas kursor, klik kiri menguncinya lagi
            if (Input.GetKeyDown(KeyCode.Escape)) KunciKursor(false);
            if (Input.GetMouseButtonDown(0)) KunciKursor(true);
        }

        bool sedangMenoleh = modeKursorKunci
            ? Cursor.lockState == CursorLockMode.Locked
            : Input.GetMouseButton(1);                 // tahan klik kanan

        if (bolehMenoleh && sedangMenoleh) Menoleh();
        Gerak();
    }

    // Dipanggil GameFlow saat berganti mode
    public void AturModeKursor(bool kunci)
    {
        modeKursorKunci = kunci;
        KunciKursor(kunci);
    }

    // Dipanggil GameFlow: fisika hanya aktif saat bisa berjalan
    public void AturFisika(bool aktif)
    {
        cc.enabled = aktif;
        kecepatanY = 0f;
    }

    void Menoleh()
    {
        float mx = Input.GetAxis("Mouse X") * sensitivitasMouse;
        float my = Input.GetAxis("Mouse Y") * sensitivitasMouse;

        transform.Rotate(0f, mx, 0f);                                  // badan berputar kiri-kanan
        pitch = Mathf.Clamp(pitch - my, -batasMenunduk, batasMenunduk);
        kamera.localEulerAngles = new Vector3(pitch, 0f, 0f);          // kamera menunduk-mendongak
    }

    void Gerak()
    {
        // Di tengah fisika dimatikan: karakter diam di TitikTengah, tanpa gravitasi
        if (!cc.enabled) return;

        Vector3 gerak = Vector3.zero;

        if (bolehJalan)
        {
            float x = 0f, z = 0f;
            if (Input.GetKey(KeyCode.W)) z += 1f;
            if (Input.GetKey(KeyCode.S)) z -= 1f;
            if (Input.GetKey(KeyCode.D)) x += 1f;
            if (Input.GetKey(KeyCode.A)) x -= 1f;

            gerak = (transform.right * x + transform.forward * z).normalized * kecepatanJalan;
        }

        // Gravitasi supaya karakter menapak di tanah saat berjalan
        if (cc.isGrounded && kecepatanY < 0f) kecepatanY = -2f;
        kecepatanY += gravitasi * Time.deltaTime;
        gerak.y = kecepatanY;

        cc.Move(gerak * Time.deltaTime);
    }

    // Dipanggil GameFlow saat teleport
    public void PindahKe(Transform titik)
    {
        // CharacterController harus dimatikan dulu, kalau tidak posisinya ditimpa balik
        cc.enabled = false;
        transform.SetPositionAndRotation(titik.position, Quaternion.Euler(0f, titik.eulerAngles.y, 0f));
        pitch = 0f;
        kamera.localEulerAngles = Vector3.zero;
        kecepatanY = 0f;
        cc.enabled = true;
    }

    void KunciKursor(bool kunci)
    {
        Cursor.lockState = kunci ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !kunci;
    }
}