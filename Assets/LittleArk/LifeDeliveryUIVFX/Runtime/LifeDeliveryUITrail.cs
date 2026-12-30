using System;
using UnityEngine;

namespace LittleArk.UIVFX
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class LifeDeliveryUITrail : MonoBehaviour
    {
        [Serializable]
        public class Ribbon
        {
            public string name = "Ribbon";
            public Color color = Color.white;
            public Vector2 startHandle;
            public Vector2 endHandle;
            [Range(0.3f, 2f)] public float width = 1f;
            [Range(0f, 1f)] public float phase;
        }

        [Header("Normalized RectTransform coordinates (-1 to +1)")]
        public Vector2 start = new Vector2(0, 0.85f);
        public Vector2 end = new Vector2(0, -0.85f);
        public Ribbon[] ribbons = {
            new Ribbon { name = "Ringo - pink", color = new Color(1f,.23f,.64f,1), startHandle = new Vector2(-1.85f,-.23f), endHandle = new Vector2(-1.25f,.32f), phase=.12f },
            new Ribbon { name = "Frankie - gold", color = new Color(1f,.76f,.18f,1), startHandle = new Vector2(.25f,-.60f), endHandle = new Vector2(-.25f,.55f), phase=0f },
            new Ribbon { name = "Zonda - green", color = new Color(.28f,1f,.48f,1), startHandle = new Vector2(1.85f,-.23f), endHandle = new Vector2(1.25f,.32f), phase=.24f }
        };
        [Header("Look")]
        [Range(32,120)] public int samples = 72;
        [Min(.005f)] public float coreWidth = .075f;
        [Min(.01f)] public float glowWidth = .29f;
        [Tooltip("Optional intermediate colored ribbon; zero keeps the original beam look.")]
        [Min(0f)] public float bodyWidth;
        [Range(0f,.3f)] public float bodyOpacity = .10f;
        [Range(0f,1f)] public float centerHighlight = .23f;
        [Range(0f,2f)] public float intensity = 1f;
        [Range(0f,1f)] public float filament = .65f;
        [Header("Golden Threads")]
        [Tooltip("Optional two fine gold filaments. Zero leaves existing ribbons unchanged.")]
        [Range(0f,1f)] public float goldenThreadStrength;
        [Min(.005f)] public float goldenThreadWidth = .055f;
        [Range(0f,.3f)] public float goldenThreadSpread = .11f;
        [Range(0f,.15f)] public float wave = .023f;
        [Range(0f,1f)] public float endpointTaper = .45f;
        [Header("Playback")]
        public bool playOnEnable = true;
        public bool loop = true;
        [Min(.15f)] public float duration = 1.5f;
        [Min(.1f)] public float pulseSpeed = 1.1f;
        public bool unscaledTime = true;
        [Header("Rendering")]
        [Range(0f,1f)] public float effectOpacity = 1f;
        [Tooltip("Extends the beam from source to destination.")][Range(0f,1f)] public float pathReveal = 1f;
        [Tooltip("Retracts the beam from source to destination.")][Range(0f,1f)] public float pathRetraction;
        [Tooltip("Optional: assign the existing material only if its shader supports CanvasRenderer and UI clipping.")] public Material customUIMaterial;
        [SerializeField] private Shader ribbonShader;

        private Material material;
        private ParticleSystem glowSystem, coreSystem;
        private LifeDeliveryUIParticleGraphic glowGraphic, coreGraphic;
        private RectTransform Rect => (RectTransform)transform;
        private Vector2 ToUI(Vector2 p) { var r=Rect.rect; return Vector2.Scale(p,r.size*.5f); }
        private float SizeUI(float s) { var r=Rect.rect; return s*Mathf.Min(Mathf.Abs(r.width),Mathf.Abs(r.height))*.5f; }
        private GameObject generated;
        private ParticleSystem.Particle[] glowBuffer, coreBuffer;
        private float elapsed;
        private bool running;
        private bool hasParticleData;
#if UNITY_EDITOR
        private bool animationPreview;
        private Vector3 lastPreviewValues;
#endif

        public bool IsPlaying => running;
        private void OnEnable()
        {
            if (Application.IsPlaying(gameObject))
            {
                if (playOnEnable) PlayDelivery();
            }
#if UNITY_EDITOR
            else
            {
                UnityEditor.EditorApplication.update -= UpdateAnimationPreview;
                UnityEditor.EditorApplication.update += UpdateAnimationPreview;
            }
#endif
        }
        private void OnDisable()
        {
            running = false;
            ClearParticles();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= UpdateAnimationPreview;
            animationPreview = false;
            if (!Application.IsPlaying(gameObject)) DisposeSystems();
#endif
        }
#if UNITY_EDITOR
        private void UpdateAnimationPreview()
        {
            if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || !this || !isActiveAndEnabled)
                return;
            // Only preview a trail actually targeted by the Animation window.
            bool sampling = UnityEditor.AnimationMode.InAnimationMode() &&
                (UnityEditor.AnimationMode.IsPropertyAnimated(this, nameof(effectOpacity)) ||
                 UnityEditor.AnimationMode.IsPropertyAnimated(this, nameof(pathReveal)) ||
                 UnityEditor.AnimationMode.IsPropertyAnimated(this, nameof(pathRetraction)));
            if (!sampling)
            {
                if (animationPreview) { animationPreview = false; DisposeSystems(); }
                return;
            }
            var values = new Vector3(effectOpacity, pathReveal, pathRetraction);
            if (animationPreview && values == lastPreviewValues) return;
            animationPreview = true;
            lastPreviewValues = values;
            PreviewAt(0f);
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            UnityEditor.SceneView.RepaintAll();
        }
#endif
        private void OnDestroy() { DisposeSystems(); }
        private void LateUpdate()
        {
            if (!Application.IsPlaying(gameObject) || !running) return;

            // Animator writes effectOpacity after Update. Read it here so the
            // authored fade and particle visibility agree in the same frame.
            float delta = unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (effectOpacity <= 0f || pathReveal <= 0f || pathRetraction >= 1f || pathRetraction >= pathReveal)
            {
                // Clear only once and avoid building/submitting invisible quads.
                // Loops pause their phase; one-shots keep their authored lifetime.
                if (!loop)
                {
                    elapsed += delta;
                    if (elapsed >= duration) { StopDelivery(); return; }
                }
                ClearParticles();
                return;
            }

            elapsed += delta;
            if (!loop && elapsed >= duration) { StopDelivery(); return; }
            RenderAt(elapsed, false);
        }

        public void PlayDelivery()
        {
            if (!EnsureSystems()) return;
            elapsed = 0f; running = true;
            if (effectOpacity > 0f) RenderAt(0f, false);
            else ClearParticles();
        }
        public void StopDelivery() { running = false; ClearParticles(); }
        public void SetEndpoints(Vector2 from, Vector2 to) { start = from; end = to; }

        // Useful for animation events, Timeline, and the editor's static preview.
        public void PreviewAt(float seconds)
        {
            if (effectOpacity <= 0f || pathReveal <= 0f || pathRetraction >= pathReveal)
            { ClearParticles(); return; }
            if (!EnsureSystems()) return;
            RenderAt(Mathf.Max(0f,seconds), true);
        }
        public void ClearPreview() { if (!Application.isPlaying) DisposeSystems(); }
        public void AssignShader(Shader value) { ribbonShader = value; }

        private bool EnsureSystems()
        {
            if (glowSystem != null && coreSystem != null && material != null) return true;
            DisposeSystems();
            Shader shader = ribbonShader != null ? ribbonShader : Shader.Find("LittleArk/UI/LifeRibbonAdditive");
            if (shader == null && customUIMaterial == null) { Debug.LogError("Little Ark: UI LifeRibbonAdditive shader is missing.", this); return false; }
            material = customUIMaterial != null ? new Material(customUIMaterial) : new Material(shader);
            material.name = "Life Ribbon (runtime)"; material.hideFlags = HideFlags.HideAndDontSave;
            generated = new GameObject("Life Delivery - UI Particle Systems (generated)", typeof(RectTransform));
            generated.hideFlags = HideFlags.DontSave;
            generated.layer = gameObject.layer;
            generated.transform.SetParent(transform, false);
            Stretch((RectTransform)generated.transform);
            glowSystem = MakeSystem("01 - Soft glow", out glowGraphic);
            coreSystem = MakeSystem("02 - Bright ribbons", out coreGraphic);
            return true;
        }
        private static void Stretch(RectTransform rt) { rt.anchorMin=Vector2.zero; rt.anchorMax=Vector2.one; rt.pivot=new Vector2(.5f,.5f); rt.offsetMin=Vector2.zero; rt.offsetMax=Vector2.zero; }
        private ParticleSystem MakeSystem(string systemName, out LifeDeliveryUIParticleGraphic graphic)
        {
            GameObject go = new GameObject(systemName, typeof(RectTransform), typeof(CanvasRenderer));
            go.hideFlags = HideFlags.DontSave;
            go.layer = gameObject.layer;
            go.transform.SetParent(generated.transform, false);
            Stretch((RectTransform)go.transform);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 5f;
            main.startLifetime = 10f;
            main.startSpeed = 0f;
            main.maxParticles = 4096;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            // Shuriken stores the particles; CanvasRenderer draws their quads in the UI.
            renderer.enabled = false;
            graphic = go.AddComponent<LifeDeliveryUIParticleGraphic>();
            graphic.raycastTarget = false;
            graphic.material = material;
            ps.Play(false);
            ps.Pause(false); // The controller updates native particles, not simulation time.
            return ps;
        }

        private void RenderAt(float time, bool preview)
        {
            if (ribbons == null || ribbons.Length == 0) { ClearParticles(); return; }
            int n = Mathf.Clamp(samples,32,120);
            int count = Mathf.Min(ribbons.Length, 3);
            int needed = n * count * 2;
            if (glowBuffer == null || glowBuffer.Length < needed) glowBuffer = new ParticleSystem.Particle[needed];
            bool useGoldThreads = goldenThreadStrength > 0f;
            int coreNeeded = useGoldThreads ? needed * 2 : needed;
            if (coreBuffer == null || coreBuffer.Length < coreNeeded) coreBuffer = new ParticleSystem.Particle[coreNeeded];
            int g = 0, c = 0;
            float safeDuration = Mathf.Max(.15f,duration);
            float fraction = Mathf.Clamp01(time / safeDuration);
            float reveal = preview || loop ? 1f : Mathf.SmoothStep(0f,1f,Mathf.Clamp01(fraction/.40f));
            float envelope = preview ? 1f : loop ? Mathf.SmoothStep(0f,1f,Mathf.Clamp01(time/.18f)) : Mathf.SmoothStep(0f,1f,Mathf.Clamp01((1f-fraction)/.30f));
            const float retractFeather = .12f;
            // Negative start keeps the original full ribbon unchanged at t=0.
            float tail = Mathf.Lerp(-retractFeather, 1f, Mathf.Clamp01(pathRetraction));
            float head = Mathf.Clamp01(pathReveal);
            // The animated head extends downward; the animated tail follows it.
            // A feathered edge prevents a hard cutoff, at either end.
            float headEdge = Mathf.Lerp(0f, 1f + retractFeather, head);
            bool useBody = bodyWidth > 0f && bodyOpacity > 0f;
            float density = 72f/n;
            for (int k=0; k<count; k++)
            {
                Ribbon r = ribbons[k]; if (r == null) continue;
                for (int i=0; i<n; i++)
                {
                    float t = (float)i/(n-1);
                    if (t > reveal || t <= tail || t >= headEdge && head < 1f) continue;
                    float headFade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((headEdge-t)/retractFeather));
                    float tailFade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t-tail)/retractFeather));
                    float taper = Mathf.Lerp(1f, .24f + .76f*Mathf.Sin(t*Mathf.PI), endpointTaper);
                    float edge = Mathf.SmoothStep(0f,1f,Mathf.Clamp01(t/.075f))*Mathf.SmoothStep(0f,1f,Mathf.Clamp01((1f-t)/.075f));
                    float tip = preview || loop ? 1f : Mathf.SmoothStep(0f,1f,Mathf.Clamp01((reveal-t)/.10f));
                    float pulse = .64f + .36f * Mathf.Pow(.5f+.5f*Mathf.Cos(2f*Mathf.PI*(t-time*pulseSpeed+r.phase)), 3f);
                    Vector2 p = Bezier(start,start+r.startHandle,end+r.endHandle,end,t);
                    Vector2 dir = BezierTangent(start,start+r.startHandle,end+r.endHandle,end,t).normalized;
                    Vector2 normal = new Vector2(-dir.y,dir.x);
                    float w = Mathf.Sin(t*Mathf.PI)*Mathf.Sin(t*9f-time*3.2f+k)*wave;
                    p += normal*w;
                    float alpha = edge*tip*headFade*tailFade*envelope*pulse*intensity*density*r.color.a*effectOpacity;
                    float scale = Mathf.Max(.1f,r.width)*taper;
                    glowBuffer[g++] = MakeParticle(ToUI(p),SizeUI(glowWidth*scale),r.color,.105f*alpha);
                    // A tinted intermediate layer bridges the wide colored halo
                    // and the pale hot core. Uses the existing glow particle buffer.
                    if (useBody)
                    {
                        Color body = Color.Lerp(r.color,Color.white,.12f);
                        glowBuffer[g++] = MakeParticle(ToUI(p),SizeUI(bodyWidth*scale),body,bodyOpacity*alpha);
                    }
                    Color bright = Color.Lerp(r.color,Color.white,centerHighlight);
                    coreBuffer[c++] = MakeParticle(ToUI(p),SizeUI(coreWidth*scale),bright,.35f*alpha);
                    if (filament > 0f)
                    {
                        Vector2 offset = normal*(.060f*Mathf.Sin(t*Mathf.PI)*Mathf.Sin(t*5.3f+1.0f+k*.7f));
                        Color secondary = Color.Lerp(r.color,new Color(.3f,.9f,1f),.44f);
                        coreBuffer[c++] = MakeParticle(ToUI(p+offset),SizeUI(coreWidth*.46f*scale),secondary,.24f*alpha*filament);
                    }
                    if (useGoldThreads)
                    {
                        // The threads follow their ribbon and converge at both ends.
                        // They share the exact same head/tail reveal and existing core renderer.
                        float spread = goldenThreadSpread * Mathf.Sin(t*Mathf.PI);
                        float flow = .88f + .12f*Mathf.Sin(t*10f-time*2.4f+k*.8f);
                        Vector2 strand = normal*(spread*flow);
                        Color gold = new Color(1f,.76f,.18f,1f);
                        Color hotGold = Color.Lerp(gold,Color.white,.26f);
                        float width = SizeUI(goldenThreadWidth*scale);
                        coreBuffer[c++] = MakeParticle(ToUI(p+strand),width,hotGold,.52f*alpha*goldenThreadStrength);
                        coreBuffer[c++] = MakeParticle(ToUI(p-strand*.82f),width*.82f,gold,.34f*alpha*goldenThreadStrength);
                    }
                }
            }
            glowSystem.SetParticles(glowBuffer,g);
            coreSystem.SetParticles(coreBuffer,c);
            glowGraphic.SetParticles(glowBuffer,g);
            coreGraphic.SetParticles(coreBuffer,c);
            hasParticleData = g > 0 || c > 0;
        }
        private static ParticleSystem.Particle MakeParticle(Vector2 p,float size,Color color,float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return new ParticleSystem.Particle { position = new Vector3(p.x,p.y,0f), velocity=Vector3.zero, startSize=Mathf.Max(.001f,size), startColor=(Color32)color, startLifetime=10f, remainingLifetime=10f, randomSeed=1u };
        }
        public Vector2 SamplePath(int index,float t)
        {
            if (ribbons == null || index<0 || index>=ribbons.Length || ribbons[index]==null) return Vector2.Lerp(start,end,t);
            Ribbon r = ribbons[index]; return Bezier(start,start+r.startHandle,end+r.endHandle,end,Mathf.Clamp01(t));
        }
        public Vector2 SampleLocalUIPath(int index,float t) { return Rect.rect.center + ToUI(SamplePath(index,t)); }
        private static Vector2 Bezier(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float t)
        { float u=1-t; return u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d; }
        private static Vector2 BezierTangent(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float t)
        { float u=1-t; return 3*u*u*(b-a)+6*u*t*(c-b)+3*t*t*(d-c); }
        private void ClearParticles()
        {
            if (!hasParticleData) return;
            hasParticleData = false;
            if(glowSystem!=null) glowSystem.Clear(false);
            if(coreSystem!=null) coreSystem.Clear(false);
            if(glowGraphic!=null) glowGraphic.SetParticles(null,0);
            if(coreGraphic!=null) coreGraphic.SetParticles(null,0);
        }
        private void DisposeSystems()
        {
            if(generated!=null) { generated.SetActive(false); if(Application.isPlaying) Destroy(generated); else DestroyImmediate(generated); }
            if(material!=null) { if(Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
            generated=null; material=null; glowSystem=null; coreSystem=null; glowGraphic=null; coreGraphic=null;
            hasParticleData = false;
        }
        private void OnDrawGizmosSelected()
        {
            if(ribbons==null) return;
            for(int k=0;k<ribbons.Length;k++)
            {
                if(ribbons[k]==null) continue;
                Gizmos.color=ribbons[k].color;
                Vector3 prev=transform.TransformPoint(Rect.rect.center+ToUI(start));
                for(int i=1;i<=32;i++) { Vector3 next=transform.TransformPoint(SampleLocalUIPath(k,i/32f)); Gizmos.DrawLine(prev,next); prev=next; }
            }
            Gizmos.color=Color.white; Gizmos.DrawWireSphere(transform.TransformPoint(Rect.rect.center+ToUI(start)),SizeUI(.025f)); Gizmos.DrawWireSphere(transform.TransformPoint(Rect.rect.center+ToUI(end)),SizeUI(.025f));
        }
    }
}
