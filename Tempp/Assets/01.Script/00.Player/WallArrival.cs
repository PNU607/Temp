using UnityEngine;

public sealed class WallArrival : MonoBehaviour
{
    public const float Duration = .53f;
    private const float RiseDuration = .32f;

    private Transform _visual;
    private Vector3 _visualScale;
    private float _age;
    private Material _dustMaterial;
    private Material _sparkMaterial;
    private ParticleSystem _dust;
    private ParticleSystem _sparks;

    public void Show(float age, Transform visual)
    {
        _age = age;
        _visual = visual;

        if (_visual != null)
        {
            _visualScale = _visual.localScale;
            AnimateMesh();
        }

        Shader shader = Resources.Load<Shader>("WallEffects/WallGlow");

        if (shader != null && _age < .18f)
        {
            _dustMaterial = new Material(shader);
            _dustMaterial.SetFloat("_Shape", 1f);
            _sparkMaterial = new Material(shader);
            _sparkMaterial.SetFloat("_Shape", 2f);
            _dust = EmitBurst(_dustMaterial, false, 13);
            _sparks = EmitBurst(_sparkMaterial, true, 7);
        }
    }

    private ParticleSystem EmitBurst(Material material, bool sparks, int count)
    {
        GameObject effect = new GameObject(sparks ? "Wall Sparks" : "Wall Dust", typeof(ParticleSystem));
        effect.transform.SetParent(transform, false);
        effect.transform.localPosition = Vector3.down * .47f;

        ParticleSystem particles = effect.GetComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = particles.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = Duration;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.gravityModifier = sparks ? .55f : .05f;

        ParticleSystem.EmissionModule emission = particles.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.enabled = false;
        ParticleSystemRenderer renderer = effect.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;

        ParticleSystem.ColorOverLifetimeModule fade = particles.colorOverLifetime;
        fade.enabled = true;
        Gradient opacity = new Gradient();
        opacity.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(.9f, 0f), new GradientAlphaKey(.65f, .45f), new GradientAlphaKey(0f, 1f) });
        fade.color = opacity;

        ParticleSystem.SizeOverLifetimeModule size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .55f, 1f, sparks ? .18f : 1.6f));
        particles.Play();

        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count + (sparks ? .2f : 0f);
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            float variation = (i * 7 % 11) / 10f;
            ParticleSystem.EmitParams particle = new ParticleSystem.EmitParams();
            particle.position = direction * (sparks ? .4f : .48f);
            particle.velocity = direction * (.55f + variation * .5f)
                + Vector3.up * (sparks ? 2.4f + variation * .8f : .15f + variation * .32f);
            particle.startSize = sparks ? .11f + variation * .07f : .24f + variation * .17f;
            particle.startLifetime = .32f + variation * .15f;
            particle.startColor = sparks ? new Color(.8f, .53f, 1f, 1f) : new Color(1f, .9f, .78f, .78f);
            particles.Emit(particle, 1);
        }

        return particles;
    }

    private void Update()
    {
        _age += Time.deltaTime;
        AnimateMesh();

        if (_age >= Duration &&
            (_dust == null || !_dust.IsAlive(false)) &&
            (_sparks == null || !_sparks.IsAlive(false)))
        {
            Destroy(this);
        }
    }

    private void AnimateMesh()
    {
        if (_visual == null)
        {
            return;
        }

        float progress = Mathf.Clamp01(_age / RiseDuration);
        float remaining = progress - 1f;
        float rise = 1f + 2.45f * remaining * remaining * remaining + 1.45f * remaining * remaining;
        float height = Mathf.LerpUnclamped(.10f, 1f, rise);
        float width = 1f + .10f * (1f - rise);
        _visual.localScale = Vector3.Scale(_visualScale, new Vector3(width, height, width));

        if (progress >= 1f)
        {
            RestoreMesh();
        }
    }

    private void RestoreMesh()
    {
        if (_visual != null)
        {
            _visual.localScale = _visualScale;
            _visual = null;
        }
    }

    private void OnDestroy()
    {
        RestoreMesh();
        DestroyBurst(_dust);
        DestroyBurst(_sparks);
        Destroy(_dustMaterial);
        Destroy(_sparkMaterial);
    }

    private static void DestroyBurst(ParticleSystem burst)
    {
        if (burst != null)
        {
            burst.gameObject.SetActive(false);
            Destroy(burst.gameObject);
        }
    }
}
