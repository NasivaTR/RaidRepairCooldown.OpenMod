# 🔧 RaidRepairCooldown.OpenMod

**Stop instant repairs during raids: damaged structures, barricades and vehicles stay locked for a while.**

![OpenMod](https://img.shields.io/badge/OpenMod-3.8%2B-7c3aed?style=for-the-badge) [![NuGet](https://img.shields.io/nuget/v/RaidRepairCooldown.OpenMod?style=for-the-badge&color=16a34a)](https://www.nuget.org/packages/RaidRepairCooldown.OpenMod) [![License](https://img.shields.io/badge/License-MIT-64748b?style=for-the-badge)](https://github.com/NasivaTR/RaidRepairCooldown.OpenMod/blob/main/LICENSE)

[**⬇️ Download**](https://github.com/NasivaTR/RaidRepairCooldown.OpenMod/releases/latest) · [RocketMod version](https://github.com/NasivaTR/RaidRepairCooldown)

## ✨ Features

- Separate cooldowns for structures, barricades and vehicles.
- Optionally blocks salvaging during the cooldown.
- Ignores owner, group, zombie and environmental damage by default.
- `/repaircd` shows the time left on whatever you look at.

## ⚡ Setup

```text
openmod install RaidRepairCooldown.OpenMod
openmod reload
```

Settings are created in `OpenMod/plugins/RaidRepairCooldown.OpenMod/`. Manual install: put the DLL files from [Releases](https://github.com/NasivaTR/RaidRepairCooldown.OpenMod/releases/latest) into `OpenMod/plugins/`.

## 🎮 Commands

| Command | Permission | What it does |
| --- | --- | --- |
| `/repaircd` | `RaidRepairCooldown.OpenMod:commands.repaircd` | Shows the remaining cooldown (15 m). |
| *(permission)* | `RaidRepairCooldown.OpenMod:bypass` | Repairs and salvages during a cooldown. |

Permission example:

```yaml
# Players
- RaidRepairCooldown.OpenMod:commands.repaircd
```

## ⚙️ Configuration

`config.yaml`

```yaml
# Print startup and diagnostic logs
debugMode: false
# 0 = off
structureSeconds: 30
# 0 = off
barricadeSeconds: 30
# 0 = off
vehicleSeconds: 30
# Also block salvaging
blockSalvage: false
# Ignore zombies, decay and environment
countPlayerDamageOnly: true
# Ignore owner and group hits
ignoreOwnerDamage: true
# Seconds between warnings
messageCooldownSeconds: 1.5
# Empty = Steam avatar
chatIcon: "https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/72x72/1f6e1.png"
```

## 💬 Translations

`translations.yaml`

```yaml
repair_blocked: "<color=#ef4444>[RaidRepairCooldown]</color> This <color=#fbbf24>{TargetType}</color> took damage recently. Wait <color=#ffffff>{RemainingSeconds}s</color> before repairing."
salvage_blocked: "<color=#ef4444>[RaidRepairCooldown]</color> This <color=#fbbf24>{TargetType}</color> took damage recently. Wait <color=#ffffff>{RemainingSeconds}s</color> before salvaging."
check_active: "<color=#f59e0b>[RaidRepairCooldown]</color> <color=#fbbf24>{TargetType}</color> repair cooldown: <color=#ffffff>{RemainingSeconds}s</color> remaining."
check_ready: "<color=#22c55e>[RaidRepairCooldown]</color> This <color=#fbbf24>{TargetType}</color> has no active repair cooldown."
check_disabled: "<color=#94a3b8>[RaidRepairCooldown]</color> Repair cooldown is disabled for <color=#fbbf24>{TargetType}</color>."
check_no_target: "<color=#94a3b8>[RaidRepairCooldown]</color> Look at a structure, barricade, or vehicle within 15m to check its cooldown."
target_structure: "structure"
target_barricade: "barricade"
target_vehicle: "vehicle"
```

## 📌 Good to Know

- A hit cancelled by another plugin *after* this one has seen it may still start a cooldown.

## 🤝 Support & Contact

Discord: `nasiva` · [Report an issue](https://github.com/NasivaTR/RaidRepairCooldown.OpenMod/issues)

MIT licensed, provided "as is" without warranty. Default chat icons are [Twemoji](https://github.com/twitter/twemoji) graphics, CC-BY 4.0.
