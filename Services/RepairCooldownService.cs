using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using OpenMod.API.Ioc;
using OpenMod.API.Permissions;
using OpenMod.Core.Helpers;
using OpenMod.Unturned.Users;
using RaidRepairCooldown.OpenMod.Models;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace RaidRepairCooldown.OpenMod.Services
{
    [ServiceImplementation(Lifetime = ServiceLifetime.Singleton)]
    public sealed class RepairCooldownService : IRepairCooldownService, IDisposable
    {
        public const string PluginBypassPermission = "RaidRepairCooldown.OpenMod:bypass";
        public const string SharedBypassPermission = "repaircooldown.bypass";

        private static readonly int InspectMask =
            RayMasks.BARRICADE_INTERACT | RayMasks.STRUCTURE_INTERACT | RayMasks.VEHICLE | RayMasks.TIRE;

        private sealed class CachedSettings
        {
            public bool DebugMode { get; set; } = false;
            public float StructureSeconds { get; set; } = 30f;
            public float BarricadeSeconds { get; set; } = 30f;
            public float VehicleSeconds { get; set; } = 30f;
            public bool BlockSalvage { get; set; }
            public bool CountPlayerDamageOnly { get; set; } = true;
            public bool IgnoreOwnerDamage { get; set; } = true;
            public float MessageCooldownSeconds { get; set; } = 1.5f;
            public string ChatIcon { get; set; } = "https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/72x72/1f6e1.png";
        }

        private readonly IConfiguration _configuration;
        private readonly IStringLocalizer _localizer;
        private readonly ILogger<RepairCooldownService> _logger;
        private readonly IPermissionChecker _permissionChecker;
        private readonly IUnturnedUserDirectory _userDirectory;

        private readonly Dictionary<CooldownKey, float> _cooldowns = new Dictionary<CooldownKey, float>();
        private readonly Dictionary<ulong, float> _lastMessageAt = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, bool> _bypassCache = new Dictionary<ulong, bool>();
        private readonly List<CooldownKey> _expiredKeysScratch = new List<CooldownKey>();
        private readonly List<ulong> _expiredPlayersScratch = new List<ulong>();

        private readonly IDisposable _configReloadSubscription;
        private CachedSettings _settings;
        private CancellationTokenSource? _pruneCts;
        private bool _attached;

        public RepairCooldownService(
            IConfiguration configuration,
            IStringLocalizer localizer,
            ILogger<RepairCooldownService> logger,
            IPermissionChecker permissionChecker,
            IUnturnedUserDirectory userDirectory)
        {
            _configuration = configuration;
            _localizer = localizer;
            _logger = logger;
            _permissionChecker = permissionChecker;
            _userDirectory = userDirectory;

            _settings = LoadSettings();
            _configReloadSubscription = ChangeToken.OnChange(_configuration.GetReloadToken, () => _settings = LoadSettings());
        }

        public void Attach()
        {
            if (_attached)
            {
                return;
            }

            BarricadeManager.OnRepairRequested += OnBarricadeRepairRequested;
            StructureManager.OnRepairRequested += OnStructureRepairRequested;
            VehicleManager.onRepairVehicleRequested += OnVehicleRepairRequested;

            BarricadeDrop.OnSalvageRequested_Global += OnBarricadeSalvageRequested;
            StructureDrop.OnSalvageRequested_Global += OnStructureSalvageRequested;

            VehicleManager.OnPreDestroyVehicle += OnPreDestroyVehicle;

            _pruneCts = new CancellationTokenSource();
            PruneExpiredLoopAsync(_pruneCts.Token).Forget();
            _attached = true;
        }

        public void Detach()
        {
            if (_attached)
            {
                BarricadeManager.OnRepairRequested -= OnBarricadeRepairRequested;
                StructureManager.OnRepairRequested -= OnStructureRepairRequested;
                VehicleManager.onRepairVehicleRequested -= OnVehicleRepairRequested;

                BarricadeDrop.OnSalvageRequested_Global -= OnBarricadeSalvageRequested;
                StructureDrop.OnSalvageRequested_Global -= OnStructureSalvageRequested;

                VehicleManager.OnPreDestroyVehicle -= OnPreDestroyVehicle;
                _attached = false;
            }

            if (_pruneCts != null)
            {
                _pruneCts.Cancel();
                _pruneCts.Dispose();
                _pruneCts = null;
            }

            _cooldowns.Clear();
            _lastMessageAt.Clear();
            _bypassCache.Clear();
            _expiredKeysScratch.Clear();
            _expiredPlayersScratch.Clear();
        }

        public void Dispose()
        {
            Detach();
            _configReloadSubscription.Dispose();
        }

        public float GetDurationSeconds(CooldownTargetType targetType)
        {
            CachedSettings cfg = _settings;
            return targetType switch
            {
                CooldownTargetType.Structure => cfg.StructureSeconds,
                CooldownTargetType.Barricade => cfg.BarricadeSeconds,
                CooldownTargetType.Vehicle => cfg.VehicleSeconds,
                _ => 0f
            };
        }

        public void RecordDamage(
            CooldownTargetType targetType,
            uint instanceId,
            CSteamID instigatorSteamId,
            EDamageOrigin origin,
            ulong ownerId,
            ulong groupId)
        {
            if (instanceId == 0)
            {
                return;
            }

            float duration = GetDurationSeconds(targetType);
            if (duration <= 0f)
            {
                return;
            }

            CachedSettings cfg = _settings;
            ulong instigatorId = instigatorSteamId.m_SteamID;

            if (cfg.CountPlayerDamageOnly)
            {
                if (IsNonPlayerOrigin(origin) || !IsValidIndividualSteamId(instigatorSteamId))
                {
                    return;
                }
            }

            if (cfg.IgnoreOwnerDamage && instigatorId != 0 && IsOwnerOrGroupMember(instigatorSteamId, ownerId, groupId))
            {
                return;
            }

            _cooldowns[new CooldownKey(targetType, instanceId)] = Time.realtimeSinceStartup + duration;
        }

        public bool TryGetRemainingSeconds(CooldownTargetType targetType, uint instanceId, out int remainingSeconds)
        {
            remainingSeconds = 0;
            if (instanceId == 0)
            {
                return false;
            }

            var key = new CooldownKey(targetType, instanceId);
            if (!_cooldowns.TryGetValue(key, out float expiresAt))
            {
                return false;
            }

            float remaining = expiresAt - Time.realtimeSinceStartup;
            if (remaining <= 0f)
            {
                _cooldowns.Remove(key);
                return false;
            }

            remainingSeconds = Mathf.CeilToInt(remaining);
            return true;
        }

        public void RemoveCooldown(CooldownTargetType targetType, uint instanceId)
        {
            if (instanceId != 0)
            {
                _cooldowns.Remove(new CooldownKey(targetType, instanceId));
            }
        }

        public void RemovePlayerState(ulong steamId)
        {
            _lastMessageAt.Remove(steamId);
            _bypassCache.Remove(steamId);
        }

        public async Task RefreshBypassCacheAsync(ulong steamId)
        {
            UnturnedUser? user = _userDirectory.FindUser(new CSteamID(steamId));
            if (user == null)
            {
                await UniTask.SwitchToMainThread();
                _bypassCache.Remove(steamId);
                return;
            }

            bool hasBypass =
                await _permissionChecker.CheckPermissionAsync(user, PluginBypassPermission) == PermissionGrantResult.Grant ||
                await _permissionChecker.CheckPermissionAsync(user, SharedBypassPermission) == PermissionGrantResult.Grant;

            await UniTask.SwitchToMainThread();
            if (_attached && _userDirectory.FindUser(new CSteamID(steamId)) != null)
            {
                _bypassCache[steamId] = hasBypass;
            }
            else
            {
                _bypassCache.Remove(steamId);
            }
        }

        public async Task RefreshOnlineBypassCacheAsync()
        {
            var onlineIds = new List<ulong>();
            foreach (UnturnedUser user in _userDirectory.GetOnlineUsers())
            {
                onlineIds.Add(user.SteamId.m_SteamID);
            }

            foreach (ulong steamId in onlineIds)
            {
                if (!_attached)
                {
                    break;
                }

                await RefreshBypassCacheAsync(steamId);
            }
        }

        public bool TryResolveLookTarget(Player player, out CooldownTargetType targetType, out uint instanceId)
        {
            targetType = CooldownTargetType.Barricade;
            instanceId = 0;

            if (player == null || player.look == null || player.look.aim == null)
            {
                return false;
            }

            Ray ray = new Ray(player.look.aim.position, player.look.aim.forward);
            RaycastInfo hit = DamageTool.raycast(ray, 15f, InspectMask, player);

            if (hit.transform != null)
            {
                Transform barricadeRoot = DamageTool.getBarricadeRootTransform(hit.transform);
                BarricadeDrop? barricade = BarricadeManager.FindBarricadeByRootTransform(barricadeRoot != null ? barricadeRoot : hit.transform);
                if (barricade != null)
                {
                    targetType = CooldownTargetType.Barricade;
                    instanceId = barricade.instanceID;
                    return instanceId != 0;
                }

                Transform structureRoot = DamageTool.getStructureRootTransform(hit.transform);
                StructureDrop? structure = StructureManager.FindStructureByRootTransform(structureRoot != null ? structureRoot : hit.transform);
                if (structure != null)
                {
                    targetType = CooldownTargetType.Structure;
                    instanceId = structure.instanceID;
                    return instanceId != 0;
                }
            }

            InteractableVehicle? vehicle = hit.vehicle ?? (hit.transform != null ? hit.transform.GetComponentInParent<InteractableVehicle>() : null);
            if (vehicle != null && !vehicle.isDead)
            {
                targetType = CooldownTargetType.Vehicle;
                instanceId = vehicle.instanceID;
                return instanceId != 0;
            }

            return false;
        }

        public string GetTargetLabel(CooldownTargetType targetType)
        {
            return targetType switch
            {
                CooldownTargetType.Structure => _localizer["target_structure"],
                CooldownTargetType.Barricade => _localizer["target_barricade"],
                CooldownTargetType.Vehicle => _localizer["target_vehicle"],
                _ => targetType.ToString().ToLowerInvariant()
            };
        }

        public void SendChat(SteamPlayer target, string message)
        {
            if (target == null || string.IsNullOrEmpty(message))
            {
                return;
            }

            string icon = _settings.ChatIcon.Trim();
            bool hasCustomIcon = !string.IsNullOrEmpty(icon);
            ChatManager.serverSendMessage(
                message,
                Color.white,
                hasCustomIcon ? null : target,
                target,
                EChatMode.SAY,
                hasCustomIcon ? icon : null,
                useRichTextFormatting: true);
        }

        private void OnBarricadeRepairRequested(
            CSteamID instigatorSteamId,
            Transform barricadeTransform,
            ref float pendingTotalHealing,
            ref bool shouldAllow)
        {
            if (!shouldAllow || pendingTotalHealing <= 0f || barricadeTransform == null)
            {
                return;
            }

            Transform root = DamageTool.getBarricadeRootTransform(barricadeTransform);
            BarricadeDrop? drop = BarricadeManager.FindBarricadeByRootTransform(root != null ? root : barricadeTransform);
            if (drop == null)
            {
                return;
            }

            if (ShouldBlockAction(CooldownTargetType.Barricade, drop.instanceID, instigatorSteamId, isSalvage: false))
            {
                shouldAllow = false;
            }
        }

        private void OnStructureRepairRequested(
            CSteamID instigatorSteamId,
            Transform structureTransform,
            ref float pendingTotalHealing,
            ref bool shouldAllow)
        {
            if (!shouldAllow || pendingTotalHealing <= 0f || structureTransform == null)
            {
                return;
            }

            Transform root = DamageTool.getStructureRootTransform(structureTransform);
            StructureDrop? drop = StructureManager.FindStructureByRootTransform(root != null ? root : structureTransform);
            if (drop == null)
            {
                return;
            }

            if (ShouldBlockAction(CooldownTargetType.Structure, drop.instanceID, instigatorSteamId, isSalvage: false))
            {
                shouldAllow = false;
            }
        }

        private void OnVehicleRepairRequested(
            CSteamID instigatorSteamId,
            InteractableVehicle vehicle,
            ref ushort pendingTotalHealing,
            ref bool shouldAllow)
        {
            if (!shouldAllow || pendingTotalHealing == 0 || vehicle == null)
            {
                return;
            }

            if (ShouldBlockAction(CooldownTargetType.Vehicle, vehicle.instanceID, instigatorSteamId, isSalvage: false))
            {
                shouldAllow = false;
            }
        }

        private void OnBarricadeSalvageRequested(BarricadeDrop barricade, SteamPlayer instigatorClient, ref bool shouldAllow)
        {
            if (!shouldAllow || !_settings.BlockSalvage || barricade == null || instigatorClient == null)
            {
                return;
            }

            if (ShouldBlockAction(CooldownTargetType.Barricade, barricade.instanceID, instigatorClient.playerID.steamID, isSalvage: true))
            {
                shouldAllow = false;
            }
        }

        private void OnStructureSalvageRequested(StructureDrop structure, SteamPlayer instigatorClient, ref bool shouldAllow)
        {
            if (!shouldAllow || !_settings.BlockSalvage || structure == null || instigatorClient == null)
            {
                return;
            }

            if (ShouldBlockAction(CooldownTargetType.Structure, structure.instanceID, instigatorClient.playerID.steamID, isSalvage: true))
            {
                shouldAllow = false;
            }
        }

        private void OnPreDestroyVehicle(InteractableVehicle vehicle)
        {
            if (vehicle != null)
            {
                RemoveCooldown(CooldownTargetType.Vehicle, vehicle.instanceID);
            }
        }

        private bool ShouldBlockAction(
            CooldownTargetType targetType,
            uint instanceId,
            CSteamID actorSteamId,
            bool isSalvage)
        {
            if (instanceId == 0 || actorSteamId == CSteamID.Nil || actorSteamId.m_SteamID == 0)
            {
                return false;
            }

            if (GetDurationSeconds(targetType) <= 0f)
            {
                return false;
            }

            if (!TryGetRemainingSeconds(targetType, instanceId, out int remainingSeconds))
            {
                return false;
            }

            SteamPlayer? client = PlayerTool.getSteamPlayer(actorSteamId);
            if (client != null && HasBypassPermissionSync(client))
            {
                return false;
            }

            if (client != null)
            {
                SendThrottledCooldownMessage(client, targetType, remainingSeconds, isSalvage ? "salvage_blocked" : "repair_blocked");
            }

            return true;
        }

        private bool HasBypassPermissionSync(SteamPlayer client)
        {
            if (client.isAdmin)
            {
                return true;
            }

            ulong steamId = client.playerID.steamID.m_SteamID;
            UnturnedUser? user = _userDirectory.FindUser(client.playerID.steamID);
            if (user != null)
            {
                Task<PermissionGrantResult> primaryTask = _permissionChecker.CheckPermissionAsync(user, PluginBypassPermission);
                Task<PermissionGrantResult> sharedTask = _permissionChecker.CheckPermissionAsync(user, SharedBypassPermission);
                if (primaryTask.IsCompletedSuccessfully && sharedTask.IsCompletedSuccessfully)
                {
                    bool allowed = primaryTask.Result == PermissionGrantResult.Grant || sharedTask.Result == PermissionGrantResult.Grant;
                    _bypassCache[steamId] = allowed;
                    return allowed;
                }

                ObserveFault(primaryTask);
                ObserveFault(sharedTask);
            }

            return _bypassCache.TryGetValue(steamId, out bool cached) && cached;
        }

        private static void ObserveFault(Task task)
        {
            if (!task.IsCompleted)
            {
                _ = task.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            }
        }

        private void SendThrottledCooldownMessage(SteamPlayer client, CooldownTargetType targetType, int remainingSeconds, string translationKey)
        {
            float now = Time.realtimeSinceStartup;
            ulong steamId = client.playerID.steamID.m_SteamID;
            float throttle = Math.Max(0f, _settings.MessageCooldownSeconds);

            if (throttle > 0f && _lastMessageAt.TryGetValue(steamId, out float lastSent) && now - lastSent < throttle)
            {
                return;
            }

            _lastMessageAt[steamId] = now;
            string label = GetTargetLabel(targetType);
            SendChat(client, _localizer[translationKey, new { TargetType = label, RemainingSeconds = remainingSeconds }]);
        }

        private async UniTaskVoid PruneExpiredLoopAsync(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(30), cancellationToken: token);
                    await UniTask.SwitchToMainThread(token);
                    PruneExpired();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (_settings.DebugMode)
                {
                    _logger.LogError(ex, "Error while pruning expired repair cooldowns.");
                }
            }
        }

        private void PruneExpired()
        {
            float now = Time.realtimeSinceStartup;

            _expiredKeysScratch.Clear();
            foreach (var pair in _cooldowns)
            {
                if (pair.Value <= now)
                {
                    _expiredKeysScratch.Add(pair.Key);
                }
            }
            for (int i = 0; i < _expiredKeysScratch.Count; i++)
            {
                _cooldowns.Remove(_expiredKeysScratch[i]);
            }
            _expiredKeysScratch.Clear();

            float messageTtl = Math.Max(10f, _settings.MessageCooldownSeconds * 2f);
            _expiredPlayersScratch.Clear();
            foreach (var pair in _lastMessageAt)
            {
                if (now - pair.Value >= messageTtl)
                {
                    _expiredPlayersScratch.Add(pair.Key);
                }
            }
            for (int i = 0; i < _expiredPlayersScratch.Count; i++)
            {
                _lastMessageAt.Remove(_expiredPlayersScratch[i]);
            }
            _expiredPlayersScratch.Clear();
        }

        private CachedSettings LoadSettings()
        {
            return new CachedSettings
            {
                DebugMode = _configuration.GetValue("debugMode", false),
                StructureSeconds = _configuration.GetValue("structureSeconds", 30f),
                BarricadeSeconds = _configuration.GetValue("barricadeSeconds", 30f),
                VehicleSeconds = _configuration.GetValue("vehicleSeconds", 30f),
                BlockSalvage = _configuration.GetValue("blockSalvage", false),
                CountPlayerDamageOnly = _configuration.GetValue("countPlayerDamageOnly", true),
                IgnoreOwnerDamage = _configuration.GetValue("ignoreOwnerDamage", true),
                MessageCooldownSeconds = _configuration.GetValue("messageCooldownSeconds", 1.5f),
                ChatIcon = _configuration.GetValue<string>("chatIcon") ?? string.Empty
            };
        }

        private static bool IsOwnerOrGroupMember(CSteamID instigatorSteamId, ulong ownerId, ulong groupId)
        {
            ulong instigatorId = instigatorSteamId.m_SteamID;
            if (ownerId != 0 && instigatorId == ownerId)
            {
                return true;
            }

            if (groupId == 0)
            {
                return false;
            }

            SteamPlayer? client = PlayerTool.getSteamPlayer(instigatorSteamId);
            return client != null &&
                client.player != null &&
                client.player.quests != null &&
                client.player.quests.groupID.m_SteamID == groupId;
        }

        private static bool IsValidIndividualSteamId(CSteamID steamId)
        {
            return steamId != CSteamID.Nil &&
                steamId.m_SteamID != 0 &&
                steamId.GetEAccountType() == EAccountType.k_EAccountTypeIndividual;
        }

        private static bool IsNonPlayerOrigin(EDamageOrigin origin)
        {
            switch (origin)
            {
                case EDamageOrigin.Mega_Zombie_Boulder:
                case EDamageOrigin.Horde_Beacon_Self_Destruct:
                case EDamageOrigin.Trap_Wear_And_Tear:
                case EDamageOrigin.Carepackage_Timeout:
                case EDamageOrigin.Plant_Harvested:
                case EDamageOrigin.Zombie_Swipe:
                case EDamageOrigin.Radioactive_Zombie_Explosion:
                case EDamageOrigin.Flamable_Zombie_Explosion:
                case EDamageOrigin.Zombie_Electric_Shock:
                case EDamageOrigin.Zombie_Stomp:
                case EDamageOrigin.Zombie_Fire_Breath:
                case EDamageOrigin.Animal_Attack:
                case EDamageOrigin.Kill_Volume:
                case EDamageOrigin.Vehicle_Collision_Self_Damage:
                case EDamageOrigin.Lightning:
                case EDamageOrigin.VehicleDecay:
                case EDamageOrigin.ExplosionSpawnerComponent:
                    return true;
                default:
                    return false;
            }
        }
    }
}
