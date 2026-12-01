using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Offroad.EditorTools
{
    /// <summary>Lighting, sky, post-processing and height fog shared by every scene.</summary>
    public static class EnvironmentBuilder
    {
        public static Light BuildLighting(Transform parent)
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(parent, false);
            sunGo.transform.rotation = Quaternion.Euler(34f, 128f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Palette.SunKey;
            sun.intensity = 1.55f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.82f;
            sun.shadowBias = 0.06f;
            sun.shadowNormalBias = 0.35f;
            var ad = sunGo.AddComponent<UniversalAdditionalLightData>();
            ad.softShadowQuality = SoftShadowQuality.High;
            RenderSettings.sun = sun;

            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_Sky.mat");
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.SkyAmbient * 1.05f;
            RenderSettings.ambientEquatorColor = Palette.EquatorAmbient;
            RenderSettings.ambientGroundColor = Palette.GroundAmbient;
            // Reflections come straight from the sky cubemap, so nothing needs baking.
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Game/Sky/kloofendal_overcast_puresky_4k.hdr");
            RenderSettings.reflectionIntensity = 0.85f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0012f;
            RenderSettings.fogColor = Palette.Fog;
            return sun;
        }

        public static Volume BuildVolume(Transform parent)
        {
            string path = "Assets/Game/Settings/VP_Global.asset";
            System.IO.Directory.CreateDirectory("Assets/Game/Settings");
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            T Get<T>() where T : VolumeComponent
            {
                if (!profile.TryGet<T>(out var c)) c = profile.Add<T>(true);
                c.active = true;
                return c;
            }
            var tm = Get<Tonemapping>();
            tm.mode.Override(TonemappingMode.ACES);
            var bloom = Get<Bloom>();
            bloom.intensity.Override(0.28f);
            bloom.threshold.Override(1.1f);
            bloom.scatter.Override(0.65f);
            var vig = Get<Vignette>();
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.45f);
            var ca = Get<ColorAdjustments>();
            ca.saturation.Override(6f);
            ca.contrast.Override(10f);
            ca.postExposure.Override(0.15f);
            var wb = Get<WhiteBalance>();
            wb.temperature.Override(4f);
            wb.tint.Override(2f);
            var smh = Get<ShadowsMidtonesHighlights>();
            smh.shadows.Override(new Vector4(0.96f, 1.0f, 1.06f, 0f));
            smh.highlights.Override(new Vector4(1.04f, 1.01f, 0.96f, 0f));
            var lgg = Get<LiftGammaGain>();
            lgg.lift.Override(new Vector4(1f, 1f, 1.02f, -0.02f));
            var grain = Get<FilmGrain>();
            grain.intensity.Override(0.08f);
            grain.type.Override(FilmGrainLookup.Thin1);
            EditorUtility.SetDirty(profile);

            var go = new GameObject("GlobalVolume");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.sharedProfile = profile;
            return v;
        }

        /// <summary>Adds the height-fog full screen pass to the PC renderer (once).</summary>
        public static void EnsureFogFeature()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            if (!data) return;
            if (data.rendererFeatures.Any(f => f && f.name == "HeightFog")) return;
            var feat = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
            feat.name = "HeightFog";
            feat.passMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/M_HeightFog.mat");
            feat.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingPostProcessing;
            feat.fetchColorBuffer = true;
            feat.requirements = ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Color;
            AssetDatabase.AddObjectToAsset(feat, data);
            data.rendererFeatures.Add(feat);
            var so = new SerializedObject(data);
            var map = so.FindProperty("m_RendererFeatureMap");
            map.arraySize = data.rendererFeatures.Count;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feat, out _, out long id);
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
        }

        public static Camera BuildCamera(Transform parent)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.SetParent(parent, false);
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 2500f;
            cam.fieldOfView = 55f;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = true;
            go.AddComponent<AudioListener>();
            go.AddComponent<CameraRig.TruckCamera>();
            return cam;
        }
    }
}
