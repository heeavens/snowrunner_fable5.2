using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{
    public enum PoiType { Garage, Fuel, Repair, Loading, Delivery, Watchtower, Upgrade, Truck, Visit, Landmark, Town }

    [Serializable]
    public class Poi
    {
        public string id;
        public string name;
        public PoiType type;
        public Vector3 position;
        public float radius = 10f;
        public string region;      // watchtower id revealing this point
    }

    /// <summary>Generated map metadata: points of interest, map texture, world size.</summary>
    public class MapInfo : ScriptableObject
    {
        public string regionName = "Кедровый Ручей";
        public string stateName = "Мичиган, США";
        public Vector2 size = new Vector2(1600f, 1600f);
        public Texture2D mapTexture;
        public List<Poi> pois = new List<Poi>();

        public Poi Get(string id) => pois.Find(p => p.id == id);

        public Vector2 ToUV(Vector3 world) => new Vector2(world.x / size.x, world.z / size.y);
    }
}
