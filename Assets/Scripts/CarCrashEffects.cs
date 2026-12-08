using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class CarCrashEffects : MonoBehaviour
{
    [Header("Crash feedback")]
    [SerializeField] private ParticleSystem sparksPrefab;
    [SerializeField] private ParticleSystem smokePrefab;
    [SerializeField] private TrailRenderer[] skidTrails;
    [SerializeField] private float despawnDelay = 8f;
    [SerializeField] private float minimumImpactForEffects = 2f;
    [SerializeField] private bool enableHazardBlink = true;
    [SerializeField] private Renderer[] hazardRenderers;
    [SerializeField] private Color hazardColor = new Color(1f, 0.35f, 0.02f);
    [SerializeField] private float blinkRate = 3f;

    private bool triggered;
    private MaterialPropertyBlock block;
    private static Material defaultParticleMaterial;
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    public void TriggerCrash(float impactSpeed)
    {
        if (triggered) return;
        triggered = true;
        if (impactSpeed >= minimumImpactForEffects) SpawnSparks();
        SpawnSmoke();
        if (skidTrails != null)
            foreach (var trail in skidTrails)
                if (trail != null) trail.emitting = true;
        StartCoroutine(CrashSequence());
    }

    private void SpawnSparks()
    {
        Vector3 point = transform.position + transform.forward * 1.2f + Vector3.up * 0.5f;
        Vector3 normal = Vector3.up;
        var hits = Physics.OverlapSphere(transform.position, 2.5f);
        foreach (var hit in hits)
        {
            if (hit.transform.root != transform.root && hit.GetComponentInParent<CarAgent>() != null)
            {
                point = hit.ClosestPoint(transform.position);
                Vector3 dir = transform.position - point;
                if (dir.sqrMagnitude > 0.001f) normal = dir.normalized;
                break;
            }
        }

        if (sparksPrefab != null)
        {
            var fx = Instantiate(sparksPrefab, point, Quaternion.LookRotation(normal));
            fx.Play();
            Destroy(fx.gameObject, 4f);
            return;
        }

        var go = new GameObject("CrashSparks");
        go.transform.position = point;
        go.transform.rotation = Quaternion.LookRotation(normal);
        var ps = go.AddComponent<ParticleSystem>();
        // ParticleSystem baru langsung berputar; hentikan dulu sebelum mengubah pengaturan
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 0.6f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 10f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
        main.startColor = new Color(1f, 0.65f, 0.1f, 1f);
        main.gravityModifier = 1.2f;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.2f;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = GetDefaultParticleMaterial();
        ps.Play();
        Destroy(go, 2f);
    }

    private void SpawnSmoke()
    {
        Vector3 smokePos = transform.position + transform.forward * 1.1f + Vector3.up * 0.8f;
        if (smokePrefab != null)
        {
            var fx = Instantiate(smokePrefab, smokePos, Quaternion.identity, transform);
            fx.Play();
            return;
        }

        var go = new GameObject("CrashSmoke");
        go.transform.SetParent(transform, true);
        go.transform.position = smokePos;
        var ps = go.AddComponent<ParticleSystem>();
        // ParticleSystem baru langsung berputar; hentikan dulu sebelum mengubah pengaturan
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 5f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
        main.startColor = new Color(0.2f, 0.2f, 0.2f, 0.65f);
        main.gravityModifier = -0.15f;
        var emission = ps.emission;
        emission.rateOverTime = 16f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.35f;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = GetDefaultParticleMaterial();
        ps.Play();
    }

    private static Material GetDefaultParticleMaterial()
    {
        if (defaultParticleMaterial == null)
        {
            Shader shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            defaultParticleMaterial = new Material(shader);
        }
        return defaultParticleMaterial;
    }

    private IEnumerator CrashSequence()
    {
        var feedback = FindObjectOfType<CrashFeedbackManager>();
        if (feedback != null) feedback.PlayImpact(transform.position);
        float timer = 0f;
        while (timer < despawnDelay)
        {
            timer += Time.deltaTime;
            if (enableHazardBlink) BlinkHazards();
            yield return null;
        }
        var agent = GetComponent<CarAgent>();
        if (agent != null) agent.NotifyCrashDespawn();
        Destroy(gameObject);
    }

    private void BlinkHazards()
    {
        if (hazardRenderers == null) return;
        bool on = Mathf.Sin(Time.time * blinkRate * Mathf.PI * 2f) > 0f;
        if (block == null) block = new MaterialPropertyBlock();
        foreach (var r in hazardRenderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(block);
            Color emission = on ? hazardColor * 2f : Color.black;
            block.SetColor(EmissionColor, emission);
            if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColor)) block.SetColor(BaseColor, on ? hazardColor : Color.black);
            else if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(ColorId)) block.SetColor(ColorId, on ? hazardColor : Color.black);
            r.SetPropertyBlock(block);
        }
    }
}

