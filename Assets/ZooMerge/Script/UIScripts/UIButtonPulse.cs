
using System.Collections;
using UnityEngine;

public class UIButtonPulse : MonoBehaviour
{
    [Header("Refs")]
    [SerializeField]
    private RectTransform target;

    [Header("Pulse Settings")]
    [SerializeField, Min(1f)]
    private float maxScale = 1.15f;

    [SerializeField, Min(0.01f)]
    private float pulseDuration = 1.2f;

    [SerializeField]
    private bool playOnEnable;

    private Coroutine pulseRoutine;
    private Vector3 baseScale;

    private void Awake()
    {
        if (target == null)
            target = transform as RectTransform;
    }

    private void OnEnable()
    {
        if (playOnEnable)
            StartPulse();
    }

    // ============================================================
    // START PULSE
    // ============================================================

    public void StartPulse()
    {
        if (target == null ||
            pulseRoutine != null ||
            !isActiveAndEnabled)
        {
            return;
        }

        baseScale = target.localScale;

        pulseRoutine =
            StartCoroutine(PulseRoutine());
    }

    // ============================================================
    // PULSE ROUTINE
    // ============================================================

    private IEnumerator PulseRoutine()
    {
        float elapsed = 0f;

        while (true)
        {
            float duration =
                Mathf.Max(0.01f, pulseDuration);

            elapsed = Mathf.Repeat(
                elapsed + Time.unscaledDeltaTime,
                duration
            );

            float normalized =
                elapsed / duration;

            float wave =
                (1f - Mathf.Cos(
                    normalized * Mathf.PI * 2f
                )) * 0.5f;

            float scale = Mathf.Lerp(
                1f,
                maxScale,
                wave
            );

            target.localScale =
                baseScale * scale;

            yield return null;
        }
    }

    // ============================================================
    // STOP PULSE
    // ============================================================

    public void StopPulse()
    {
        StopPulse(true);
    }

    public void StopPulse(bool restoreBaseScale)
    {
        if (pulseRoutine == null)
            return;

        StopCoroutine(pulseRoutine);

        pulseRoutine = null;

        if (restoreBaseScale && target != null)
        {
            target.localScale = baseScale;
        }
    }

    private void OnDisable()
    {
        StopPulse();
    }
}
