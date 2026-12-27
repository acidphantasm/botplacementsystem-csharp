using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BotPlacementSystemClient.Utils;
using EFT;
using System.Text.Json;
using SPTushonka.Common.Http;

namespace BotPlacementSystemClient.Spawning;

using EFT.Communications;

public class BossSpawnTracking
{
    private static Dictionary<string, CustomizedObject> BossInfoOutOfRaid { get; set; } = [];
    public static Dictionary<string, CustomizedObject> BossInfoForProfile { get; private set; } = [];

    public static readonly HashSet<WildSpawnType> TrackedBosses =
    [
        WildSpawnType.bossBoar,
        WildSpawnType.bossBully,
        WildSpawnType.bossGluhar,
        WildSpawnType.bossKilla,
        WildSpawnType.bossKnight,
        WildSpawnType.bossKolontay,
        WildSpawnType.bossKojaniy,
        WildSpawnType.bossSanitar,
        WildSpawnType.bossTagilla,
        WildSpawnType.bossPartisan,
        WildSpawnType.bossZryachiy,
        WildSpawnType.arenaFighterEvent,
        WildSpawnType.sectantPriest
    ];

    /*
     *
     *  (WildSpawnType) 199,                // Legion
     *  (WildSpawnType) 801,                // Punisher
     */

    public static void UpdateBossSpawnChance(WildSpawnType boss)
    {
        var bossName = boss.ToString();

        if (!BossInfoForProfile.TryGetValue(bossName, out var info))
        {
            info = new CustomizedObject
            {
                Chance = Plugin.MinimumChance,
                SpawnedLastRaid = true
            };

            BossInfoForProfile.Add(bossName, info);
        }
        else
        {
            info.SpawnedLastRaid = true;
        }
    }

    public static void EndRaidMergeData()
    {
        BossInfoOutOfRaid = BossInfoForProfile;
        SaveRaidEndInServer();
    }

    public static void SaveRaidEndInServer()
    {
        try
        {
            var profile = Utility.GetPlayerProfile().ProfileId;
                
            var jsonString = JsonSerializer.Serialize(
                new RequestData() { Data = BossInfoOutOfRaid, ProfileId = profile }, new JsonSerializerOptions { IncludeFields = true });
                
            RequestHandler.PutJsonAsync("/botplacementsystem/save", jsonString);
            BossInfoForProfile.Clear();
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError("Failed to save: " + ex.ToString());
            NotificationManager.DisplayWarningNotification("Failed to save ABPS Progressive Boss data - check the server");
        }
    }

    public static async Task LoadFromServer()
    {
        try
        {
            var profile = Utility.GetPlayerProfile().ProfileId;
                
            var payload = await RequestHandler.GetJsonAsync("/botplacementsystem/load");
            var retrievedData =
                JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, CustomizedObject>>>(payload, new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true });

            BossInfoForProfile = retrievedData.TryGetValue(profile, out var value) ? value : new Dictionary<string, CustomizedObject>();
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError("Failed to load: " + ex.ToString());
            NotificationManager.DisplayWarningNotification("Failed to load ABPS Progressive Boss data - check the server");
        }
    }

    public class CustomizedObject
    {
        public bool SpawnedLastRaid;
        public int Chance;
    }
        
    private struct RequestData
    {
        public string ProfileId;
        public Dictionary<string, CustomizedObject> Data;
    }
}