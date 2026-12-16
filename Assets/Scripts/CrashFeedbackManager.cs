using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class CrashFeedbackManager : MonoBehaviour
{
    [SerializeField] private Camera targetCamera;
    [SerializeField] private float shakeDuration = 0.28f;
    [SerializeField] private float maximumShake = 0.35f;
    [SerializeField] private float hitStopDuration = 0.06f;
    [SerializeField, Range(0.05f, 1f)] private float hitStopScale = 0.3f;
    [SerializeField] private float vignetteFlashDuration = 0.25f;
    [SerializeField, Range(0f, 1f)] private float maximumFlashAlpha = 0.38f;

    [Header("Audio Kecelakaan")]
    [Tooltip("AudioSource untuk suara tabrakan mobil")]
    [SerializeField] private AudioSource crashAudioSource;
    [Tooltip("Opsional: bisa diisi di sini atau langsung di AudioSource di atas")]
    [SerializeField] private AudioClip crashClip;
    [Tooltip("AudioSource untuk suara sirene saat kecelakaan terjadi")]
    [SerializeField] private AudioSource sireneAudioSource;
    [Tooltip("Opsional: bisa diisi di sini atau langsung di AudioSource di atas")]
    [SerializeField] private AudioClip sireneClip;
    [SerializeField] private float crashAudioCooldown = 0.4f;

    private Coroutine shakeRoutine;
    private Coroutine flashRoutine;
    private GUIStyle flashStyle;
    private float flashAlpha;
    private float lastHitStopTime = -10f;
    private float lastCrashAudioTime = -10f;

    private void Awake()
    {
        if (crashAudioSource == null)
        {
            crashAudioSource = gameObject.AddComponent<AudioSource>();
            crashAudioSource.playOnAwake = false;
        }
        if (sireneAudioSource == null)
        {
            sireneAudioSource = gameObject.AddComponent<AudioSource>();
            sireneAudioSource.playOnAwake = false;
        }
    }

    private void Start()
    {
        if (GameFlow.Instance != null)
        {
            GameFlow.Instance.SimulasiDimulai += HentikanSirene;
            GameFlow.Instance.SimulasiBerakhir += SaatSimulasiBerakhir;
        }
    }

    private void OnDestroy()
    {
        if (GameFlow.Instance != null)
        {
            GameFlow.Instance.SimulasiDimulai -= HentikanSirene;
            GameFlow.Instance.SimulasiBerakhir -= SaatSimulasiBerakhir;
        }
    }

    private void SaatSimulasiBerakhir(bool tampilkanRingkasan)
    {
        if (!tampilkanRingkasan)
            HentikanSirene();
    }

    public void HentikanSirene()
    {
        if (sireneAudioSource != null && sireneAudioSource.isPlaying)
            sireneAudioSource.Stop();
    }

    private Camera GetActiveCamera()
    {
        if (targetCamera != null && targetCamera.isActiveAndEnabled)
            return targetCamera;
        if (Camera.main != null && Camera.main.isActiveAndEnabled)
            return Camera.main;
        foreach (var cam in Camera.allCameras)
            if (cam.isActiveAndEnabled) return cam;
        return null;
    }

    public void PlayImpact(Vector3 worldPosition)
    {
        PlayCrashAudio();

        Camera cam = GetActiveCamera();
        float intensity = 0.85f;
        if (cam != null)
        {
            float distance = Vector3.Distance(cam.transform.position, worldPosition);
            intensity = Mathf.Clamp(1f - distance / 55f, 0.25f, 1f);
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            shakeRoutine = StartCoroutine(Shake(cam, intensity));
        }

        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(Flash(intensity));

        if (Time.unscaledTime - lastHitStopTime > 0.5f)
            StartCoroutine(HitStop());
    }

    private void PlayCrashAudio()
    {
        if (crashAudioSource != null && Time.unscaledTime - lastCrashAudioTime >= crashAudioCooldown)
        {
            lastCrashAudioTime = Time.unscaledTime;
            if (crashClip != null)
                crashAudioSource.PlayOneShot(crashClip);
            else if (crashAudioSource.clip != null)
                crashAudioSource.Play();
        }

        if (sireneAudioSource != null && !sireneAudioSource.isPlaying)
        {
            if (sireneClip != null)
            {
                sireneAudioSource.clip = sireneClip;
                sireneAudioSource.Play();
            }
            else if (sireneAudioSource.clip != null)
            {
                sireneAudioSource.Play();
            }
        }
    }

    private IEnumerator Shake(Camera cam, float intensity)
    {
        Vector3 prevOffset = Vector3.zero;
        float t = 0f;
        while (t < shakeDuration && cam != null)
        {
            t += Time.unscaledDeltaTime;
            float fade = 1f - t / shakeDuration;
            Vector3 offset = Random.insideUnitSphere * maximumShake * intensity * fade;
            cam.transform.localPosition += offset - prevOffset;
            prevOffset = offset;
            yield return null;
        }
        if (cam != null)
            cam.transform.localPosition -= prevOffset;
        shakeRoutine = null;
    }

    private IEnumerator HitStop()
    {
        lastHitStopTime = Time.unscaledTime;
        float oldScale = Time.timeScale;
        Time.timeScale = Mathf.Min(oldScale, hitStopScale);
        yield return new WaitForSecondsRealtime(hitStopDuration);
        Time.timeScale = oldScale;
    }

    private IEnumerator Flash(float intensity)
    {
        float t = 0f;
        while (t < vignetteFlashDuration)
        {
            t += Time.unscaledDeltaTime;
            float fade = 1f - t / vignetteFlashDuration;
            flashAlpha = maximumFlashAlpha * intensity * fade;
            yield return null;
        }
        flashAlpha = 0f;
        flashRoutine = null;
    }

    private void OnGUI()
    {
        if (flashAlpha <= 0f || GameFlow.Instance?.GameOverAktif == true) return;
        if (flashStyle == null)
        {
            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            flashStyle = new GUIStyle { normal = { background = tex } };
        }
        Color old = GUI.color;
        GUI.color = new Color(1f, 0.08f, 0.05f, flashAlpha);
        GUI.Box(new Rect(0, 0, Screen.width, Screen.height), GUIContent.none, flashStyle);
        GUI.color = old;
    }
}

