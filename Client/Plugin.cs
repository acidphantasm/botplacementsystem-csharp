using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using BotPlacementSystemClient.Patches;
using BotPlacementSystemClient.Utils;
using EFT;
using Il2CppInterop.Runtime.Injection;

namespace BotPlacementSystemClient;

[BepInPlugin("com.acidphantasm.botplacementsystem", "acidphantasm-botplacementsystem", "3.0.0")]
[BepInDependency("com.fika.headless", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.fika.core", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BasePlugin
{
    public static ManualLogSource LogSource;
    internal static ManualLogSource DebugLog
    {
        get => AbpsConfig.DebugLogging?.Value == true ? LogSource : null;
    }

    internal static BotPlacementSystemServer.Models.RaidClientSettings RaidSettings { get; set; } = new();

    public static BotSpawner BotSpawnerInstance;


    public override void Load()
    {
        LogSource = Log;
        AbpsConfig.InitAdvancedSettings(Config);
        
        if (IL2CPPChainloader.Instance.Plugins.ContainsKey("com.fika.core"))
        {
            EnableFikaRegistration();
        }

        // This is all debug stuff
        ClassInjector.RegisterTypeInIl2Cpp<SpawnPointGetter>();
        ClassInjector.RegisterTypeInIl2Cpp<SpawnPointEditor>();
        ClassInjector.RegisterTypeInIl2Cpp<BotDespawner>();
        new GameworldOnStartedPatch().Enable();

        // This is real stuff
        new BossSpawnScenarioStopPatch().Enable();
        new BotOwnerCreationPatch().Enable();
        new PlayerOnDeadPatch().Enable();
        new DebugMapVariantPatch().Enable();
        new LocalRaidStartedPatch().Enable();
        new SpawnPointEditorInputPatch().Enable();
        new MovedSpawnPointPatch().Enable();
        new HumanSpawnPointPatch().Enable();
        new HumanSpawnRegistrationPatch().Enable();
        new SetMaxBotCountPatch().Enable();
        new BossSpawnScenarioSpawnProgressPatch().Enable();
        new BossSpawnScenarioInitPatch().Enable();
        new BossProgressiveRegressivePatch().Enable();
        new PmcSpawnHookPatch().Enable();
        new AssaultGroupPatch().Enable();
        new NonWavesSpawnSystemPatch().Enable();
        new TryToSpawnInZonePatch().Enable();
        new OpeningMarksmanDelayPatch().Enable();
        new OpeningMarksmanWavePatch().Enable();
        new IsPlayerEnemyPatch().Enable();
        new PmcHostilityEvaluationPatch().Enable();
        new PmcPlayerHostilityEvaluationPatch().Enable();
        new BotHostilityTracePatch().Enable();
        new BotsControllerInitPatch().Enable();
    }

    private static void EnableFikaRegistration()
    {
        var directory = System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
        var path = System.IO.Path.Combine(directory, "acidphantasm-botplacementsystem.net.dll");
        if (!System.IO.File.Exists(path))
        {
            DebugLog?.LogWarning("Fika is loaded but acidphantasm-botplacementsystem.net.dll is missing. Remote human registration is unavailable.");
            return;
        }

        try
        {
            var assembly = System.Reflection.Assembly.LoadFrom(path);
            var sync = assembly.GetType("BotPlacementSystemNet.HumanStartSync", true);
            sync.GetMethod("Enable").Invoke(System.Activator.CreateInstance(sync), null);
        }
        catch (System.Exception exception)
        {
            LogSource.LogError($"Unable to enable Fika human registration: {exception}");
        }
    }
}
