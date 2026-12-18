using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The visual half of the jetpack: two exhaust trails, two flame cones and two small
/// lights, all built from the fitted model's bounds so no hand-placed nozzle markers
/// are required.
///
/// Nozzles are assumed to sit at the bottom left / bottom right of the model, which is
/// where a backpack thruster's bells are on every model of this kind. Everything is
/// switched by <see cref="SetThrust"/>: trails stop emitting (their last ribbon fades
/// out), flames stop spawning, the lights go off.
/// </summary>
[DisallowMultipleComponent]
public class JetpackThruster : MonoBehaviour
{
    [Header("Nozzle placement")]
    [Tooltip("Horizontal nozzle offset as a fraction of the model width.")]
    [SerializeField, Range(0.05f, 0.5f)] private float nozzleSpread = 0.3f;

    [Tooltip("Where the trail starts, as a fraction of the model height above its bottom.")]
    [SerializeField, Range(0f, 0.3f)] private float nozzleLift = 0.03f;

    private TrailRenderer[] trails;
    private ParticleSystem[] flames;
    private Light[] lights;

    private bool thrusting;
    private static Material trailMaterial;
    private static Material flameMaterial;

    /// <summary>Builds both exhausts. Called once, right after the model has been fitted.</summary>
    public void Configure(Bounds localBounds, Color coreColor, Color edgeColor,
                          float trailLifetime, float trailStartWidth,
                          bool spawnParticles, bool spawnLights)
    {
        // Uniform model scale, used to keep particle sizes in world units.
        float modelScale = Mathf.Max(0.0001f, transform.lossyScale.x);

        Vector3 left = Nozzle(localBounds, -1f);
        Vector3 right = Nozzle(localBounds, 1f);

        trails = new[]
        {
            CreateTrail("Exhaust Trail L", left, coreColor, edgeColor, trailLifetime, trailStartWidth),
            CreateTrail("Exhaust Trail R", right, coreColor, edgeColor, trailLifetime, trailStartWidth)
        };

        if (spawnParticles)
        {
            flames = new[]
            {
                CreateFlame("Exhaust Flame L", left, coreColor, edgeColor, modelScale),
                CreateFlame("Exhaust Flame R", right, coreColor, edgeColor, modelScale)
            };
        }

        if (spawnLights)
        {
            lights = new[]
            {
                CreateLight("Exhaust Light L", left, coreColor),
                CreateLight("Exhaust Light R", right, coreColor)
            };
        }

        SetThrust(false);
    }

    /// <summary>Turns the exhaust on or off. Safe to call every frame.</summary>
    public void SetThrust(bool on)
    {
        if (on == thrusting) return;
        thrusting = on;

        if (trails != null)
        {
            foreach (TrailRenderer trail in trails)
            {
                if (trail == null) continue;

                // Clear before re-enabling, so the new ribbon does not connect to a
                // segment left behind at the previous flight position.
                if (on) trail.Clear();
                trail.emitting = on;
            }
        }

        if (flames != null)
        {
            foreach (ParticleSystem flame in flames)
            {
                if (flame == null) continue;

                if (on) flame.Play();
                else flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        if (lights != null)
        {
            foreach (Light light in lights)
            {
                if (light != null) light.enabled = on;
            }
        }
    }

    private Vector3 Nozzle(Bounds bounds, float side)
    {
        return new Vector3(
            bounds.center.x + bounds.size.x * nozzleSpread * side,
            bounds.min.y + bounds.size.y * nozzleLift,
            bounds.center.z);
    }

    // ------------------------------------------------------------------- trails

    private TrailRenderer CreateTrail(string name, Vector3 localPosition, Color core, Color edge,
                                      float lifetime, float startWidth)
    {
        GameObject host = new GameObject(name);
        host.transform.SetParent(transform, false);
        host.transform.localPosition = localPosition;
        host.transform.localRotation = Quaternion.identity;

        TrailRenderer trail = host.AddComponent<TrailRenderer>();
        trail.time = Mathf.Max(0.05f, lifetime);
        trail.minVertexDistance = 0.035f;
        trail.widthMultiplier = Mathf.Max(0.005f, startWidth);
        trail.widthCurve = new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.5f, 0.55f),
            new Keyframe(1f, 0f));
        trail.colorGradient = BuildGradient(core, edge);
        trail.numCapVertices = 3;
        trail.numCornerVertices = 2;
        trail.alignment = LineAlignment.View;
        trail.textureMode = LineTextureMode.Stretch;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.autodestruct = false;
        trail.generateLightingData = false;
        // sharedMaterial: the gradient lives on the renderer, so one white material is
        // enough for every trail and no per-instance copy is created.
        trail.sharedMaterial = TrailMaterial;
        trail.emitting = false;
        return trail;
    }

    private static Gradient BuildGradient(Color core, Color edge)
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(core, 0f),
                new GradientColorKey(Color.Lerp(core, edge, 0.35f), 0.3f),
                new GradientColorKey(new Color(edge.r, edge.g, edge.b, 1f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.85f, 0.3f),
                new GradientAlphaKey(0f, 1f)
            });

        return gradient;
    }

    private static Gradient BuildParticleGradient(Color core, Color edge)
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(core, 0f),
                new GradientColorKey(new Color(edge.r, edge.g, edge.b, 1f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.85f, 0.35f),
                new GradientAlphaKey(0f, 1f)
            });

        return gradient;
    }

    // ------------------------------------------------------------------ flames

    private ParticleSystem CreateFlame(string name, Vector3 localPosition, Color core, Color edge,
                                       float modelScale)
    {
        GameObject host = new GameObject(name);
        host.transform.SetParent(transform, false);
        host.transform.localPosition = localPosition;
        host.transform.localRotation = Quaternion.identity;

        // The model is scaled down to fit the back; counter-scaling the emitter keeps
        // particle sizes (and the cone radius) in world units.
        host.transform.localScale = Vector3.one / modelScale;

        ParticleSystem system = host.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = system.main;
        main.duration = 0.4f;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.26f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 4.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.1f);
        main.startColor = Color.white;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 220;
        main.scalingMode = ParticleSystemScalingMode.Local;

        // Each puff cools from the hot core colour to the transparent edge colour.
        ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
        colorOverLifetime.enabled = true;
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(BuildParticleGradient(core, edge));

        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = true;
        emission.rateOverTime = 70f;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.012f;
        shape.length = 0.02f;

        // A cone emits along local +Z; +90 on X aims it straight down.
        shape.rotation = new Vector3(90f, 0f, 0f);

        ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = FlameMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return system;
    }

    private Light CreateLight(string name, Vector3 localPosition, Color color)
    {
        GameObject host = new GameObject(name);
        host.transform.SetParent(transform, false);
        host.transform.localPosition = localPosition;

        Light light = host.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = 2.4f;
        light.intensity = 2.2f;
        light.shadows = LightShadows.None;
        light.enabled = false;

        return light;
    }

    // ---------------------------------------------------------------- materials

    private static Material TrailMaterial
    {
        get
        {
            if (trailMaterial == null) trailMaterial = CreateTransparentParticleMaterial("Jetpack Trail");
            return trailMaterial;
        }
    }

    private static Material FlameMaterial
    {
        get
        {
            if (flameMaterial == null) flameMaterial = CreateTransparentParticleMaterial("Jetpack Flame");
            return flameMaterial;
        }
    }

    /// <summary>
    /// A colour-by-vertex, alpha-blended URP unlit material. Built in code so the effect
    /// needs no material asset, and forced to the transparent queue because a material
    /// created from a shader defaults to opaque.
    /// </summary>
    private static Material CreateTransparentParticleMaterial(string name)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        Material material = new Material(shader);
        material.name = name;

        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_ColorMode")) material.SetFloat("_ColorMode", 0f);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);

        if (material.HasProperty("_SrcBlend"))
        {
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        }

        if (material.HasProperty("_DstBlend"))
        {
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        }

        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);

        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;

        return material;
    }
}
