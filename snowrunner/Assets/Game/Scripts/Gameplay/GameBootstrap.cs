using Offroad.World;
using UnityEngine;

namespace Offroad.Gameplay
{
    /// <summary>Scene start-up: index trees for winching, apply settings, hand over to the title menu.</summary>
    public class GameBootstrap : MonoBehaviour
    {
        public static System.Action ShowTitle;

        System.Collections.IEnumerator Start()
        {
            var t = Terrain.activeTerrain;
            if (t) TreeIndex.Build(t);
            Application.targetFrameRate = 120;
            yield return null;   // let every other Start (UI construction) run first
            if (ShowTitle != null) ShowTitle();
            else
            {
                // no menu layer present (test builds): drop straight into the game
                var gm = GameManager.Instance;
                if (!gm.LoadGame()) gm.NewGame();
            }
        }
    }
}
