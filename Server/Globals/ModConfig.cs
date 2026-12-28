using System.Reflection;
using BotPlacementSystemServer.Helpers;
using BotPlacementSystemServer.Models;
using BotPlacementSystemServer.Models.Enums;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Utils;

namespace BotPlacementSystemServer.Globals;

using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Server;

[Injectable (InjectionType.Singleton, TypePriority = OnLoadOrder.Preload)]
public class ModConfig : IOnLoad
{
    private static JsonUtil _jsonUtil = null!;
    private static FileUtil _fileUtil = null!;
    private static ISptLogger<ModConfig> _logger = null!;
    
    public static MapZoneDefaults? MapZoneDefaults { get; private set; }
    public static Dictionary<string, string[]> BossZones { get; } = [];
    public static BossWaveDefaults? BossWaveDefaults { get; private set; }
    public static MapBossSpawnDefaults? MapBossSpawnDefaults { get; private set; }
    public static PmcDefaults? PmcDefaults { get; private set; }
    public static ScavDefaults? ScavDefaults { get; private set; }
    public static HostilityDefaults? HostilityDefaults { get; private set; }
    public static AbpsConfig Config {get; private set;} = null!;
    public static AbpsConfig OriginalConfig {get; private set;} = null!;
    
    private static int _isActivelyProcessingFlag = 0;
    
    public static string? _modPath = null!;
    
    public static event Action? ConfigChanged;

    public ModConfig(
        JsonUtil jsonUtil,
        FileUtil fileUtil,
        ModHelper modHelper,
        ISptLogger<ModConfig> logger)
    {
        _modPath = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        _jsonUtil = jsonUtil;
        _fileUtil = fileUtil;
        _logger = logger;
    }
    
    public async Task OnLoadAsync(CancellationToken token)
    {
        var configPath = Path.Combine(_modPath, "config.json");
        var defaultConfigPath = Path.Combine(_modPath, "Defaults", "config.default.json");
        
        if (!File.Exists(configPath))
        {
            File.Copy(defaultConfigPath, configPath);
        }
        
        var rawConfig = await _fileUtil.ReadFileAsync(configPath, token);
        var rawDefaultConfig = await _fileUtil.ReadFileAsync(defaultConfigPath, token);
        
        Config = _jsonUtil.Deserialize<AbpsConfig>(rawConfig) ?? throw new ArgumentNullException();
        
        if (ConfigHelper.IsJsonOutdated(rawConfig, rawDefaultConfig, Config))
        {
            await _fileUtil.WriteFileAsync(configPath, _jsonUtil.Serialize(Config, true)!);
            _logger.Success("[ABPS] Config updated and/or repaired.");
        }
        
        OriginalConfig = DeepClone(Config);
        
        MapZoneDefaults = await _jsonUtil.DeserializeFromFileAsync<MapZoneDefaults>(Path.Combine(_modPath, "Defaults", "MapZones.json"), token) ?? throw new ArgumentNullException();
        BossWaveDefaults = await _jsonUtil.DeserializeFromFileAsync<BossWaveDefaults>(Path.Combine(_modPath, "Defaults", "Bosses.json"), token) ?? throw new ArgumentNullException();
        MapBossSpawnDefaults = await _jsonUtil.DeserializeFromFileAsync<MapBossSpawnDefaults>(Path.Combine(_modPath, "Defaults", "MapBossSpawns.json"), token) ?? throw new ArgumentNullException();
        foreach (var map in Controllers.BossSpawns.Maps.Keys)
        {
            var catalog = await _jsonUtil.DeserializeFromFileAsync<BossZoneCatalog>(Path.Combine(_modPath, "Defaults", "BossZones", $"{map}.json"), token) ?? throw new ArgumentNullException();
            BossZones[map] = catalog.Zones.Select(zone => zone.Name).ToArray();
        }

        PmcDefaults = await _jsonUtil.DeserializeFromFileAsync<PmcDefaults>(Path.Combine(_modPath, "Defaults", "PMCs.json"), token) ?? throw new ArgumentNullException();
        ScavDefaults = await _jsonUtil.DeserializeFromFileAsync<ScavDefaults>(Path.Combine(_modPath, "Defaults", "Scavs.json"), token) ?? throw new ArgumentNullException();
        HostilityDefaults = await _jsonUtil.DeserializeFromFileAsync<HostilityDefaults>(Path.Combine(_modPath, "Defaults", "Hostility.json"), token) ?? throw new ArgumentNullException();
    }
    
    public static async Task<ConfigOperationResult> ReloadConfig(CancellationToken token = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
            return ConfigOperationResult.ActiveProcess;

        try
        {
            var configPath = Path.Combine(_modPath, "config.json");
            var configTask = _jsonUtil.DeserializeFromFileAsync<AbpsConfig>(configPath, token);

            await Task.WhenAll(configTask);

            Config = configTask.Result ?? throw new ArgumentNullException(nameof(Config));
            OriginalConfig = DeepClone(Config);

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
    
    public static async Task<ConfigOperationResult> SaveConfig(CancellationToken token = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
            return ConfigOperationResult.ActiveProcess;

        try
        {
            var configPath = Path.Combine(_modPath, "config.json");

            var serializedConfigTask = Task.Run(() => _jsonUtil.Serialize(Config, true));
            await Task.WhenAll(serializedConfigTask);

            var writeConfigTask = _fileUtil.WriteFileAsync(configPath, serializedConfigTask.Result!, token);
            await Task.WhenAll(writeConfigTask);

            // Update 'Original' config stuff since we've saved so the 'Undo' function works
            OriginalConfig = _jsonUtil.Deserialize<AbpsConfig>(serializedConfigTask.Result!)!;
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