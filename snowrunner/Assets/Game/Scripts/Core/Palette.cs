using UnityEngine;

namespace Offroad
{
    // Art bible
    // Style: grounded, overcast Great Lakes autumn — wet brown mud, dark conifers, burnt-orange
    //        maples, cold mist; worn industrial UI in charcoal with amber signal accents.
    // Mood: low, diffuse autumn sun through high overcast; cool blue-grey bounce; valley fog.
    public static class Palette
    {
        public static readonly Color Charcoal = Hex("#14161A");      // UI panels, deepest shadow
        public static readonly Color Slate = Hex("#2A2F36");         // UI secondary panels
        public static readonly Color Bone = Hex("#E9E4D8");          // primary text
        public static readonly Color Ash = Hex("#9AA0A6");           // secondary text
        public static readonly Color Amber = Hex("#F0A830");         // accent: selection, money, objectives
        public static readonly Color Rust = Hex("#C4502B");          // warnings, damage
        public static readonly Color Moss = Hex("#7FA35A");          // positive / engaged indicators
        public static readonly Color Glacier = Hex("#7FB6D9");       // water / info
        public static readonly Color MudDark = Hex("#2E241B");       // mud base
        public static readonly Color MudWet = Hex("#3B2E22");        // churned mud
        public static readonly Color Fog = Hex("#A9B0B3");           // distance haze
        public static readonly Color SunKey = Hex("#FFE6C4");        // key light tint
        public static readonly Color SkyAmbient = Hex("#8E9DAD");    // ambient sky
        public static readonly Color EquatorAmbient = Hex("#6E6A60");
        public static readonly Color GroundAmbient = Hex("#3A3128");
        public static readonly Color ZoneLoad = Hex("#5FB0E8");      // loading zones
        public static readonly Color ZoneDeliver = Hex("#F0A830");   // delivery zones
        public static readonly Color ZoneService = Hex("#7FA35A");   // garage / fuel / repair
        public static readonly Color ZoneTower = Hex("#E9E4D8");

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        public static string Html(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    }
}
