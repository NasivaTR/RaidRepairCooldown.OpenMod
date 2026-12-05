using System;
using Cysharp.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenMod.API.Plugins;
using OpenMod.Core.Permissions;
using OpenMod.Unturned.Plugins;
using RaidRepairCooldown.OpenMod.Services;

[assembly: PluginMetadata("RaidRepairCooldown.OpenMod", DisplayName = "RaidRepairCooldown", Author = "Nasiva")]
[assembly: RegisterPermission("bypass", Description = "Allows repairing and salvaging objects while a repair cooldown is active.")]

namespace RaidRepairCooldown.OpenMod
{
    public class RaidRepairCooldownPlugin : OpenModUnturnedPlugin
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<RaidRepairCooldownPlugin> _logger;
        private readonly IRepairCooldownService _service;

        public RaidRepairCooldownPlugin(
            IConfiguration configuration,
            ILogger<RaidRepairCooldownPlugin> logger,
            IRepairCooldownService service,
            IServiceProvider serviceProvider) : base(serviceProvider)
        {
            _configuration = configuration;
            _logger = logger;
            _service = service;
        }

        protected override async UniTask OnLoadAsync()
        {
            await UniTask.SwitchToMainThread();
            _service.Attach();
            await _service.RefreshOnlineBypassCacheAsync();

            if (_configuration.GetValue("debugMode", false))
            {
                _logger.LogInformation("RaidRepairCooldown.OpenMod loaded.");
            }
        }

        protected override async UniTask OnUnloadAsync()
        {
            await UniTask.SwitchToMainThread();
            _service.Detach();

            if (_configuration.GetValue("debugMode", false))
            {
                _logger.LogInformation("RaidRepairCooldown.OpenMod unloaded.");
            }
        }
    }
}
