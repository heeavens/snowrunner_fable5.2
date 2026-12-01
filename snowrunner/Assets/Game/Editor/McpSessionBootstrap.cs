using System;
using System.Linq;
using UnityEditor;

namespace Offroad.EditorTools
{
    // The MCP server in this setup talks to Unity over the stdio bridge, but the global
    // preference selects HTTP. Pin stdio for this editor session only (no EditorPrefs change).
    [InitializeOnLoad]
    static class McpSessionBootstrap
    {
        static McpSessionBootstrap()
        {
            EditorApplication.delayCall += StartStdioBridge;
        }

        static void StartStdioBridge()
        {
            try
            {
                var assembly = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "MCPForUnity.Editor");
                if (assembly == null) return;

                var host = assembly.GetType("MCPForUnity.Editor.Services.Transport.Transports.StdioBridgeHost");
                bool running = (bool)host.GetProperty("IsRunning").GetValue(null);
                if (running) return;

                var cacheType = assembly.GetType("MCPForUnity.Editor.Services.EditorConfigurationCache");
                var cache = cacheType.GetProperty("Instance").GetValue(null);
                cacheType.GetMethod("PinStdioForSession").Invoke(cache, null);
                host.GetMethod("StartAutoConnect").Invoke(null, null);
                UnityEngine.Debug.Log("[Offroad] MCP stdio bridge started for this session.");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[Offroad] Could not start MCP stdio bridge: " + e.Message);
            }
        }
    }
}
