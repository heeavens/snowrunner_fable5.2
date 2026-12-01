using UnityEngine;

namespace Offroad.World
{
    /// <summary>A crate in the wild holding an upgrade blueprint; driving close discovers it.</summary>
    public class HiddenUpgrade : MonoBehaviour
    {
        public string upgradeId;
        public float radius = 7f;
        public Transform visual;
        public Light glow;

        void Update()
        {
            if (visual) visual.Rotate(0f, 25f * Time.deltaTime, 0f, Space.World);
            if (glow) glow.intensity = 2.5f + Mathf.Sin(Time.time * 2.2f) * 0.8f;
        }

        public void SetCollected(bool collected)
        {
            if (visual) visual.gameObject.SetActive(!collected);
            if (glow) glow.enabled = !collected;
        }
    }
}
