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

    internal static BotPlacementSystemServer.Models.RaidClientSettings RaidSettings { get; set; } = new();

    public static BotSpawner BotSpawnerInstance;


    public override void Load()
    {
        LogSource = Log;
        AbpsConfig.InitAdvancedSettings(Config);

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
        new HumanScavSpawnPointPatch().Enable();
        new SetMaxBotCountPatch().Enable();
        new BossSpawnScenarioSpawnProgressPatch().Enable();
        new BossSelectionPatch().Enable();
        new BossProgressiveRegressivePatch().Enable();
        new PmcSpawnHookPatch().Enable();
        new AssaultGroupPatch().Enable();
        new NonWavesSpawnSystemPatch().Enable();
        new TryToSpawnInZonePatch().Enable();
        new IsPlayerEnemyPatch().Enable();
        new PmcAddEnemyPatch().Enable();
        new BotHostilityTracePatch().Enable();
        new BossChanceTracePatch().Enable();
        new BotsControllerInitPatch().Enable();
    }
}
