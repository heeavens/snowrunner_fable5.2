using System;
using System.Collections.Generic;
using System.IO;
using Offroad.Vehicles;
using UnityEngine;

namespace Offroad.Gameplay
{
    [Serializable]
    public class TruckSave
    {
        public string uid, spec;
        public Vector3 pos;
        public Quaternion rot;
        public TruckConfig config;
        public float fuel, hpEngine, hpGearbox, hpSuspension, hpTank, dirt;
        public List<CargoType> cargo = new List<CargoType>();
        public bool inGarage;
    }

    [Serializable]
    public class TrailerSave
    {
        public string uid, id;
        public Vector3 pos;
        public Quaternion rot;
        public List<CargoType> cargo = new List<CargoType>();
        public string attachedTo;
    }

    [Serializable]
    public class ContractSave
    {
        public string id;
        public ContractState state;
        public int[] progress;
    }

    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public int money = 12000;
        public int xp;
        public float playTime;
        public string activeTruck;
        public string tracked;
        public List<string> flags = new List<string>();
        public List<string> towers = new List<string>();
        public List<string> discovered = new List<string>();
        public List<string> foundUpgrades = new List<string>();
        public List<string> ownedUpgrades = new List<string>();
        public List<TruckSave> trucks = new List<TruckSave>();
        public List<TrailerSave> trailers = new List<TrailerSave>();
        public List<ContractSave> contracts = new List<ContractSave>();
        public string fog;
        public bool endingShown;
    }

    [Serializable]
    public class SettingsData
    {
        public float master = 0.9f, music = 0.6f, sfx = 0.9f, ambient = 0.8f;
        public int quality = 1;           // 0 low, 1 high, 2 ultra
        public bool fullscreen = true;
        public int resWidth, resHeight;   // 0 = the display's own resolution
        public bool vsync = true;
        public float sensitivity = 0.12f;
        public bool invertY;
        public float fov = 55f;
        public float drawDistance = 1f;
        public bool kmh = true;
        public bool showHints = true;
    }

    public static class SaveSystem
    {
        static string SavePath => Path.Combine(Application.persistentDataPath, "offroad_save.json");
        static string SettingsPath => Path.Combine(Application.persistentDataPath, "offroad_settings.json");

        public static bool HasSave => File.Exists(SavePath);

        /// <summary>Benchmark runs play a throwaway session and must not touch the player's files.</summary>
        public static bool ReadOnly;

        public static void Save(SaveData d)
        {
            if (ReadOnly) return;
            try
            {
                File.WriteAllText(SavePath + ".tmp", JsonUtility.ToJson(d));
                if (File.Exists(SavePath)) File.Delete(SavePath);
                File.Move(SavePath + ".tmp", SavePath);
            }
            catch (Exception e) { Debug.LogWarning("[Offroad] save failed: " + e.Message); }
        }

        public static SaveData Load()
        {
            try
            {
                if (!HasSave) return null;
                return JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Offroad] save unreadable: " + e.Message);
                return null;
            }
        }

        public static void Delete()
        {
            if (HasSave) File.Delete(SavePath);
        }

        public static SettingsData LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsPath)) return JsonUtility.FromJson<SettingsData>(File.ReadAllText(SettingsPath));
            }
            catch { }
            return new SettingsData();
        }

        public static void SaveSettings(SettingsData s)
        {
            if (ReadOnly) return;
            try { File.WriteAllText(SettingsPath, JsonUtility.ToJson(s)); }
            catch (Exception e) { Debug.LogWarning("[Offroad] settings save failed: " + e.Message); }
        }
    }
}
