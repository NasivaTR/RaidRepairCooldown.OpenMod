using System;
using Cysharp.Threading.Tasks;
using Microsoft.Extensions.Localization;
using OpenMod.Core.Commands;
using OpenMod.Unturned.Commands;
using OpenMod.Unturned.Users;
using RaidRepairCooldown.OpenMod.Models;
using RaidRepairCooldown.OpenMod.Services;

namespace RaidRepairCooldown.OpenMod.Commands
{
    [Command("repaircd")]
    [CommandDescription("Shows the remaining repair cooldown on the structure, barricade, or vehicle you are looking at.")]
    [CommandSyntax("")]
    [CommandActor(typeof(UnturnedUser))]
    public class RepairCooldownCommand : UnturnedCommand
    {
        private readonly IRepairCooldownService _service;
        private readonly IStringLocalizer _localizer;

        public RepairCooldownCommand(
            IRepairCooldownService service,
            IStringLocalizer localizer,
            IServiceProvider serviceProvider) : base(serviceProvider)
        {
            _service = service;
            _localizer = localizer;
        }

        protected override async UniTask OnExecuteAsync()
        {
            var user = (UnturnedUser)Context.Actor;

            await UniTask.SwitchToMainThread();

            if (user.Player?.Player == null)
            {
                return;
            }

            if (!_service.TryResolveLookTarget(user.Player.Player, out CooldownTargetType targetType, out uint instanceId))
            {
                _service.SendChat(user.Player.SteamPlayer, _localizer["check_no_target"]);
                return;
            }

            string label = _service.GetTargetLabel(targetType);
            if (_service.GetDurationSeconds(targetType) <= 0f)
            {
                _service.SendChat(user.Player.SteamPlayer, _localizer["check_disabled", new { TargetType = label }]);
                return;
            }

            if (_service.TryGetRemainingSeconds(targetType, instanceId, out int remainingSeconds))
            {
                _service.SendChat(user.Player.SteamPlayer, _localizer["check_active", new { TargetType = label, RemainingSeconds = remainingSeconds }]);
            }
            else
            {
                _service.SendChat(user.Player.SteamPlayer, _localizer["check_ready", new { TargetType = label }]);
            }
        }
    }
}
