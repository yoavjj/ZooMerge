using UnityEngine;
using UnityEngine.UI;

/// <summary>Native world-space particles emitted by moving UI art, drawn in its Canvas.</summary>
[RequireComponent(typeof(CanvasRenderer))]
[AddComponentMenu("ZooMerge/UI/Gold Creature Sparkle Trail")]
public sealed class GoldCreatureSparkleTrail : MaskableGraphic
{
    [SerializeField] private ParticleSystem stars;
    [SerializeField] private Graphic[] creatures;
    [SerializeField, Range(1f, 40f)] private float starsPerSecond = 22f;
    [SerializeField, Min(0f)] private float spread = 102f;
    [SerializeField] private Vector2 quadSize = new Vector2(38f, 73f);
    [SerializeField] private Vector2 lifetime = new Vector2(.32f, .58f);
    private Vector3[] previous;
    private float[] pending;
    private bool[] tracked;
    private ParticleSystem.Particle[] particles;
    private int count;
    private float worldToUI = 1f;
    private uint seed = 17321;

    protected override void OnEnable()
    {
        base.OnEnable();
        if (!Application.isPlaying || stars == null) return;
        int n = creatures == null ? 0 : creatures.Length;
        if (previous == null || previous.Length != n)
        {
            previous = new Vector3[n]; pending = new float[n]; tracked = new bool[n];
        }
        else { System.Array.Clear(tracked, 0, n); System.Array.Clear(pending, 0, n); }
        particles = particles ?? new ParticleSystem.Particle[128];
        count = 0;
        stars.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = stars.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0f;
        stars.Play(false);
    }

    protected override void OnDisable()
    {
        if (Application.isPlaying && stars != null)
            stars.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        count = 0;
        base.OnDisable();
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying || stars == null || tracked == null) return;
        float dt = Time.deltaTime;
        float unit = Mathf.Max(.000001f, rectTransform.TransformVector(Vector3.right).magnitude);
        worldToUI = 1f / unit;
        for (int i = 0; i < creatures.Length; i++)
        {
            Graphic creature = creatures[i];
            if (creature == null || !creature.isActiveAndEnabled ||
                creature.color.a < .12f || rectTransform.InverseTransformVector(creature.rectTransform.TransformVector(Vector3.right)).sqrMagnitude < .0225f)
            {
                tracked[i] = false; pending[i] = 0f; continue;
            }
            Vector3 point = creature.rectTransform.TransformPoint(creature.rectTransform.rect.center);
            if (!tracked[i]) { tracked[i] = true; previous[i] = point; pending[i] = 1f; }
            Vector3 old = previous[i];
            Vector3 localDelta = rectTransform.InverseTransformVector(point - old);
            previous[i] = point;
            // Only emit during the downward flight. Existing stars keep their own world positions.
            if (dt <= 0f || localDelta.y > -12f * dt) continue;
            pending[i] += starsPerSecond * dt;
            int emitCount = Mathf.Min(4, Mathf.FloorToInt(pending[i]));
            pending[i] -= emitCount;
            for (int j = 0; j < emitCount; j++)
            {
                float angle = Next01() * Mathf.PI * 2f;
                float radius = Mathf.Lerp(.52f, 1.35f, Next01()) * spread;
                Vector2 offset = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * .78f);
                Vector3 center = Vector3.Lerp(old, point, Next01());
                var ep = new ParticleSystem.EmitParams
                {
                    position = center + rectTransform.TransformVector(offset),
                    velocity = Vector3.zero, // Stay at the emitted world position until expiration.
                    startLifetime = Mathf.Lerp(lifetime.x, lifetime.y, Next01()),
                    startSize = Mathf.Lerp(quadSize.x, quadSize.y, Next01()) * unit,
                    startColor = Color.Lerp(new Color(1f, .65f, .12f, .9f), new Color(1f, .98f, .72f, 1f), Next01()),
                    randomSeed = seed
                };
                stars.Emit(ep, 1);
            }
        }
        int oldCount = count;
        count = stars.GetParticles(particles);
        if (oldCount > 0 || count > 0) SetVerticesDirty();
    }

    private float Next01()
    {
        seed = seed * 1664525u + 1013904223u;
        return (seed >> 8) * (1f / 16777216f);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (particles == null) return;
        for (int i = 0; i < count; i++)
        {
            var p = particles[i];
            float age = 1f - Mathf.Clamp01(p.remainingLifetime / Mathf.Max(.001f, p.startLifetime));
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / .16f)) *
                         Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f-age)/.38f));
            float h = p.startSize * worldToUI * .5f * Mathf.Lerp(.65f, 1.08f, Mathf.Sin(age*Mathf.PI));
            Vector3 center = rectTransform.InverseTransformPoint(p.position);
            center.z = 0f;
            Color tint = (Color)p.startColor * color; tint.a *= fade;
            int index=vh.currentVertCount;
            vh.AddVert(center+new Vector3(-h,-h,0),tint,new Vector2(0,0));
            vh.AddVert(center+new Vector3(-h,h,0),tint,new Vector2(0,1));
            vh.AddVert(center+new Vector3(h,h,0),tint,new Vector2(1,1));
            vh.AddVert(center+new Vector3(h,-h,0),tint,new Vector2(1,0));
            vh.AddTriangle(index,index+1,index+2); vh.AddTriangle(index,index+2,index+3);
        }
    }
}