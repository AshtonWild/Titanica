using UnityEngine;

namespace Titanica
{
    /// <summary>One reused dust puff. The hand drops it on the impact point and bursts it.</summary>
    [RequireComponent(typeof(ParticleSystem))]
    public class DustCloud : MonoBehaviour
    {
        ParticleSystem _ps;

        void Awake()
        {
            _ps = GetComponent<ParticleSystem>();
            // playOnAwake starts the system before this runs, and duration cannot change while it plays.
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Configure();
        }

        public void PlayAt(Vector3 worldPoint)
        {
            transform.position = worldPoint + Vector3.up * 0.15f;
            _ps.Clear(true);
            _ps.Play(true);
        }

        void Configure()
        {
            var main = _ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.55f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 6.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 1.35f);
            main.startColor = new Color(0.58f, 0.44f, 0.28f, 0.8f);
            main.gravityModifier = 0.55f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = _ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 32) });

            var shape = _ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.7f;

            var overLifetime = _ps.colorOverLifetime;
            overLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.64f, 0.5f, 0.32f), 0f),
                    new GradientColorKey(new Color(0.32f, 0.24f, 0.16f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.75f, 0f),
                    new GradientAlphaKey(0f, 1f)
                });
            overLifetime.color = gradient;

            var renderer = _ps.GetComponent<ParticleSystemRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null && (renderer.sharedMaterial == null || renderer.sharedMaterial.shader != shader))
                renderer.material = new Material(shader);
        }
    }
}
