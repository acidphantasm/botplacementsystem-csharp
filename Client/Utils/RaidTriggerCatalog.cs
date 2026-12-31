using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.GameTriggers;
using EFT.Interactive;
using EFT.Quests;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

internal class RaidTriggerCatalog
{
    private readonly HashSet<(string Name, string Id)> _observed = [];
    private GlobalEventDispatcher _dispatcher;
    private Il2CppSystem.Action<string> _onEvent;
    private GlobalEventDispatcher.WorldInteractiveObjectDelegate _onInteract;

    public void Listen()
    {
        var dispatcher = Singleton<GlobalEventDispatcher>.Instance;
        if (dispatcher == null || dispatcher.Pointer == _dispatcher?.Pointer)
        {
            return;
        }

        Stop();
        _dispatcher = dispatcher;
        _onEvent = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<string>>(new Action<string>(id => _observed.Add(("botEvent", id))));
        _onInteract = DelegateSupport.ConvertDelegate<GlobalEventDispatcher.WorldInteractiveObjectDelegate>(new Action<string, Vector3>((id, _) => _observed.Add(("interactObject", id))));
        dispatcher.add_OnEvent(_onEvent);
        dispatcher.add_OnInteractObject(_onInteract);
    }

    public void Stop()
    {
        if (_dispatcher == null)
        {
            return;
        }

        _dispatcher.remove_OnEvent(_onEvent);
        _dispatcher.remove_OnInteractObject(_onInteract);
        _dispatcher = null;
    }

    public List<object> Collect(GameWorld world)
    {
        Listen();
        Dictionary<(string Name, string Id), SortedSet<string>> triggers = [];
        void Add(string name, string id, string source)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) || name == "none")
            {
                return;
            }

            if (!triggers.TryGetValue((name, id), out var sources))
            {
                sources = new(StringComparer.Ordinal);
                triggers.Add((name, id), sources);
            }

            sources.Add(source);
        }

        foreach (var item in SceneObjects<WorldInteractiveObject>())
        {
            Add("interactObject", item.Id, $"scene candidate: {item.GetIl2CppType().Name} ({item.name})");
        }

        foreach (var handler in SceneObjects<HandlerBotsEvent>())
        {
            Add("botEvent", handler._botsEventId, $"scene handler: {handler.name}");
        }

        foreach (var place in SceneObjects<AIPlaceLogicEventRaise>())
        {
            if (place.EnterRaise || place.ExitRaise)
            {
                Add("botEvent", place.EventName, $"scene emitter: {place.name}");
            }
        }

        foreach (var place in SceneObjects<AIPlaceLogicPartisan>())
        {
            Add("botEvent", AIPlaceLogicPartisan.PARTISAN_TRIGGER, $"Partisan event: {place.name}");
        }

        var waves = Singleton<IBotGame>.Instance?.BossSpawnScenario?.BossSpawnWaves;
        if (waves != null)
        {
            foreach (var wave in waves)
            {
                if (wave != null)
                {
                    Add(wave.TriggerName, wave.TriggerId, $"raid wave: {wave.BossName}");
                }
            }
        }

        var quests = world.MainPlayer?.Profile?.QuestsData;
        if (quests != null)
        {
            foreach (var quest in quests)
            {
                if (quest?.Status == EQuestStatus.Started)
                {
                    Add("byQuest", quest.Id, "started player quest (profile-specific)");
                }
            }
        }

        foreach (var trigger in _observed)
        {
            Add(trigger.Name, trigger.Id, "observed in raid");
        }

        List<(string Name, string Id)> keys = new(triggers.Keys);
        keys.Sort((first, second) =>
        {
            var byName = string.CompareOrdinal(first.Name, second.Name);
            return byName != 0 ? byName : string.CompareOrdinal(first.Id, second.Id);
        });
        List<object> entries = [];
        foreach (var key in keys)
        {
            entries.Add(new
            {
                triggerName = key.Name,
                triggerId = key.Id,
                sources = triggers[key]
            });
        }

        return entries;
    }

    private static IEnumerable<T> SceneObjects<T>() where T : Behaviour
    {
        foreach (var item in UnityEngine.Object.FindObjectsOfType<T>(true))
        {
            if (item != null && item.gameObject.scene.isLoaded)
            {
                yield return item;
            }
        }
    }
}
