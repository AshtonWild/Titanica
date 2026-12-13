using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Titanica
{
    namespace EditorTools
    {
        /// <summary>
        /// The castle, giant and mountain packs ship with Built-in shaders (Standard, Autodesk Interactive, Legacy).
        /// URP draws those magenta. This moves each material onto URP/Lit and keeps its textures and tint.
        /// Materials already on a URP shader are left alone, so running it again is harmless.
        /// </summary>
        public static class UrpMaterialFix
        {
            public static readonly string[] Folders =
            {
                "Assets/Advance Studios/Medieval Castle",
                "Assets/Rallba/Realistic 3D Giant Character",
                "Assets/Mountain Terrain rocks and tree"
            };

            [MenuItem("Titanica/Fix Pack Materials For URP")]
            public static void FixAll()
            {
                int changed = 0;
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null)
                {
                    Debug.LogError("URP Lit shader not found.");
                    return;
                }

                foreach (string guid in AssetDatabase.FindAssets("t:Material", Folders))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".mat"))
                        continue;
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (mat == null || mat.shader == null)
                        continue;
                    string shader = mat.shader.name;
                    if (shader.StartsWith("Universal Render Pipeline") || shader.StartsWith("Skybox"))
                        continue;

                    Convert(mat, lit, path);
                    EditorUtility.SetDirty(mat);
                    changed++;
                }

                AssetDatabase.SaveAssets();
                Debug.Log("URP material fix: converted " + changed + " materials.");
            }

            static void Convert(Material mat, Shader lit, string path)
            {
                string oldShader = mat.shader.name;
                Texture main = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                Vector2 tiling = mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one;
                Vector2 offset = mat.HasProperty("_MainTex") ? mat.GetTextureOffset("_MainTex") : Vector2.zero;
                Color color = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                Texture bump = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                Texture occlusion = mat.HasProperty("_OcclusionMap") ? mat.GetTexture("_OcclusionMap") : null;

                string lower = path.ToLowerInvariant();
                bool foliage = oldShader.Contains("Transparent") || lower.Contains("leaves") || lower.Contains("leaf");
                bool glassy = lower.Contains("outereyes");

                mat.shader = lit;
                if (main != null)
                {
                    mat.SetTexture("_BaseMap", main);
                    mat.SetTextureScale("_BaseMap", tiling);
                    mat.SetTextureOffset("_BaseMap", offset);
                }

                // The giant ships with a fully transparent tint on its eye shell. Keep it see-through, not black.
                if (!glassy)
                    color.a = 1f;
                mat.SetColor("_BaseColor", color);

                if (bump != null)
                {
                    mat.SetTexture("_BumpMap", bump);
                    mat.EnableKeyword("_NORMALMAP");
                }

                if (occlusion != null)
                {
                    mat.SetTexture("_OcclusionMap", occlusion);
                    mat.EnableKeyword("_OCCLUSIONMAP");
                }

                // The packs' metallic and roughness maps do not match URP's packing. A plain matte finish reads better at this distance.
                mat.SetTexture("_MetallicGlossMap", null);
                mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetTexture("_ParallaxMap", null);
                mat.DisableKeyword("_PARALLAXMAP");
                mat.SetFloat("_Metallic", 0f);
                mat.SetFloat("_Smoothness", lower.Contains("eyes") ? 0.75f : 0.18f);

                if (foliage)
                {
                    mat.SetFloat("_Surface", 0f);
                    mat.SetFloat("_AlphaClip", 1f);
                    mat.SetFloat("_Cutoff", 0.45f);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.SetFloat("_Cull", (float)CullMode.Off);
                    mat.doubleSidedGI = true;
                    mat.renderQueue = (int)RenderQueue.AlphaTest;
                    mat.SetOverrideTag("RenderType", "TransparentCutout");
                }
                else if (glassy)
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                    mat.SetOverrideTag("RenderType", "Transparent");
                }
                else
                {
                    mat.SetFloat("_Surface", 0f);
                    mat.SetFloat("_AlphaClip", 0f);
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.SetFloat("_Cull", (float)CullMode.Back);
                    mat.renderQueue = -1;
                }
            }
        }
    }
}
