using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Scoped to this asset pack. Supports Built-in Standard Specular and URP Lit.
public sealed class RocketboxAssetSetup : AssetPostprocessor
{
    private bool IsPack { get { return assetPath.Contains("/RocketboxCharacters/"); } }

    void OnPreprocessModel()
    {
        if (!IsPack) return;
        var importer = (ModelImporter)assetImporter;
        importer.useFileScale = true; // Source FBX units are centimeters.
        importer.globalScale = 1f;
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.motionNodeName = "Bip01";
        importer.importCameras = false;
        importer.importLights = false;
    }

    void OnPreprocessTexture()
    {
        if (!IsPack) return;
        var importer = (TextureImporter)assetImporter;
        importer.maxTextureSize = 2048;
        if (assetPath.Contains("_Normal_"))
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.convertToNormalmap = false;
            importer.sRGBTexture = false;
        }
        if (assetPath.Contains("_BaseColor_")) importer.alphaIsTransparency = true;
    }

    Texture2D FindTexture(string materialName, string role)
    {
        string folder = Path.GetDirectoryName(assetPath).Replace('\\', '/') + "/Textures/";
        return AssetDatabase.LoadAssetAtPath<Texture2D>(folder + materialName + "_" + role + "_Rocketbox.png");
    }

    void OnPostprocessMaterial(Material material)
    {
        if (!IsPack || assetPath.Contains("/Animations/")) return;
        string materialName = material.name.Replace(" (Instance)", "");
        Texture2D color = FindTexture(materialName, "BaseColor");
        Texture2D normal = FindTexture(materialName, "Normal");
        Texture2D specular = FindTexture(materialName, "SpecularGloss");
        Shader shader = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
            ? Shader.Find("Universal Render Pipeline/Lit") : null;
        bool urp = shader != null;
        if (!urp) shader = Shader.Find("Standard (Specular setup)");
        if (shader == null) return;
        material.shader = shader;
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (color != null)
        {
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", color);
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", color);
        }
        if (normal != null && material.HasProperty("_BumpMap"))
        {
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
        }
        if (specular != null && material.HasProperty("_SpecGlossMap"))
        {
            material.SetTexture("_SpecGlossMap", specular);
            material.EnableKeyword("_SPECGLOSSMAP");
            if (material.HasProperty("_GlossMapScale")) material.SetFloat("_GlossMapScale", 1f);
        }
        if (urp)
        {
            material.SetFloat("_WorkflowMode", 0f); // Specular workflow.
            material.EnableKeyword("_SPECULAR_SETUP");
            if (specular != null) material.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        else if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.35f);
        if (materialName.Contains("opacity"))
        {
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.EnableKeyword("_ALPHATEST_ON");
            if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 1f);
            if (material.HasProperty("_AlphaClip")) material.SetFloat("_AlphaClip", 1f);
            if (material.HasProperty("_Cutoff")) material.SetFloat("_Cutoff", 0.35f);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }
    }

    void OnPreprocessAnimation()
    {
        if (!IsPack || !assetPath.Contains("/Animations/")) return;
        var importer = (ModelImporter)assetImporter;
        var clips = importer.defaultClipAnimations;
        string name = Path.GetFileNameWithoutExtension(assetPath);
        foreach (var clip in clips)
        {
            clip.name = name;
            clip.loopTime = name.Contains("Idle") || name.Contains("Walk");
        }
        importer.clipAnimations = clips;
    }
}
