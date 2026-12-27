using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

public class BotZoneVisualizer : MonoBehaviour
{
    public BotZoneVisualizer(System.IntPtr pointer) : base(pointer)
    {
    }

    
    private List<BotZone> _botZones = [];
    
    public void Awake()
    {
        if (Plugin.BotSpawnerInstance is not null)
        {
            Plugin.LogSource.LogInfo("BotSpawner was not null - trying to visualize botzones");
            _botZones = Plugin.BotSpawnerInstance._allBotZones.ToList();

            foreach (var botZone in _botZones)
            {
                var gameObject = botZone.gameObject;
                gameObject.AddComponent<BoundsVisualizer>();
            }
                
        }
        else
        {
            Plugin.LogSource.LogInfo("BotSpawner was null");
        }
    }
}