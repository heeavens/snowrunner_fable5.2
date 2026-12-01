using System;
using UnityEngine;

namespace Offroad.Vehicles
{
    public enum CouplingType { Ball, Pintle, KingPin }

    /// <summary>Unpowered vehicle that couples to a truck's hitch or fifth wheel.</summary>
    public class Trailer : VehicleBody
    {
        public string trailerId;
        public string displayName = "Прицеп";
        public CouplingType coupling = CouplingType.Pintle;
        public Transform couplingPoint;
        public float emptyMass = 1500f;
        public CargoBed bed;
        public Vector3 comLocal = new Vector3(0f, 0.8f, 0f);

        [NonSerialized] public Truck towedBy;
        ConfigurableJoint joint;

        protected override void Awake()
        {
            baseMass = emptyMass;
            baseCom = comLocal;
            base.Awake();
            ApplyMass();
            if (bed) bed.Changed += () => { extraMass = bed.Mass; ApplyMass(); };
        }

        protected override void PreStep(float dt)
        {
            if (towedBy)
            {
                brakeInput = Mathf.Max(towedBy.brakeInput, towedBy.handbrake ? 1f : 0f) * 0.8f;
                handbrake = false;
            }
            else
            {
                handbrake = true;
                brakeInput = 1f;
            }
        }

        public bool IsAttached => joint != null && towedBy != null;

        public void Attach(Truck t, Transform hitch)
        {
            if (IsAttached) Detach();
            // align coupling point onto the hitch before creating the joint
            Vector3 delta = hitch.position - couplingPoint.position;
            rb.position += delta;
            transform.position += delta;
            Physics.SyncTransforms();

            joint = gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = t.rb;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = transform.InverseTransformPoint(couplingPoint.position);
            joint.connectedAnchor = t.transform.InverseTransformPoint(hitch.position);
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularYMotion = ConfigurableJointMotion.Limited;
            joint.angularXMotion = ConfigurableJointMotion.Limited;
            joint.angularZMotion = ConfigurableJointMotion.Limited;
            bool semi = coupling == CouplingType.KingPin;
            joint.angularYLimit = new SoftJointLimit { limit = semi ? 88f : 80f };
            joint.lowAngularXLimit = new SoftJointLimit { limit = semi ? -12f : -30f };
            joint.highAngularXLimit = new SoftJointLimit { limit = semi ? 12f : 30f };
            joint.angularZLimit = new SoftJointLimit { limit = semi ? 8f : 25f };
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.enableCollision = false;
            joint.massScale = 1f;
            joint.connectedMassScale = 1.6f;
            towedBy = t;
            t.IgnoreBody(rb, true);
            IgnoreBody(t.rb, true);
            foreach (var a in GetComponentsInChildren<Collider>())
            foreach (var b in t.GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(a, b, true);
        }

        public void Detach()
        {
            if (joint) Destroy(joint);
            joint = null;
            if (towedBy)
            {
                towedBy.IgnoreBody(rb, false);
                IgnoreBody(towedBy.rb, false);
                var t = towedBy;
                foreach (var a in GetComponentsInChildren<Collider>())
                foreach (var b in t.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(a, b, false);
            }
            towedBy = null;
        }

        public string TypeLabel => coupling == CouplingType.KingPin ? "Полуприцеп" : "Прицеп";
    }
}
