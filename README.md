# Escape From Borderlands (EFB)

**Borderlands-inspired Legendary equipment for SPT.**

EFB adds Legendary versions of vanilla firearms, melee weapons, chest rigs, backpacks, grenades, headsets, headwear, eyewear and body armor, each with a signature ability and random bonuses.

## Download and install

**SPT 4.1.6 and 4.1.7 share the same downloads.** Both ZIP filenames use the 4.1.6 build version.

Choose the download that matches your installed SPT version.

| SPT version | EFB version | Full install | Upgrade | Release notes |
| --- | --- | --- | --- | --- |
| 4.0.13 | 0.60.2 | [Installation ZIP](https://github.com/tKwNw/EscapeFromBorderlands/releases/download/v0.60.2-spt-4.0.13/EscapeFromBorderlands_0.60.2_SPT-4.0.13.zip) | [Upgrade ZIP](https://github.com/tKwNw/EscapeFromBorderlands/releases/download/v0.60.2-spt-4.0.13/EscapeFromBorderlands_0.60.2_SPT-4.0.13_Upgrade.zip) | [What's changed](https://github.com/tKwNw/EscapeFromBorderlands/releases/tag/v0.60.2-spt-4.0.13) |
| 4.1.6 and 4.1.7 | 0.61.6 | [Installation ZIP](https://github.com/tKwNw/EscapeFromBorderlands/releases/download/v0.61.6-spt-4.1.6/EscapeFromBorderlands_0.61.6_SPT-4.1.6.zip) | [Upgrade ZIP](https://github.com/tKwNw/EscapeFromBorderlands/releases/download/v0.61.6-spt-4.1.6/EscapeFromBorderlands_0.61.6_SPT-4.1.6_Upgrade.zip) | [What's changed](https://github.com/tKwNw/EscapeFromBorderlands/releases/tag/v0.61.6-spt-4.1.6) |

Source branches: [SPT 4.0.13](https://github.com/tKwNw/EscapeFromBorderlands/tree/spt-4.0.13) · [SPT 4.1.6 and 4.1.7](https://github.com/tKwNw/EscapeFromBorderlands/tree/spt-4.1.6). Each includes its build instructions.

For a fresh installation, close the game, launcher and server, then extract the installation ZIP into your **SPT game root**. Use the compiled installation ZIP from [Releases](https://github.com/tKwNw/EscapeFromBorderlands/releases).

**Already using EFB?** Follow the [upgrade guide](UPGRADING.md) to update while keeping your settings. The same guide applies to every EFB release.

## Latest changes

**SPT 4.1.6 and 4.1.7 · EFB 0.61.6**

Potential Fika fixes, 4.1.7 compatibility

### Previous update

- Legendary flashes are easier to see and blind exposed bots for longer. Breach of Etiquette flashes the far side of the door as it opens. Gear flashes spare the wearer. Big Bang can still blind its owner.
- In Fika, reusable Legendary grenades now recover from a stuck throw animation. Extra projectiles, delayed explosions, repeated flashes and smoke trails sync across players.
- Legendary armor now uses the wearer's actual shield absorption. Temporary weapons wait for connected players to load them before the draw begins.
- Other Fika fixes cover hit and kill bonuses, melee effects, movement sounds and Visitor's Pass extraction timers.

**Fika setup** — Update the host, all players and any headless instance together. Install the server mod on the SPT server. Fika remains optional. These changes passed offline checks. Live co-op and headless raids still need verification.

## Legendary equipment

Legendary items have a fixed signature ability and 4 compatible random bonuses. Inspect an item to see its effects and rolls. Vanilla items remain available, and Legendary firearms use their normal compatible attachments.

Generated Legendary flea offers hide their 4 random bonuses as `????` until purchase. The signature ability stays visible.

Find Legendaries on configured bot factions, including Scavs, and among supported airdrop and container loot. Spawn chances are configurable by faction and equipment category. Flea market availability can also be enabled in the settings.

Legendary grenades are reusable: each copy has its own charges, bonuses and recharge timer. Empty copies stay in your inventory and are skipped by grenade quick select until a charge returns.

Legendary equipment counts as its vanilla base for objectives such as weapon kills and equipment requirements. Quest hand-ins, Gunsmith turn-ins and placement objectives exclude Legendary items to protect them from accidental loss.

| Category | Legendary designs | Item list |
| --- | ---: | --- |
| Firearms | 1,229 | [Browse](docs/weapons/README.md) |
| Melee weapons | 48 | [Browse](docs/melee/README.md) |
| Vests and chest rigs | 88 | [Browse](docs/vests/README.md) |
| Backpacks | 67 | [Browse](docs/backpacks/README.md) |
| Grenades | 37 | [Browse](docs/grenades/README.md) |
| Headsets and earpieces | 39 | [Browse](docs/headsets/README.md) |
| Headwear | 106 | [Browse](docs/headwear/README.md) |
| Eyewear | 27 | [Browse](docs/eyewear/README.md) |
| Body armor | 106 | [Browse](docs/body-armor/README.md) |
| **Total** | **1,747** | |

[Browse the complete item catalog](docs/README.md). Both supported SPT versions share this item catalog.

## Settings and compatibility

Use the [configuration guide](docs/configuration.md) to adjust Legendary spawn chances, flea availability, prices, Fence stock, grenade recharge times, draw-sound volume and the status display.

Both SPT versions include compatibility for **Acid's Progressive Bot System (APBS)**, **Use Items Anywhere** and **HollywoodFX**. Eligible custom factions can use EFB spawning through optional **MoreBotsAPI** metadata. These mods are optional and are not bundled with EFB. Both releases also support optional **Stat Rewards** integration with a separate Legendary reward chance.

## Help and credits

Report problems through [GitHub Issues](https://github.com/tKwNw/EscapeFromBorderlands/issues). Include your SPT version, EFB version, installed mods and steps to reproduce the issue.

EFB source code uses the [MIT license](LICENSE.txt). See [third-party notices](THIRD_PARTY_NOTICES.md) for the separately licensed audio. Escape From Borderlands is a community-made SPT mod and is not affiliated with Battlestate Games or Gearbox Software.
