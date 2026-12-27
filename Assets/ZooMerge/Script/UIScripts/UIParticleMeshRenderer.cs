using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Draws authored particle systems in a Canvas using their native baked billboard meshes.</summary>
public sealed class UIParticleMeshRenderer : MonoBehaviour
{
    [Serializable]
    private sealed class Emitter
    {
        public ParticleSystem particles;
        public ParticleSystemRenderer source;
        public CanvasRenderer target;
        public Material material;
        [NonSerialized] public Mesh mesh;
        [NonSerialized] public bool visible;
        [NonSerialized] public bool sourceWasEnabled;
    }

    [SerializeField] private Camera bakeCamera;
    [SerializeField] private RectTransform canvasRect;
    [SerializeField] private Emitter[] emitters;
    private readonly List<Vector3> vertices = new List<Vector3>(512);
    private bool prepared;

    private void Awake()
    {
        if (bakeCamera != null) bakeCamera.enabled = false;
        if (emitters == null) return;
        foreach (var emitter in emitters)
        {
            if (emitter.particles == null || emitter.source == null || emitter.target == null || emitter.material == null)
                continue;

            emitter.sourceWasEnabled = emitter.source.enabled;
            emitter.source.enabled = false;
            var main = emitter.particles.main;
            main.useUnscaledTime = true;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            emitter.mesh = new Mesh { name = "UI Particle Mesh" };
            emitter.mesh.MarkDynamic();
            emitter.target.materialCount = 1;
            emitter.target.SetMaterial(emitter.material, 0);
            emitter.target.SetTexture(emitter.material.mainTexture);
            emitter.target.SetColor(Color.white);
            emitter.target.cull = true;
        }
    }

    private void Start()
    {
        // Also support triggering the prefab's Animator directly in the Editor.
        if (!prepared) RestartActiveEmitters();
    }

    public void RestartActiveEmitters()
    {
        prepared = true;
        if (emitters == null) return;
        foreach (var emitter in emitters)
        {
            if (emitter.particles == null || !emitter.particles.gameObject.activeInHierarchy)
                continue;
            // Fit the Canvas before restarting the authored play-on-awake
            // bursts, so no particles retain the unfitted world-space scale.
            emitter.particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            emitter.particles.Play(false);
        }
    }

    // Check only the rendered authored emitters, not the looping container
    // ParticleSystem. IsAlive also includes a non-looping emitter's pending bursts.
    public bool HasLiveParticles
    {
        get
        {
            if (!isActiveAndEnabled || emitters == null) return false;
            foreach (var emitter in emitters)
            {
                if (emitter.mesh != null && emitter.particles != null &&
                    emitter.particles.gameObject.activeInHierarchy &&
                    emitter.particles.IsAlive(false))
                    return true;
            }
            return false;
        }
    }

    private void LateUpdate()
    {
        if (bakeCamera == null || emitters == null) return;
        // Match the actual UI camera projection. In a nested camera Canvas,
        // a UI unit is much smaller in world space than in an overlay Canvas.
        if (canvasRect != null)
            bakeCamera.orthographicSize = Mathf.Max(.01f, canvasRect.rect.height * Mathf.Abs(canvasRect.lossyScale.y) * .5f);
        foreach (var emitter in emitters)
        {
            if (emitter.mesh == null) continue;
            if (!emitter.particles.gameObject.activeInHierarchy || emitter.particles.particleCount == 0)
            {
                Hide(emitter);
                continue;
            }

            // Unity bakes the original billboard/stretched-billboard, size, rotation and
            // lifetime color. Keep the native effect, but flatten its depth into the UI.
            emitter.source.BakeMesh(emitter.mesh, bakeCamera,
                ParticleSystemBakeMeshOptions.BakeRotationAndScale | ParticleSystemBakeMeshOptions.BakePosition);
            emitter.mesh.GetVertices(vertices);
            if (vertices.Count == 0)
            {
                Hide(emitter);
                continue;
            }

            Matrix4x4 toCanvas = emitter.target.transform.worldToLocalMatrix;
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 point = toCanvas.MultiplyPoint3x4(vertices[i]);
                point.z = 0f;
                vertices[i] = point;
            }
            emitter.mesh.SetVertices(vertices);
            emitter.mesh.RecalculateBounds();
            emitter.target.SetMesh(emitter.mesh);
            emitter.target.cull = false;
            emitter.visible = true;
        }
    }

    private static void Hide(Emitter emitter)
    {
        if (!emitter.visible) return;
        emitter.target.cull = true;
        emitter.visible = false;
    }

    private void OnDisable()
    {
        if (emitters == null) return;
        foreach (var emitter in emitters)
            if (emitter.mesh != null) Hide(emitter);
    }

    private void OnDestroy()
    {
        if (emitters == null) return;
        foreach (var emitter in emitters)
        {
            if (emitter.mesh == null) continue;
            if (emitter.source != null) emitter.source.enabled = emitter.sourceWasEnabled;
            Destroy(emitter.mesh);
        }
    }
}
