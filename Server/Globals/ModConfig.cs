using System.Reflection;
using SPTarkov.Server.Core.Models.Spt.Mod;
using BotPlacementSystemServer.Helpers;
using BotPlacementSystemServer.Models;
using BotPlacementSystemServer.Models.Enums;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Utils;

namespace BotPlacementSystemServer.Globals;

using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Server;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.Preload)]
public class ModConfig : IOnLoad
{
    private readonly IReadOnlyList<SptMod> _installedMods;
    public static bool SeasonBackportInstalled { get; private set; }

    private static JsonUtil _jsonUtil = null!;
    private static FileUtil _fileUtil = null!;
    private static ISptLogger<ModConfig> _logger = null!;

    public static Dictionary<string, BotRoleDefinition> BotRoleNames { get; private set; } = [];
    public static Dictionary<string, ScavWaveArea> DefaultScavWaveAreas { get; private set; } = [];
    public static System.Collections.Concurrent.ConcurrentDictionary<string, List<MapSpawnPoint>> PmcSpawnPoints { get; } = [];
    public static System.Collections.Concurrent.ConcurrentDictionary<string, BossZoneCatalog> BossZones { get; } = [];
    public static BossWaveDefaults? BossWaveDefaults
    {
        get; private set;
    }
    public static MapBossSpawnDefaults? MapBossSpawnDefaults
    {
        get; private set;
    }
    public static PmcDefaults? PmcDefaults
    {
        get; private set;
    }
    public static ScavDefaults? ScavDefaults
    {
        get; private set;
    }
    public static HostilityDefaults? HostilityDefaults
    {
        get; private set;
    }
    public static ScavConfig DefaultScavConfig { get; private set; } = null!;
    public static AbpsConfig EditorConfig { get; private set; } = null!;
    public static AbpsConfig OriginalConfig { get; private set; } = null!;

    private static int _isActivelyProcessingFlag;

    public static string ModPath = null!;

    public static event Action? ConfigChanged;

    public ModConfig(
        IReadOnlyList<SptMod> installedMods,
        JsonUtil jsonUtil,
        FileUtil fileUtil,
        ModHelper modHelper,
        ISptLogger<ModConfig> logger)
    {
        ModPath = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        _installedMods = installedMods;
        _jsonUtil = jsonUtil;
        _fileUtil = fileUtil;
        _logger = logger;
    }

    public async Task OnLoadAsync(CancellationToken token)
    {
        (EditorConfig, _) = await ReadConfig(token);
        OriginalConfig = DeepClone(EditorConfig);

        DefaultScavWaveAreas = await _jsonUtil.DeserializeFromFileAsync<Dictionary<string, ScavWaveArea>>(Path.Combine(ModPath, "Defaults", "ScavWaveAreas.json"), token) ?? throw new ArgumentNullException();

        var botNames = await _jsonUtil.DeserializeFromFileAsync<Dictionary<string, BotRoleDefinition>>(Path.Combine(ModPath, "Defaults", "BotNames.json"), token) ?? throw new ArgumentNullException();
        BotRoleNames = new(botNames, StringComparer.OrdinalIgnoreCase);
        BossWaveDefaults = await _jsonUtil.DeserializeFromFileAsync<BossWaveDefaults>(Path.Combine(ModPath, "Defaults", "Bosses.json"), token) ?? throw new ArgumentNullException();
        MapBossSpawnDefaults = await _jsonUtil.DeserializeFromFileAsync<MapBossSpawnDefaults>(Path.Combine(ModPath, "Defaults", "MapBossSpawns.json"), token) ?? throw new ArgumentNullException();
        SeasonBackportInstalled = _installedMods.Any(mod => mod.ModMetadata.ModGuid == "com.sptushonka.seasonbackport.server");
        if (SeasonBackportInstalled)
        {
            var folder = Path.Combine(ModPath, "Defaults", "SeasonBackport");
            var names = await _jsonUtil.DeserializeFromFileAsync<Dictionary<string, BotRoleDefinition>>(Path.Combine(folder, "BotNames.json"), token) ?? throw new InvalidDataException();
            var templates = await _jsonUtil.DeserializeFromFileAsync<BossWaveDefaults>(Path.Combine(folder, "Bosses.json"), token) ?? throw new InvalidDataException();
            var encounters = await _jsonUtil.DeserializeFromFileAsync<MapBossSpawnDefaults>(Path.Combine(folder, "MapBossSpawns.json"), token) ?? throw new InvalidDataException();
            foreach (var (role, name) in names)
            {
                BotRoleNames.Add(role, name);
                BossWaveDefaults.Add(role, templates[role]);
            }

            MapBossSpawnDefaults.Add("end_of_line", encounters["end_of_line"]);
            Controllers.BossSpawns.RegisterEndOfLine();
        }

        foreach (var role in BossWaveDefaults.Keys.Where(role => !BotNames.CanManage(role)).ToList())
        {
            BossWaveDefaults.Remove(role);
        }
        foreach (var map in Controllers.BossSpawns.Maps.Keys)
        {
            var catalog = await _jsonUtil.DeserializeFromFileAsync<BossZoneCatalog>(Path.Combine(ModPath, "Defaults", map == "end_of_line" ? "SeasonBackport" : "BossZones", $"{map}.json"), token) ?? throw new ArgumentNullException();
            BossZones[map] = catalog;
            Controllers.CustomSpawnPoints.Load(map);
        }
        PmcDefaults = await _jsonUtil.DeserializeFromFileAsync<PmcDefaults>(Path.Combine(ModPath, "Defaults", "PMCs.json"), token) ?? throw new ArgumentNullException();
        ScavDefaults = await _jsonUtil.DeserializeFromFileAsync<ScavDefaults>(Path.Combine(ModPath, "Defaults", "Scavs.json"), token) ?? throw new ArgumentNullException();
        HostilityDefaults = await _jsonUtil.DeserializeFromFileAsync<HostilityDefaults>(Path.Combine(ModPath, "Defaults", "Hostility.json"), token) ?? throw new ArgumentNullException();
    }

    private static async Task<(AbpsConfig Config, ConfigOperationResult Result)> ReadConfig(CancellationToken token)
    {
        var configPath = Path.Combine(ModPath, "config.json");
        var defaultConfigPath = Path.Combine(ModPath, "Defaults", "config.default.json");
        var defaults = await _fileUtil.ReadFileAsync(defaultConfigPath, token);
        
        var shipped = _jsonUtil.Deserialize<AbpsConfig>(defaults) ?? throw new InvalidDataException("Invalid ABPS defaults.");
        DefaultScavConfig = shipped.ScavConfig;
        if (!File.Exists(configPath))
        {
            File.Copy(defaultConfigPath, configPath);
            return (shipped, ConfigOperationResult.Success);
        }

        var defaultSettings = ConfigHelper.ParseConfig(defaults);
        var saved = await _fileUtil.ReadFileAsync(configPath, token);
        System.Text.Json.Nodes.JsonObject original;
        AbpsConfig config;
        try
        {
            original = ConfigHelper.ParseConfig(saved);
            var merged = original.DeepClone().AsObject();
            ConfigHelper.ApplyMissingDefaults(merged, defaultSettings);
            config = _jsonUtil.Deserialize<AbpsConfig>(merged.ToJsonString()) ?? throw new System.Text.Json.JsonException("The saved settings could not be deserialized.");
        }
        catch (System.Text.Json.JsonException error)
        {
            var backupPath = Path.Combine(ModPath, $"config.invalid.{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}.bak");
            await ReplaceConfig(configPath, defaults, backupPath, token);
            _logger.Warning($"[ABPS] Could not read config.json. Restored the bundled defaults. Original file saved to {backupPath}. Details: {error.Message}");
            return (shipped, ConfigOperationResult.RestoredDefaults);
        }
        
        var updated = _jsonUtil.Serialize(config, true) ?? throw new InvalidDataException("Unable to serialize the updated ABPS config.");
        if (!System.Text.Json.Nodes.JsonNode.DeepEquals(original, ConfigHelper.ParseConfig(updated)))
        {
            await ReplaceConfig(configPath, updated, configPath + ".bak", token);
            _logger.Warning("[ABPS] Updated config.json to the current model. Previous settings file saved as config.json.bak.");
        }
        
        return (config, ConfigOperationResult.Success);
    }

    private static async Task ReplaceConfig(string configPath, string contents, string backupPath, CancellationToken token)
    {
        var temporaryPath = Path.Combine(ModPath, $"config.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(temporaryPath, contents, token);
            token.ThrowIfCancellationRequested();
            File.Replace(temporaryPath, configPath, backupPath);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    public static async Task<ConfigOperationResult> ReloadConfig(CancellationToken token = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
        {
            return ConfigOperationResult.ActiveProcess;
        }

        try
        {
            var (config, result) = await ReadConfig(token);
            EditorConfig = config;
            OriginalConfig = DeepClone(EditorConfig);

            ConfigChanged?.Invoke();

            return result;
        }
        catch (Exception ex)
        {
            _logger.Error(ex.ToString());
            return ConfigOperationResult.Failure;
        }
        finally
        {
            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }

    public static async Task<ConfigOperationResult> SaveConfig(CancellationToken token = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
        {
            return ConfigOperationResult.ActiveProcess;
        }

        try
        {
            var configPath = Path.Combine(ModPath, "config.json");

            var serializedConfig = _jsonUtil.Serialize(EditorConfig, true)!;
            var savedConfig = _jsonUtil.Deserialize<AbpsConfig>(serializedConfig)!;
            await _fileUtil.WriteFileAsync(configPath, serializedConfig, token);

            OriginalConfig = savedConfig;
            ConfigChanged?.Invoke();

            return ConfigOperationResult.Success;
        }
        catch (Exception ex)
        {
            _logger.Error(ex.ToString());
            return ConfigOperationResult.Failure;
        }
        finally
        {
            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }

    private static T DeepClone<T>(T source)
    {
        var json = _jsonUtil.Serialize(source);
        return _jsonUtil.Deserialize<T>(json)!;
    }
}
