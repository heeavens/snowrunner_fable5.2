using Offroad.Gameplay;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>Shows or hides a child depending on a world flag (broken vs. repaired bridge...).</summary>
    public class WorldFlagObject : MonoBehaviour
    {
        public string flag;
        public GameObject whenSet;
        public GameObject whenUnset;

        void Start() => Apply();

        void OnEnable() => GameManager.FlagsChanged += Apply;
        void OnDisable() => GameManager.FlagsChanged -= Apply;

        public void Apply()
        {
            bool set = GameManager.Instance != null && GameManager.Instance.HasFlag(flag);
            if (whenSet) whenSet.SetActive(set);
            if (whenUnset) whenUnset.SetActive(!set);
        }
    }
}
