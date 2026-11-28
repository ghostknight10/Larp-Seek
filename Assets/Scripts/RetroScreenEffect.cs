using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Retro full-screen pass (Bayer 4x4 ordered dithering to 16-bit R5G6B5 + optional scanlines).
/// Injected into every game camera at runtime (no renderer-asset edits needed) and runs at the
/// low internal resolution before URP's Point upscale, so dither cells map 1:1 to the big pixels.
/// Also forces AntialiasingMode.None / MSAA off on every camera. F7 toggles scanlines.
///
/// When a Seeker-vision camera is set, that camera first gets a depth-driven pixelate + fog pass
/// (see <see cref="SetSeekerVision"/>).
/// </summary>
public static class RetroScreenEffect
{
    public static bool Enabled = true;
    public static bool ScanlinesEnabled = true;
    public static float ScanlineIntensity = 0.12f;
    public static float DitherStrength = 1.0f;

    static Material s_Material;
    static RetroPass s_Pass;
    static readonly int ColorLevelsId = Shader.PropertyToID("_ColorLevels");
    static readonly int DitherId = Shader.PropertyToID("_DitherStrength");
    static readonly int ScanlineId = Shader.PropertyToID("_ScanlineIntensity");
    static readonly int VisionTexelId = Shader.PropertyToID("_VisionTexel");
    static readonly int VisionParamsId = Shader.PropertyToID("_VisionParams");
    static readonly int VisionFogId = Shader.PropertyToID("_VisionFogColor");
    static readonly int VisionBlockId = Shader.PropertyToID("_VisionMaxBlock");
    static readonly int SeekerDepthId = Shader.PropertyToID("_SeekerDepth");

    // Seeker vision state
    static Camera s_VisionCamera;
    static float s_VisionDistance = 10f;
    public static readonly Color VisionFogColor = new Color(0.035f, 0.035f, 0.045f);

    /// <summary>Enable the distance pixelation/fog on <paramref name="cam"/> (null disables it).</summary>
    public static void SetSeekerVision(Camera cam, float distance)
    {
        if (s_VisionCamera != null && s_VisionCamera != cam)
        {
            var old = s_VisionCamera.GetUniversalAdditionalCameraData();
            if (old != null) old.requiresDepthTexture = false;
        }
        s_VisionCamera = cam;
        s_VisionDistance = Mathf.Max(2f, distance);
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.requiresDepthTexture = true;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        RenderPipelineManager.beginCameraRendering += OnBeginCamera;

        var go = new GameObject("RetroScreenEffect_Input") { hideFlags = HideFlags.HideAndDontSave };
        Object.DontDestroyOnLoad(go);
        go.AddComponent<RetroToggleInput>();
    }

    public static void ConfigureCamera(Camera cam)
    {
        if (cam == null) return;
        cam.allowMSAA = false;
        var data = cam.GetUniversalAdditionalCameraData();
        if (data != null) data.antialiasing = AntialiasingMode.None;
    }

    static void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam.cameraType != CameraType.Game) return;
        ConfigureCamera(cam);
        if (!Enabled) return;

        if (s_Material == null)
        {
            var shader = Resources.Load<Shader>("LarpSeekRetroScreen");
            if (shader == null || !shader.isSupported) { Enabled = false; return; }
            s_Material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            s_Pass = new RetroPass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
            s_Pass.requiresIntermediateTexture = true;
        }

        s_Material.SetVector(ColorLevelsId, new Vector4(32f, 64f, 32f, 0f));
        s_Material.SetFloat(DitherId, DitherStrength);
        s_Material.SetFloat(ScanlineId, ScanlinesEnabled ? ScanlineIntensity : 0f);
        s_Pass.material = s_Material;

        bool vision = s_VisionCamera != null && cam == s_VisionCamera;
        s_Pass.seekerVision = vision;
        if (vision)
        {
            float d = s_VisionDistance;
            // Crisp up close, fully chunky at the vision distance, fog swallows everything past ~1.35x.
            s_Material.SetVector(VisionParamsId, new Vector4(d * 0.3f, d, d * 0.45f, d * 1.35f));
            s_Material.SetColor(VisionFogId, VisionFogColor);
            s_Material.SetFloat(VisionBlockId, 10f);
        }
        s_Pass.ConfigureInput(vision ? ScriptableRenderPassInput.Depth : ScriptableRenderPassInput.None);

        var data = cam.GetUniversalAdditionalCameraData();
        if (data != null && data.scriptableRenderer != null)
            data.scriptableRenderer.EnqueuePass(s_Pass);
    }

    class RetroPass : ScriptableRenderPass
    {
        public Material material;
        public bool seekerVision;

        class VisionData
        {
            public TextureHandle source;
            public TextureHandle depth;
            public Material material;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null) return;
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;

            TextureHandle source = resources.activeColorTexture;
            TextureDesc desc = renderGraph.GetTextureDesc(source);
            desc.clearBuffer = false;

            if (seekerVision && resources.cameraDepthTexture.IsValid())
            {
                desc.name = "_LarpSeekSeekerVision";
                TextureHandle visionOut = renderGraph.CreateTexture(desc);
                material.SetVector(VisionTexelId, new Vector4(1f / desc.width, 1f / desc.height, desc.width, desc.height));

                using (var builder = renderGraph.AddRasterRenderPass<VisionData>("LarpSeek Seeker Vision", out var pd))
                {
                    pd.source = source;
                    pd.depth = resources.cameraDepthTexture;
                    pd.material = material;
                    builder.UseTexture(pd.source);
                    builder.UseTexture(pd.depth);
                    builder.SetRenderAttachment(visionOut, 0);
                    builder.SetRenderFunc((VisionData d, RasterGraphContext ctx) =>
                    {
                        d.material.SetTexture(SeekerDepthId, d.depth);
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, 1);
                    });
                }
                source = visionOut;
            }

            desc.name = "_LarpSeekRetroColor";
            TextureHandle dest = renderGraph.CreateTexture(desc);
            renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, dest, material, 0), "LarpSeek Retro Dither");
            resources.cameraColor = dest;
        }
    }

    class RetroToggleInput : MonoBehaviour
    {
        void Update()
        {
            bool pressed;
#if ENABLE_INPUT_SYSTEM
            pressed = Keyboard.current != null && Keyboard.current.f7Key.wasPressedThisFrame;
#else
            pressed = Input.GetKeyDown(KeyCode.F7);
#endif
            if (pressed) ScanlinesEnabled = !ScanlinesEnabled;
        }
    }
}
