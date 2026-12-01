using Offroad.World;
using UnityEngine;

namespace Offroad.Vehicles
{
    /// <summary>
    /// Particles for a vehicle: diesel smoke from the stacks, mud clods thrown by spinning tyres,
    /// water spray and snow powder. One pooled system per effect, emitted with Emit().
    /// </summary>
    public class VehicleFX : MonoBehaviour
    {
        public Transform[] exhausts;
        public bool diesel = true;

        VehicleBody body;
        Truck truck;
        ParticleSystem smoke, mud, water, snow, mist;
        float smokeAcc;
        float[] wheelAcc;

        void Start()
        {
            body = GetComponent<VehicleBody>();
            truck = body as Truck;
            if (truck != null && (exhausts == null || exhausts.Length == 0)) exhausts = new[] { truck.exhaust ? truck.exhaust : transform };
            if (truck != null) smoke = ParticleFactory.Smoke(transform);
            mud = ParticleFactory.Chunks(transform, new Color(0.2f, 0.15f, 0.1f), 0.035f, 0.09f);
            water = ParticleFactory.Spray(transform, new Color(0.62f, 0.66f, 0.6f, 0.55f));
            snow = ParticleFactory.Spray(transform, new Color(0.92f, 0.94f, 0.97f, 0.7f));
            mist = ParticleFactory.Spray(transform, new Color(0.26f, 0.2f, 0.14f, 0.45f));
            if (truck != null) truck.OnShift += _ => Puff(14);
        }

        void Puff(int n)
        {
            if (!smoke || truck == null || !truck.engineOn) return;
            foreach (var e in exhausts)
            {
                var ep = new ParticleSystem.EmitParams
                {
                    position = e.position, velocity = e.up * 2.5f + Random.insideUnitSphere * 0.4f,
                    startColor = new Color(0.12f, 0.12f, 0.12f, 0.6f), startSize = 0.5f, startLifetime = 2.2f
                };
                smoke.Emit(ep, n);
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (smoke && truck != null && truck.engineOn)
            {
                float load = truck.engineLoad;
                float rate = (diesel ? 6f : 2f) + load * (diesel ? 40f : 6f);
                smokeAcc += rate * dt;
                int n = (int)smokeAcc;
                smokeAcc -= n;
                if (n > 0)
                    foreach (var e in exhausts)
                    {
                        float dark = diesel ? Mathf.Lerp(0.55f, 0.12f, load) : 0.75f;
                        var ep = new ParticleSystem.EmitParams
                        {
                            position = e.position,
                            velocity = e.up * (1.2f + load * 2.5f) + body.rb.linearVelocity * 0.3f + Random.insideUnitSphere * 0.25f,
                            startColor = new Color(dark, dark, dark, Mathf.Lerp(0.12f, 0.45f, load)),
                            startSize = Mathf.Lerp(0.25f, 0.6f, load),
                            startLifetime = Mathf.Lerp(1.5f, 3f, load)
                        };
                        smoke.Emit(ep, n);
                    }
            }

            if (wheelAcc == null || wheelAcc.Length != body.wheels.Count) wheelAcc = new float[body.wheels.Count];
            for (int wi = 0; wi < body.wheels.Count; wi++)
            {
                var w = body.wheels[wi];
                if (!w.grounded) continue;
                float slip = Mathf.Abs(w.slip);
                float spin = Mathf.Abs(w.omega * w.radius);
                Vector3 back = -w.fwd * Mathf.Sign(w.omega);
                if (w.soft != SoftType.None && (slip > 1.0f || spin > 2.5f))
                {
                    bool isSnow = w.soft == SoftType.Snow;
                    var ps = isSnow ? snow : mud;
                    // clods are rate-based: a hard-spinning tyre throws ~25/s, a rolling one a few
                    wheelAcc[wi] += Mathf.Clamp(slip * 3.5f + spin * 0.6f, 0f, 28f) * dt;
                    int count = Mathf.Min(3, (int)wheelAcc[wi]);
                    wheelAcc[wi] -= count;
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 p = w.contact + Vector3.up * (w.radius * 0.35f) + w.right * Random.Range(-0.5f, 0.5f) * w.width;
                        Vector3 v = back * Random.Range(1.5f, 2.5f + Mathf.Min(slip, 6f) * 0.6f) + Vector3.up * Random.Range(1.2f, 3.2f) + Random.insideUnitSphere * 0.6f;
                        ps.Emit(new ParticleSystem.EmitParams { position = p, velocity = v }, 1);
                    }
                    if (!isSnow && slip > 2f && Random.value < dt * 10f)
                    {
                        Vector3 p = w.contact + Vector3.up * w.radius * 0.5f;
                        mist.Emit(new ParticleSystem.EmitParams { position = p, velocity = back * 1.5f + Vector3.up * 1.2f }, 1);
                    }
                }
                if (w.waterDepth > 0.08f && Mathf.Abs(w.vLong) > 1f)
                {
                    int count = Mathf.Min(8, Mathf.CeilToInt(Mathf.Abs(w.vLong) * w.waterDepth * dt * 60f));
                    Vector3 surface = new Vector3(w.contact.x, w.contact.y + w.waterDepth, w.contact.z);
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 v = w.right * Random.Range(-2.5f, 2.5f) + Vector3.up * Random.Range(1.5f, 3.5f) + w.fwd * w.vLong * 0.4f;
                        water.Emit(new ParticleSystem.EmitParams { position = surface, velocity = v }, 1);
                    }
                }
            }
        }
    }

    public static class ParticleFactory
    {
        static Material softMat, chunkMat;
        static Texture2D softTex, chunkTex;

        static Texture2D SoftTex()
        {
            if (softTex) return softTex;
            const int s = 64;
            softTex = new Texture2D(s, s, TextureFormat.RGBA32, true) { name = "SoftParticle", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f) / s * 2f - 1f, dy = (y + 0.5f) / s * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float n = Mathf.PerlinNoise(x * 0.15f, y * 0.15f) * 0.35f + 0.65f;
                float a = Mathf.Clamp01(1f - r) * n;
                softTex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            softTex.Apply();
            return softTex;
        }

        static Texture2D ChunkTex()
        {
            if (chunkTex) return chunkTex;
            const int s = 32;
            chunkTex = new Texture2D(s, s, TextureFormat.RGBA32, true) { name = "ChunkParticle", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f) / s * 2f - 1f, dy = (y + 0.5f) / s * 2f - 1f;
                float ang = Mathf.Atan2(dy, dx);
                float edge = 0.75f + 0.2f * Mathf.Sin(ang * 5f) + 0.05f * Mathf.Sin(ang * 13f);
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = r < edge ? 1f : 0f;
                float shade = 0.7f + 0.3f * Mathf.Clamp01(1f - (dx + dy) * 0.5f - r * 0.3f);
                chunkTex.SetPixel(x, y, new Color(shade, shade, shade, a));
            }
            chunkTex.Apply();
            return chunkTex;
        }

        /// <summary>Sets up a URP particle material for soft puffs (alpha blended) or mud chunks (alpha tested).</summary>
        public static void Configure(Material m, bool chunk)
        {
            m.SetFloat("_Surface", 1f);   // transparent
            m.SetFloat("_Blend", 0f);     // alpha
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            if (chunk)
            {
                m.SetFloat("_Surface", 0f);
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.SetInt("_DstBlend", 0);
                m.SetInt("_SrcBlend", 1);
                m.SetFloat("_ZWrite", 1f);
                m.renderQueue = 2450;
            }
            else
            {
                // fade puffs that drift into the lens instead of drawing dark discs over the view
                const float near = 1.2f, far = 4.5f;
                m.SetFloat("_CameraFadingEnabled", 1f);
                m.SetFloat("_CameraNearFadeDistance", near);
                m.SetFloat("_CameraFarFadeDistance", far);
                m.SetVector("_CameraFadeParams", new Vector4(near, 1f / (far - near), 0f, 0f));
                m.EnableKeyword("_FADING_ON");
            }
        }

        static Material Mat(bool chunk)
        {
            if (chunk && chunkMat) return chunkMat;
            if (!chunk && softMat) return softMat;
            // Baked templates in Resources keep the particle shader and its keyword variants in player
            // builds; no scene material references that shader, so Shader.Find alone fails there.
            var template = Resources.Load<Material>(chunk ? "FX/ChunkParticle" : "FX/SoftParticle");
            Material m;
            if (template) m = new Material(template);
            else
            {
                var sh = Shader.Find("Universal Render Pipeline/Particles/Simple Lit") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (!sh)
                {
                    Debug.LogError("[Offroad] particle shader missing; run Offroad/1. Setup Assets");
                    return null;
                }
                m = new Material(sh);
                Configure(m, chunk);
            }
            m.SetTexture("_BaseMap", chunk ? ChunkTex() : SoftTex());
            if (chunk) chunkMat = m;
            else softMat = m;
            return m;
        }

        static ParticleSystem Base(Transform parent, string name, bool chunk)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 600;
            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mat(chunk);
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = chunk ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        public static ParticleSystem Smoke(Transform parent)
        {
            var ps = Base(parent, "FX_Smoke", false);
            var main = ps.main;
            main.startLifetime = 2.5f;
            main.startSize = 0.4f;
            main.gravityModifier = -0.04f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.5f), new Keyframe(1, 3.5f)));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0.9f, 0), new GradientAlphaKey(0.5f, 0.4f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.4f;
            noise.frequency = 0.5f;
            return ps;
        }

        public static ParticleSystem Chunks(Transform parent, Color c, float min, float max)
        {
            var ps = Base(parent, "FX_Mud", true);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(min, max);
            main.startColor = new ParticleSystem.MinMaxGradient(c, c * 0.7f);
            main.gravityModifier = 1.6f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.maxParticles = 400;
            var coll = ps.collision;
            coll.enabled = true;
            coll.type = ParticleSystemCollisionType.World;
            coll.mode = ParticleSystemCollisionMode.Collision3D;
            coll.collidesWith = LayerMask.GetMask("Default");
            coll.dampen = 0.8f;
            coll.bounce = 0.05f;
            coll.lifetimeLoss = 0.4f;
            coll.quality = ParticleSystemCollisionQuality.Low;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.8f, 1), new Keyframe(1, 0)));
            return ps;
        }

        public static ParticleSystem Spray(Transform parent, Color c)
        {
            var ps = Base(parent, "FX_Spray", false);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            main.startColor = c;
            main.gravityModifier = 1.1f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(1, 1.8f)));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1f, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            return ps;
        }
    }
}
