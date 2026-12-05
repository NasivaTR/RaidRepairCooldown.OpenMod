using System.Threading.Tasks;
using OpenMod.API.Ioc;
using RaidRepairCooldown.OpenMod.Models;
using SDG.Unturned;
using Steamworks;

namespace RaidRepairCooldown.OpenMod.Services
{
    [Service]
    public interface IRepairCooldownService
    {
        void Attach();
        void Detach();
        float GetDurationSeconds(CooldownTargetType targetType);
        void RecordDamage(
            CooldownTargetType targetType,
            uint instanceId,
            CSteamID instigatorSteamId,
            EDamageOrigin origin,
            ulong ownerId,
            ulong groupId);
        bool TryGetRemainingSeconds(CooldownTargetType targetType, uint instanceId, out int remainingSeconds);
        void RemoveCooldown(CooldownTargetType targetType, uint instanceId);
        void RemovePlayerState(ulong steamId);
        Task RefreshBypassCacheAsync(ulong steamId);
        Task RefreshOnlineBypassCacheAsync();
        bool TryResolveLookTarget(Player player, out CooldownTargetType targetType, out uint instanceId);
        string GetTargetLabel(CooldownTargetType targetType);
        void SendChat(SteamPlayer target, string message);
    }
}
