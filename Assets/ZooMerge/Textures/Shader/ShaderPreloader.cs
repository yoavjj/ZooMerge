using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ShaderPreloader : MonoBehaviour
{
    [Header("Shader Variant Collections")]
    [SerializeField]
    private List<ShaderVariantCollection>
        variantCollections = new();

    [Header("Optional Material References")]
    [Tooltip(
        "Optional. Keeps important materials/shaders " +
        "loaded during the prewarm."
    )]
    [SerializeField]
    private List<Material>
        materialsToPreload = new();

    [Header("Fallback")]
    [Tooltip(
        "Usually leave OFF. Warms every currently loaded shader."
    )]
    [SerializeField]
    private bool warmAllLoadedShaders;

    public bool IsReady { get; private set; }

    public IEnumerator Prewarm()
    {
        if (IsReady)
            yield break;

        // ========================================================
        // TOUCH MATERIAL REFERENCES
        // ========================================================

        if (materialsToPreload != null)
        {
            foreach (
                Material material
                in materialsToPreload)
            {
                if (material == null ||
                    material.shader == null)
                {
                    continue;
                }

                // Accessing the shader makes sure the
                // referenced asset is loaded.
                int passCount =
                    material.shader.passCount;
            }
        }

        // Give Unity one frame after loading references.
        yield return null;

        // ========================================================
        // WARM SPECIFIC VARIANTS
        // ========================================================

        if (variantCollections != null)
        {
            foreach (
                ShaderVariantCollection collection
                in variantCollections)
            {
                if (collection == null)
                    continue;

                if (!collection.isWarmedUp)
                {
                    collection.WarmUp();
                }

                // Avoid doing several collections
                // on exactly the same frame.
                yield return null;
            }
        }

        // ========================================================
        // OPTIONAL BROAD FALLBACK
        // ========================================================

        if (warmAllLoadedShaders)
        {
            Shader.WarmupAllShaders();

            yield return null;
        }

        IsReady = true;

        Debug.Log(
            "[ShaderPreloader] Shader warmup complete."
        );
    }
}