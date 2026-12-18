using UnityEngine;

/// <summary>
/// Small one-shot particle puff, built and destroyed entirely in code so no prefab or
/// material asset is needed.
///
/// The system is stopped before it is configured: AddComponent starts playback
/// immediately, and Unity refuses duration / loop edits while a system is playing.
/// The burst is then emitted manually, which keeps the cost to a few particles.
/// </summary>
public static class BurstEffect
{
    public static void Spawn(Vector3 position, int count, Color color,
                             float speedMin = 0.9f, float speedMax = 2.4f)
    {
        if (count <= 0) return;

        GameObject host = new GameObject("Burst");
        host.transform.position = position;
        host.transform.rotation = Quaternion.LookRotation(Vector3.up);

        ParticleSystem system = host.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = system.main;
        main.duration = 0.2f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, Mathf.Max(speedMin, speedMax));
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.075f);
        main.startColor = color;
        main.gravityModifier = 0.8f;
        main.maxParticles = 60;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 34f;
        shape.radius = 0.03f;

        ParticleSystemRenderer renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.material = CreateParticleMaterial();

        system.Play();
        system.Emit(count);

        Object.Destroy(host, 1.2f);
    }

    private static Material CreateParticleMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        return new Material(shader);
    }
}
