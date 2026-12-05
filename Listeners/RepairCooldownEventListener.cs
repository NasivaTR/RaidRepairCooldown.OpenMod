using System.Threading.Tasks;
using OpenMod.API.Eventing;
using OpenMod.Core.Eventing;
using OpenMod.Core.Permissions.Events;
using OpenMod.Unturned.Building.Events;
using OpenMod.Unturned.Users;
using OpenMod.Unturned.Users.Events;
using OpenMod.Unturned.Vehicles.Events;
using RaidRepairCooldown.OpenMod.Models;
using RaidRepairCooldown.OpenMod.Services;
using SDG.Unturned;
using Steamworks;

namespace RaidRepairCooldown.OpenMod.Listeners
{
    public sealed class RepairCooldownEventListener :
        IEventListener<UnturnedBarricadeDamagingEvent>,
        IEventListener<UnturnedStructureDamagingEvent>,
        IEventListener<UnturnedVehicleDamagingEvent>,
        IEventListener<UnturnedBarricadeDestroyedEvent>,
        IEventListener<UnturnedStructureDestroyedEvent>,
        IEventListener<UnturnedUserConnectedEvent>,
        IEventListener<UnturnedUserDisconnectedEvent>,
        IEventListener<PermissionActorRoleAddedEvent>,
        IEventListener<PermissionActorRoleRemovedEvent>
    {
        private readonly IRepairCooldownService _service;

        public RepairCooldownEventListener(IRepairCooldownService service)
        {
            _service = service;
        }

        [EventListener(Priority = EventListenerPriority.Monitor)]
        public Task HandleEventAsync(object? sender, UnturnedBarricadeDamagingEvent @event)
        {
            BarricadeDrop drop = @event.Buildable.BarricadeDrop;
            if (drop == null)
            {
                return Task.CompletedTask;
            }

            if (@event.IsCancelled || @event.DamageAmount == 0)
            {
                return Task.CompletedTask;
            }

            BarricadeData data = @event.Buildable.BarricadeData;
            if (data == null || data.barricade == null || data.barricade.isDead)
            {
                _service.RemoveCooldown(CooldownTargetType.Barricade, drop.instanceID);
                return Task.CompletedTask;
            }

#pragma warning disable CS0618
            CSteamID instigatorId = @event.Instigator?.SteamId ?? @event.InstigatorId;
#pragma warning restore CS0618
            _service.RecordDamage(
                CooldownTargetType.Barricade,
                drop.instanceID,
                instigatorId,
                @event.DamageOrigin,
                data.owner,
                data.group);

            return Task.CompletedTask;
        }

        [EventListener(Priority = EventListenerPriority.Monitor)]
        public Task HandleEventAsync(object? sender, UnturnedStructureDamagingEvent @event)
        {
            StructureDrop drop = @event.Buildable.StructureDrop;
            if (drop == null)
            {
                return Task.CompletedTask;
            }

            if (@event.IsCancelled || @event.DamageAmount == 0)
            {
                return Task.CompletedTask;
            }

            StructureData data = @event.Buildable.StructureData;
            if (data == null || data.structure == null || data.structure.isDead)
            {
                _service.RemoveCooldown(CooldownTargetType.Structure, drop.instanceID);
                return Task.CompletedTask;
            }

#pragma warning disable CS0618
            CSteamID instigatorId = @event.Instigator?.SteamId ?? @event.InstigatorId;
#pragma warning restore CS0618
            _service.RecordDamage(
                CooldownTargetType.Structure,
                drop.instanceID,
                instigatorId,
                @event.DamageOrigin,
                data.owner,
                data.group);

            return Task.CompletedTask;
        }

        [EventListener(Priority = EventListenerPriority.Monitor)]
        public Task HandleEventAsync(object? sender, UnturnedVehicleDamagingEvent @event)
        {
            InteractableVehicle vehicle = @event.Vehicle.Vehicle;
            if (vehicle == null || @event.IsCancelled || @event.PendingTotalDamage == 0 || vehicle.isDead)
            {
                return Task.CompletedTask;
            }

            CSteamID instigator = @event.Instigator ?? CSteamID.Nil;
            _service.RecordDamage(
                CooldownTargetType.Vehicle,
                vehicle.instanceID,
                instigator,
                @event.DamageOrigin,
                vehicle.lockedOwner.m_SteamID,
                vehicle.lockedGroup.m_SteamID);

            return Task.CompletedTask;
        }

        public Task HandleEventAsync(object? sender, UnturnedBarricadeDestroyedEvent @event)
        {
            if (@event.Buildable?.BarricadeDrop != null)
            {
                _service.RemoveCooldown(CooldownTargetType.Barricade, @event.Buildable.BarricadeDrop.instanceID);
            }

            return Task.CompletedTask;
        }

        public Task HandleEventAsync(object? sender, UnturnedStructureDestroyedEvent @event)
        {
            if (@event.Buildable?.StructureDrop != null)
            {
                _service.RemoveCooldown(CooldownTargetType.Structure, @event.Buildable.StructureDrop.instanceID);
            }

            return Task.CompletedTask;
        }

        public Task HandleEventAsync(object? sender, UnturnedUserConnectedEvent @event)
        {
            return _service.RefreshBypassCacheAsync(@event.User.SteamId.m_SteamID);
        }

        public Task HandleEventAsync(object? sender, UnturnedUserDisconnectedEvent @event)
        {
            _service.RemovePlayerState(@event.User.SteamId.m_SteamID);
            return Task.CompletedTask;
        }

        public Task HandleEventAsync(object? sender, PermissionActorRoleAddedEvent @event)
        {
            return @event.Actor is UnturnedUser user
                ? _service.RefreshBypassCacheAsync(user.SteamId.m_SteamID)
                : Task.CompletedTask;
        }

        public Task HandleEventAsync(object? sender, PermissionActorRoleRemovedEvent @event)
        {
            return @event.Actor is UnturnedUser user
                ? _service.RefreshBypassCacheAsync(user.SteamId.m_SteamID)
                : Task.CompletedTask;
        }
    }
}
