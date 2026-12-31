using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BotPlacementSystemClient.Spawning;
using BotPlacementSystemClient.Utils;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using HarmonyLib;
using UnityEngine;

namespace BotPlacementSystemNet;

public class HumanStartSync
{
    private static readonly Func<NetPeer, EFT.LocalPlayer> GetPlayer;
    private static readonly Func<NetPeer, string> GetProfileId;
    private readonly Dictionary<string, HumanRaidRegistration.Start> _starts = [];
    private readonly Dictionary<NetPeer, HumanStartPacket> _pendingStarts = [];
    private IFikaNetworkManager _manager;
    private bool _sent;
    private int _raidGeneration;
    private bool _checkingOpeningRoster;

    static HumanStartSync()
    {
        // Fika versions expose peer identity through Player, ProfileId, or both.
        foreach (var property in AccessTools.GetDeclaredProperties(typeof(NetPeer)))
        {
            if (property.Name == "Player")
            {
                GetPlayer = property.GetMethod?.CreateDelegate<Func<NetPeer, EFT.LocalPlayer>>();
            }
            else if (property.Name == "ProfileId")
            {
                GetProfileId = property.GetMethod?.CreateDelegate<Func<NetPeer, string>>();
            }
        }
    }

    public void Enable()
    {
        if (GetPlayer == null && GetProfileId == null)
        {
            throw new MissingMemberException("Fika NetPeer exposes neither Player nor ProfileId.");
        }

        FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(OnManagerCreated);
        FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerDestroyedEvent>(OnManagerDestroyed);
        FikaEventDispatcher.SubscribeEvent<GameWorldStartedEvent>(OnWorldStarted);
        FikaEventDispatcher.SubscribeEvent<FikaGameEndedEvent>(OnRaidEnded);
        FikaEventDispatcher.SubscribeEvent<PeerDisconnectedEvent>(OnDisconnected);
        HumanRaidRegistration.LocalRegistered += SendStart;
        HumanRaidRegistration.RemoteStart = GetRemoteStart;
    }

    private void OnManagerCreated(FikaNetworkManagerCreatedEvent evt)
    {
        _raidGeneration++;
        _starts.Clear();
        _pendingStarts.Clear();
        _sent = false;
        _checkingOpeningRoster = false;
        _manager = evt.Manager;
        HumanRaidRegistration.WaitingForOpeningRoster = _manager is FikaServer;
        if (_manager is FikaServer server)
        {
            server.RegisterPacket<HumanStartPacket, NetPeer>(ReceiveStart);
        }
    }

    private async Task WaitForOpeningRoster(FikaServer server)
    {
        var generation = _raidGeneration;

        var peers = new List<NetPeer>();
        server.NetServer.GetConnectedPeers(peers);
        await Task.Yield();

        var placedProfiles = new HashSet<string>();
        var readyProfiles = new HashSet<string>();
        var waiting = false;
        while (generation == _raidGeneration)
        {
            placedProfiles.Clear();
            foreach (var player in server.CoopHandler.HumanPlayers)
            {
                if (player == null || player.Profile?.Info == null || Utility.IsPlayerHeadless(player))
                {
                    continue;
                }

                var position = player.Position;
                if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z))
                {
                    continue;
                }

                if (player.IsYourPlayer)
                {
                    StartingPmcPositions.RecordHumanStart(player.ProfileId, position);
                }
                else if (!_starts.ContainsKey(player.ProfileId))
                {
                    _starts.Add(player.ProfileId, new HumanRaidRegistration.Start(position, player.SpawnPoint?.Id));
                }
                
                placedProfiles.Add(player.ProfileId);
            }

            var localReady = FikaBackendUtils.IsHeadless;
            readyProfiles.Clear();
            Utility.RefreshConnectedPlayers();
            foreach (var human in Utility.CachedConnectedPlayers)
            {
                if (!placedProfiles.Contains(human.ProfileId))
                {
                    continue;
                }

                readyProfiles.Add(human.ProfileId);
                if (human.IsYourPlayer)
                {
                    localReady = true;
                }
            }

            if (localReady && readyProfiles.Count > 0 && peers.TrueForAll(peer => peer.ConnectionState != ConnectionState.Connected || readyProfiles.Contains(GetPeerProfileId(peer))))
            {
                StartingPmcPositions.ResolveHumanStarts();
                HumanRaidRegistration.WaitingForOpeningRoster = false;
                BotPlacementSystemClient.Plugin.LogSource.LogInfo($"Opening human starts ready | Placed humans={readyProfiles.Count}");
                return;
            }

            if (!waiting)
            {
                BotPlacementSystemClient.Plugin.LogSource.LogInfo("ABPS spawns waiting for opening humans to be placed.");
                waiting = true;
            }
            
            await Task.Delay(100);
        }
    }

    private void SendStart(string profileId, HumanRaidRegistration.Start start)
    {
        if (_sent || _manager is not FikaClient client || client.ServerConnection == null)
        {
            return;
        }

        var packet = new HumanStartPacket
        {
            ProfileId = profileId,
            PointId = start.PointId ?? "",
            X = start.Position.x,
            Y = start.Position.y,
            Z = start.Position.z
        };
        client.SendData(ref packet, DeliveryMethod.ReliableOrdered);
        _sent = true;
    }

    private void OnWorldStarted(GameWorldStartedEvent evt)
    {
        if (_manager is FikaServer server)
        {
            if (!_checkingOpeningRoster && HumanRaidRegistration.WaitingForOpeningRoster)
            {
                _checkingOpeningRoster = true;
                WaitForOpeningRoster(server).HandleExceptions();
            }
            return;
        }

        var player = evt.GameWorld.MainPlayer;
        if (!_sent && _manager is FikaClient && player != null && player.IsYourPlayer && player.Profile?.Info != null && !Utility.IsPlayerHeadless(player))
        {
            SendStart(player.ProfileId, new HumanRaidRegistration.Start(player.Position, player.SpawnPoint?.Id));
        }
    }

    private void ReceiveStart(HumanStartPacket packet, NetPeer peer)
    {
        if (string.IsNullOrEmpty(packet.ProfileId) || !float.IsFinite(packet.X) || !float.IsFinite(packet.Y) || !float.IsFinite(packet.Z))
        {
            return;
        }

        var profileId = GetPeerProfileId(peer);
        if (string.IsNullOrEmpty(profileId))
        {
            _pendingStarts[peer] = packet;
            return;
        }

        StoreVerifiedStart(profileId, packet);
    }

    private static string GetPeerProfileId(NetPeer peer)
    {
        var player = GetPlayer?.Invoke(peer);
        if (player != null && player.Profile != null && !string.IsNullOrEmpty(player.ProfileId))
        {
            return player.ProfileId;
        }

        return GetProfileId?.Invoke(peer);
    }

    private HumanRaidRegistration.Start GetRemoteStart(string profileId)
    {
        foreach (var (peer, packet) in _pendingStarts)
        {
            var assignedProfileId = GetPeerProfileId(peer);
            if (!string.IsNullOrEmpty(assignedProfileId))
            {
                _pendingStarts.Remove(peer);
                StoreVerifiedStart(assignedProfileId, packet);
            }
        }

        return _starts.GetValueOrDefault(profileId);
    }

    private void StoreVerifiedStart(string profileId, HumanStartPacket packet)
    {
        if (profileId == packet.ProfileId)
        {
            var position = new Vector3(packet.X, packet.Y, packet.Z);
            _starts[profileId] = new HumanRaidRegistration.Start(position, packet.PointId);
        }
    }

    private void OnDisconnected(PeerDisconnectedEvent evt)
    {
        if (evt.NetworkManager != _manager)
        {
            return;
        }

        _pendingStarts.Remove(evt.Peer);
        var profileId = GetPeerProfileId(evt.Peer);
        if (profileId != null)
        {
            _starts.Remove(profileId);
        }
    }

    private void OnRaidEnded(FikaGameEndedEvent evt)
    {
        _raidGeneration++;
        Utility.StopWaitingForHumanPlayer();
        HumanRaidRegistration.WaitingForOpeningRoster = false;
        _starts.Clear();
        _pendingStarts.Clear();
        _sent = false;
    }

    private void OnManagerDestroyed(FikaNetworkManagerDestroyedEvent evt)
    {
        if (evt.Manager == _manager)
        {
            _raidGeneration++;
            Utility.StopWaitingForHumanPlayer();
            HumanRaidRegistration.WaitingForOpeningRoster = false;
            _manager = null;
            _starts.Clear();
            _pendingStarts.Clear();
            _sent = false;
        }
    }
}
