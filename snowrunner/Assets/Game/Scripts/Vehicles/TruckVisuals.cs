using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicles
{
    /// <summary>Tyre mesh swaps, axle beams that follow the wheels, add-on toggles and lamps.</summary>
    public class TruckVisuals : MonoBehaviour
    {
        [Serializable]
        public class TyreMesh
        {
            public TyreType tyre;
            public Mesh single;
            public Mesh dual;
        }

        public List<TyreMesh> tyreMeshes = new List<TyreMesh>();
        public Transform[] axles = Array.Empty<Transform>();
        public GameObject flatbed, saddle, logCarrier, fuelTank, winchModel, snorkel;
        public Renderer[] lampRenderers = Array.Empty<Renderer>();
        public Light[] lights = Array.Empty<Light>();

        VehicleBody body;
        Truck truck;
        MaterialPropertyBlock lampBlock;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        void Awake()
        {
            body = GetComponent<VehicleBody>();
            truck = body as Truck;
            lampBlock = new MaterialPropertyBlock();
        }

        void Start() => Apply();

        public void Apply()
        {
            if (truck != null)
            {
                var cfg = truck.config;
                SetWheelMeshes(cfg.tyre);
                if (flatbed) flatbed.SetActive(cfg.addon == AddonType.Flatbed);
                if (saddle) saddle.SetActive(cfg.addon == AddonType.Saddle);
                if (logCarrier) logCarrier.SetActive(cfg.addon == AddonType.LogCarrier);
                if (fuelTank) fuelTank.SetActive(cfg.addon == AddonType.FuelTank);
                if (snorkel) snorkel.SetActive(cfg.snorkel);
                if (winchModel) winchModel.SetActive(true);
            }
            if (body) body.RefreshRenderers();
        }

        void SetWheelMeshes(TyreType t)
        {
            TyreMesh best = null;
            foreach (var tm in tyreMeshes)
                if (tm.tyre == t) best = tm;
            if (best == null && tyreMeshes.Count > 0) best = tyreMeshes[0];
            if (best == null) return;
            foreach (var w in body.wheels)
            {
                if (!w.visual) continue;
                var mf = w.visual.GetComponentInChildren<MeshFilter>();
                if (!mf) continue;
                bool dual = w.width > 0.5f;
                var mesh = dual && best.dual ? best.dual : best.single;
                if (mesh) mf.sharedMesh = mesh;
            }
        }

        void LateUpdate()
        {
            // axle beams sit between their two hubs
            for (int a = 0; a < axles.Length; a++)
            {
                var ax = axles[a];
                if (!ax) continue;
                Transform l = null, r = null;
                foreach (var w in body.wheels)
                {
                    if (w.axle != a || !w.visual) continue;
                    if (w.side < 0) l = w.visual; else r = w.visual;
                }
                if (!l || !r) continue;
                Vector3 lp = l.localPosition, rp = r.localPosition;
                ax.localPosition = (lp + rp) * 0.5f;
                Vector3 across = rp - lp;
                ax.localRotation = Quaternion.FromToRotation(Vector3.right, across.normalized);
            }

            if (truck != null)
            {
                bool on = truck.lightsOn && truck.engineOn;
                foreach (var r in lampRenderers)
                {
                    if (!r) continue;
                    r.GetPropertyBlock(lampBlock);
                    lampBlock.SetColor(EmissionId, on ? new Color(4f, 3.6f, 3f) : new Color(0.15f, 0.14f, 0.12f));
                    r.SetPropertyBlock(lampBlock);
                }
                foreach (var l in lights) if (l) l.enabled = on;
            }
        }
    }
}
