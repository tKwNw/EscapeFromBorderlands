# Legendary body armor

SPT 4.0.13 / 4.1.6 and 4.1.7 · EFB 0.60.2 / 0.61.4 · 106 selected designs across 39 base armors.

Each item rolls four distinct compatible bonuses. The 11 removed proposals are excluded. Body armor uses the ArmorVest slot; ordinary replacement plates remain compatible.

Press **Ctrl+F** to activate a manual signature. Rebind it in F12 → Body armor → Ability key; descriptions update with the binding. The status display has a separate Body armor setting.

36 signatures require player actions or capabilities and remain inactive on bots. Their shields, timers, input handling and firearm refreshes are not registered for bots. Other signatures retain supported combat behavior; stamina, camera and player-audio work is omitted on bots.

Combined EFB recoil reductions stop at **99%**. An effect explicitly designated as no recoil can opt out; numeric −100% alone cannot. Movement silence is unaffected by this cap.

Body-armor spawn chances use the `bodyArmor` category. Existing configs without it inherit their `chestRigs` value, preserving the existing armor-vest chance. No config replacement is required.

## Bonus pool

| Bonus | Roll |
| --- | --- |
| Hard Wearing | 10–30% less impact durability loss |
| Trauma Padding | 15–25% less blunt damage from stopped bullets |
| Flexible Fit | Removes this armor's movement penalty |
| Articulated Harness | Removes this armor's ergonomics penalty |
| Free Rotation | Removes this armor's turning penalty |
| Shock Absorbers | 20–40% less hit-induced leg stamina loss |
| Firm Grip | 20–40% less hit-induced arm stamina loss |
| Steady Under Fire | 10–20% less incoming-hit camera kick |
| Blood Clot | 30% less ongoing light and heavy bleed damage |
| Soft Landing | 15–30% less ordinary fall damage |

Juggernaut Armor excludes Flexible Fit, Articulated Harness and Free Rotation. Already absent penalties cannot roll a redundant removal bonus. Uber Charge and Ragnorok Calls exclude all three penalty-removal bonuses. Change of Heart excludes Blood Clot because reducing its reversed bleed ticks would reduce healing.

## Designs

Torso protection/healing includes the thorax and stomach; effects explicitly naming the thorax use only the thorax. Healing does not restore blacked parts. Quiet-time preparation and regeneration require the armor to remain equipped. Item reserves, broken-section history and raid stacks survive re-equipping that item; raid state resets on leaving the raid.

### 5.11 Tactical Hexgrid plate carrier

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Honeycomb Heart | Build one shield cell every 12 seconds without enemy damage, up to three. An armor-intercepted bullet spends one cell to halve its final HP damage. One cell per projectile. Any enemy damage restarts recovery. No protection for uncovered hits. | Supported combat/passive parts |
| Hex Battery | A 75 HP shield absorbs incoming enemy bullet, melee and explosion damage. After 15 seconds without enemy damage, it regenerates 5 shield HP per second. Overflow continues through normal armor. Bleeds, hazards and falls bypass the shield. | Supported combat/passive parts |
| Six Is Too Much | Negate every sixth enemy projectile's damage to the wearer. Every sixth projectile deals no HP damage. Shotgun pellets from one cartridge count once. | Supported combat/passive parts |

### 6B13 assault armor (EMR)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Dead Sector | Take 45% less direct enemy damage from the front, but 20% more from behind. Side hits are unchanged. | Supported combat/passive parts |
| Checksum | Record torso HP after 20 seconds without enemy damage. After the next armor hit, heal 40% of the resulting torso HP loss over 6 seconds, capped at 25 HP. Only damage from that one hit is refundable. Cannot restore blacked parts, exceed recorded HP or undo death. Cooldown: 60 seconds. | Supported combat/passive parts |
| Restore Point | Killing an enemy restores 50% of the HP you actually lost to enemy damage during the previous 5 seconds. Restores the injured surviving parts. Healing already received reduces the refundable amount. Cooldown: 15 seconds. | Supported combat/passive parts |

### 6B13 assault armor (Flora)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Wild Growth | After 10 seconds without taking damage, regenerate 3 total HP per second, starting with your most injured surviving body part. Active bleeding pauses regeneration. | Supported combat/passive parts |
| Bramble Coat | An enemy within 15 m who hits this armor takes 12 torso damage and a 20% movement slow for 3 seconds. 5 second cooldown between activation Requires line of sight at proc. One attacker per activation. Retaliation cannot trigger other retaliation. Cooldown: 5 seconds. | Supported combat/passive parts |
| Root System | While stationary and prone, each 4-second pulse restores 4 HP to your most injured surviving body part and 5% leg stamina. Moving, firing or taking damage interrupts the pulse. | Disabled |

### 6B13 M assault armor (Christmas Edition)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Coalheart | Enemies who directly damage you receive 30% of the HP damage they caused as reflected torso damage, up to 25 HP per hit. Maximum 25 reflected HP per hit. Does not reduce your damage taken; no reflection chains. | Supported combat/passive parts |
| Red Ribbon | Completing a medkit use grants a 40 HP shield for 15 seconds. A new shield replaces the old one. Absorbs enemy combat damage; unused shield expires. Cooldown: 20 seconds. | Disabled |
| Naughty List | Enemies who damage the wearer are marked for 15 seconds. Your direct weapon hits against each marked enemy deal +25% damage; their death restores 20 HP to your most injured surviving limb. A mark is removed when its target dies or its timer expires. | Supported combat/passive parts |

### 6B13 M assault armor (Killa Edition)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Mall Cop | Taking damage grants +25% sprint speed and 15% damage resistance for 5 seconds. Further damage refreshes the duration without stacking the bonuses. | Supported combat/passive parts |
| Closing Time | Killing an enemy instantly restores a 60 HP combat shield and grants +20% movement speed for 5 seconds. Shield starts empty and persists until spent. Kills refill it to 60 rather than adding capacity. Cooldown: 15 seconds. | Supported combat/passive parts |
| District Manager | After reloading, gain +33% damage, +33% fire rate and 33% less recoil for the first 5 bullets fired. | Supported combat/passive parts |

### 6B2 body armor (Flora)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Museum Piece | The first penetrating armor hit after 10 seconds without enemy damage deals 50% less final torso HP damage and grants 10 seconds of pain suppression. One prepared hit. Cooldown: 45 seconds. | Supported combat/passive parts |
| Old Habits | Successfully chambering a round by hand after an armor hit grants +40% bolt-cycling speed and +20% reload speed for 10 seconds. Cooldown: 30 seconds. | Disabled |
| Rust Eater | Every 100 HP of direct weapon damage dealt to enemies repairs 8 durability to the most damaged intact armor section. Excess damage carries into the next repair. Cannot repair a destroyed section. | Supported combat/passive parts |

### 6B23-1 body armor (EMR)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Frontline Standard | Deal 25% more direct weapon damage to enemies within 10 m and take 25% less damage from their direct attacks. Distance applies to each hit. Grenades and damage over time are unaffected. | Supported combat/passive parts |
| Suture Standard | Treating a bleed with a consumed medical use also restores 12 HP to the treated bleeding body part and repairs 10 durability to one intact armor section. No limit per raid. Healing requires a surviving body part; treatment consumes supplies. The existing 30-second cooldown remains. Cooldown: 30 seconds. | Disabled |

### 6B23-2 body armor (Mountain Flora)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Gravity Well | Ordinary fall damage is absorbed by a 60 HP impact reserve. Landing after spending reserve grants +25% movement speed for 6 seconds. Reserve refills 30 seconds after a damaging landing. Excess fall damage and map kill zones remain lethal. Cooldown: 30 seconds. | Disabled |
| Stone Step | While walking at minimum speed, gain 30% damage resistance. Protection ends when stationary, sprinting or walking faster. | Disabled |

### 6B43 Zabralo-Sh body armor (EMR)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Walking Siege | Ctrl+F enters siege mode: take 50% less damage and gain 60% less recoil, but sprinting is disabled and walking speed reduced by 30%. Switching armor cancels the mode without refunding the existing cooldown. Duration: 8 seconds. Cooldown: 60 seconds. | Disabled |
| Juggernaut Armor | Triple maximum armor durability, raise soft armor to class 6 and gain 75% explosion resistance. Double this armor's movement, ergonomics and turning penalties. | Supported combat/passive parts |
| Terminal Momentum | Sprinting continuously for 4 seconds empowers the next melee swing within 3 seconds for +300% damage. A missed melee swing consumes readiness. Cooldown: 30 seconds. | Disabled |

### BNTI Gzhel-K body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Porcelain Promise | Above 75% total armor durability, hits taken deal 35% less HP damage. Below 35%, gain +60% reload speed instead. Between 35% and 75%, neither bonus applies. | Supported combat/passive parts |
| Kintsugi Engine | An enemy breaking an armor section creates one gold seam. Each seam grants +20% healing speed and +8% movement speed for the rest of the raid. One seam per original section; no separate three-seam cap. Removing or re-breaking a repaired section gives no extra seam. | Supported combat/passive parts |
| Ceramic Vengeance | When an enemy destroys an armor section, release fragments that deal 35 torso damage to enemies within 6 m. Gain 50% damage resistance for 3 seconds. Fragments require line of sight. Each section can trigger only once per raid, even after swapping plates. Cooldown: 20 seconds. | Supported combat/passive parts |

### BNTI Kirasa-N body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Spare Heartbeat | Below 40% total health, regenerate 5 total HP per second and gain pain suppression. Regeneration stops at 40% total health. Bleeding and incoming damage still apply. | Supported combat/passive parts |
| Pocket Paramedic | After surviving a hit that leaves the thorax below 50% HP, your next medkit use restores 100% more HP at no resource cost. | Disabled |
| Ready For Anything | Being stationary for 5 seconds grants a charge. The next damage taken spends it to grant 80% damage resistance for that hit and the following 2 seconds. Moving removes the unspent charge. Cooldown starts when the charge is consumed; one charge at a time. Cooldown: 120 seconds. | Disabled |

### BNTI Kirasa-N body armor (Green)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Greenhouse | Healing items restore 50% more HP. Each completed healing use also restores 25% of your maximum arm and leg stamina. Normal medical resource cost. The stamina payout occurs once per completed use. | Disabled |
| Bad Weather | Take 50% less damage from enemy explosions. Surviving an explosion grants 40% resistance to direct enemy hits for 6 seconds. Secondary protection refreshes only after the cooldown. Cooldown: 15 seconds. | Supported combat/passive parts |
| Second Skin | A 100 HP shield absorbs direct enemy hits while you are above 90% total health. It regenerates 10 HP per second after 12 seconds without enemy damage. At or below 90% total health the remaining shield is dormant, not lost. Hazards, bleeds and falls bypass it. | Supported combat/passive parts |

### BNTI Module-3M body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Under New Management | Your pistols deal 40% more damage, reload 40% faster and can be drawn 60% faster. Only pistols receive the weapon bonuses. | Supported combat/passive parts |
| Paper Tiger | Deal 35% more direct weapon damage and move 15% faster, but take 25% more damage from all sources. The incoming-damage penalty also applies to bleeds and hazards. | Supported combat/passive parts |
| White Scar | Double maximum carry weight and increase movement speed by 10%. Ordinary weight rules apply to the increased capacity. | Disabled |

### BNTI Zhuk body armor (EMR)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Cocoon Protocol | Ctrl+F grants an 80 HP combat shield and restores 4 total HP per second for 8 seconds, but prevents firing. Drawing or using a weapon ends the recovery and discards remaining shield. Movement remains available. Cooldown: 60 seconds. | Disabled |
| ExoSkeleton | While above 80% total health, become immune to new light and heavy bleeds. Does not cure an existing bleed. Immunity ends at or below 80% total health. | Supported combat/passive parts |

### BNTI Zhuk body armor (Press)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Right of Reply | After an enemy damages you, your first direct weapon hit on that attacker within 8 seconds deals 100% more damage. One empowered hit per activation. Missing does not consume it. Cooldown: 15 seconds. | Supported combat/passive parts |
| Press Pass | While holding no weapon or holding a medical item, receive 50% less damage from all sources. Drawing a weapon retains 25% protection for 2 seconds. | Supported combat/passive parts |
| Live Feed | After taking enemy damage, restore 30% of direct weapon HP damage you deal as healing for 6 seconds. Healing goes to the most injured surviving part. Reflected and periodic damage cannot heal you. Cooldown: 25 seconds. | Supported combat/passive parts |

### DRD body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Two-Time Survivor | Direct enemy bullet or melee hits that would kill a living thorax instead leave it at 1 HP, remove all bleeds, and grant 5 seconds of pain suppression. Two saves per raid. No head, explosion, bleed or delayed-damage saves; follow-up hits can kill. Cooldown: 120 seconds. | Supported combat/passive parts |
| Adrenaline Junkie | Below 40% total health, gain +30% fire rate, +30% movement speed and unlimited arm and leg stamina. | Supported combat/passive parts |
| Red Room Reversal | Surviving a hit below 30% total HP empowers your next direct weapon hit with +100% damage. If it kills, restore 20 total HP, starting with the most injured surviving limb. No healing if the target survives. Duration: 6 seconds. Cooldown: 75 seconds. | Supported combat/passive parts |

### FORT Defender-2 body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| UberCharge | Raise this armor and its supplied default plates to class 6, double their durability, and remove this armor's movement, ergonomics and turning penalties. | Supported combat/passive parts |
| Guard Shift | After holding ADS for 3 seconds, gain 40% less covered torso damage from the front. Lowering ADS grants +30% reload speed for 4 seconds. Defense ends on movement or lowering ADS. Reload payoff starts the cooldown; guard cannot re-arm during it. Cooldown: 20 seconds. | Disabled |
| Mutual Disagreement | When the same enemy hits this armor twice within 4 seconds, your next direct hit on that enemy restores 50% of its dealt HP damage to your torso, capped at 25 HP. Cooldown: 35 seconds. | Supported combat/passive parts |

### FORT Redut-M body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Redoubt Prime | While stationary for 5 seconds, gain 40% resistance to direct enemy damage and 50% less recoil. Moving removes the bonuses and reduces movement speed by 30% for 5 seconds. Turning and aiming do not count as movement. | Disabled |
| Siege Battery | A 100 HP shield absorbs enemy combat damage until depleted. While any shield remains, reloading is 25% faster. No regeneration or refills during the raid. Damage overflow passes through normal armor. | Supported combat/passive parts |
| Grudge Match | Each direct hit from the same enemy adds 10% resistance to their next direct hits, up to 50%, for 5 seconds. The first hit grants a stack after damage. Further hits refresh that attacker's timer. | Supported combat/passive parts |

### FORT Redut-M body armor (SK Woodland)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Timberheart | Every personal enemy kill permanently adds 5 maximum thorax HP for the rest of the raid, up to +30 HP, and fills the added health. Added maximum HP is removed when unequipped. | Supported combat/passive parts |
| Sap Pressure | Dealing a direct headshot to an enemy restores 10 total HP and 20% of maximum arm stamina. One payout per cartridge. Healing starts with the most injured surviving part. Cooldown: 5 seconds. | Supported combat/passive parts |
| Heartwood | Enemy attacks cannot black out your arms or legs while your thorax is above 50% HP; each affected limb is left at 1 HP. Excess damage follows normal damage sharing. No thorax or head death protection. | Supported combat/passive parts |

### FORT Redut-T5 body armor (Smog)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Bomb Shelter | Take 70% less explosion damage and become immune to explosion-induced contusion. Environmental damage is not affected. | Supported combat/passive parts |
| Zhonya's Bodyarmor | Ctrl+F grants immunity to enemy bullet, melee and explosion HP damage for 5 seconds, but prevents attacking and sprinting. Armor can still lose durability. Bleeds and environmental damage continue normally. Cooldown: 90 seconds. | Disabled |
| Lead Furnace | Each enemy bullet stopped by your armor adds 5% direct weapon damage for 10 seconds, up to +50%. New stacks refresh the timer. Penetrating hits do not build stacks; pellets count once per cartridge. | Supported combat/passive parts |

### Hexatac HPC Plate Carrier (MultiCam Black)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Nightglass | Reflect 50% of actual HP damage from enemy bullets fired more than 50 m away back to the shooter, up to 30 HP per projectile. Maximum 30 reflected HP per projectile. Your incoming damage is unchanged. | Supported combat/passive parts |
| Black Current | While sprinting, a 50 HP shield absorbs enemy combat damage. It refills at 10 HP per second while you are not sprinting. Refilling requires 5 seconds without enemy damage. Shield starts full. | Disabled |
| Vanishing Point | After taking enemy damage, gain +35% movement speed and 100% less movement noise for 5 seconds. Cooldown: 20 seconds. | Disabled |

### Hexatac HPC Plate Carrier (MultiCam)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Patchwork Saint | Every 10 seconds, repair 3 durability to the most damaged intact armor section and restore 6 HP to your most injured surviving part. Works during combat. Cannot rebuild a destroyed section or revive a blacked body part. | Supported combat/passive parts |
| Mirror Mirror | Ctrl+F grants 30% damage resistance and reflects 50% of direct enemy HP damage received for 8 seconds, up to 30 reflected HP per hit. Reflection uses damage after resistance, capped at 30 HP per hit. No reflected-damage chains. Cooldown: 45 seconds. | Disabled |
| Switchplate | Standing grants +20% movement speed; crouching grants 25% damage resistance; going prone grants 50% less recoil. Only one stance bonus is active. Normal stance limitations still apply. | Disabled |

### HighCom Trooper TFO body armor (Coyote)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Coyote Engine | Sprinting costs no leg stamina while above 95% total health. After you stop sprinting, gain 30% damage resistance for 3 seconds. Cooldown applies only to the resistance burst. Jumping still costs stamina. Cooldown: 10 seconds. | Disabled |
| Desert Bloom | Restoring energy or hydration also restores the same number of total HP, spread from your most injured surviving part. Only restored resource points count; a full resource provides no healing. No blacked-part recovery. | Disabled |
| Sunshield | A 30 HP combat shield regenerates 6 HP per second while you stand still, even during combat. Moving pauses regeneration. | Disabled |

### HighCom Trooper TFO body armor (MultiCam)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Marching Fortress | While walking, gain 25% damage resistance and 40% less recoil. Standing still, sprinting and jumping suspend both bonuses. | Disabled |
| Kill Switch | Killing an enemy instantly fills arm and leg stamina, grants pain suppression and increases reload speed by 50% for 8 seconds. Additional kills refresh the duration. | Supported combat/passive parts |

### Interceptor OTV body armor (UCP)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Debt Collector Plate | Store 50% of direct enemy HP damage you receive, up to 300 HP. Your next melee hit deals that stored amount as additional damage. The reserve survives missed swings. Taking damage is not prevented or delayed. | Supported combat/passive parts |
| Triage Trigger | After losing 40 HP to enemy damage within 5 seconds, stop all current bleeds and restore 25 total HP over 5 seconds. Does not restore blacked parts or stop the triggering hit from killing you. Cooldown: 45 seconds. | Supported combat/passive parts |

### IOTV Gen4 body armor (Assault Kit, MultiCam)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Breachheart | Ctrl+F grants +40% direct weapon damage and 30% damage resistance for 8 seconds. Receive 20% more damage for 5 seconds when the effect ends; unequipping does not remove that drawback. Cooldown: 60 seconds. | Disabled |
| Redline Reactor | While firing automatically, each consecutive fired cartridge adds 3% damage and 3% recoil reduction, up to 30% each. Bonuses reset after 1 second without firing. | Supported combat/passive parts |
| Reload Reprisal | Take 40% less damage while reloading. Protection ends when the reload finishes or is canceled. | Supported combat/passive parts |

### IOTV Gen4 body armor (Full Protection Kit, MultiCam)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Atlas Frame | Increase maximum arm and leg stamina by 100%, halve this armor's own effective weight and reduce limb damage taken by 40%. | Supported combat/passive parts |
| Last Bastion | Below 35% total health, take 50% less damage from all sources and gain immunity to new fractures. Existing fractures remain. A single lethal hit can still kill before the low-health state begins. | Supported combat/passive parts |
| Iron Communion | Every 20 HP actually restored by medical items repairs 5 durability to the most damaged armor section, including a destroyed section. Healing above full HP grants no credit. | Disabled |

### IOTV Gen4 body armor (High Mobility Kit, MultiCam)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Blood Runner | While sprinting, regenerate 4 total HP per second and gain 20% damage resistance. Sprinting uses 50% more leg stamina. Healing cannot revive blacked parts. The extra stamina cost applies even when no HP is missing. | Disabled |
| Counterweight Drive | Gain 20% movement speed and 35% less recoil while carrying more than 50% of your maximum carry weight. Does not remove normal overweight penalties or increase maximum carry weight. | Disabled |

### LBT-6094A Slick Plate Carrier (Black)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Obsidian Pact | Gain 40% more direct weapon damage and restore 10% of damage dealt as HP, but all healing from medical items is reduced by 90% Lifesteal uses actual enemy HP loss. Bleed treatments and surgery still work at normal resource cost. | Supported combat/passive parts |
| Black Diamond | A 60 HP shield absorbs enemy combat damage. While full, spend the shield to increase your next direct weapon hit by 75%. It recharges at 10 HP per second after an 8-second delay. Only a damaging direct weapon hit spends the full shield; misses do not. Partial shield provides protection without an offensive bonus. Spending the full shield restarts the 8-second recharge delay. | Supported combat/passive parts |
| No U | Every fourth enemy projectile that damages you reflects its actual HP damage to its shooter at 100% strength, up to 60 reflected HP. You still take the original damage; shotgun pellets count as one cartridge. | Supported combat/passive parts |

### LBT-6094A Slick Plate Carrier (Coyote Tan)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Sandcastle Sovereign | After 4 seconds stationary, take 50% less enemy bullet damage and restore 2 armor durability per second to the most damaged intact section. Moving ends the effect and restarts preparation. No repair of destroyed sections. | Disabled |
| Heat Mirage | Surviving a direct enemy hit leaves a mirage charge for 4 seconds. The next direct enemy hit deals 75% less HP damage and consumes it. Only one charge. Cooldown: 20 seconds. | Supported combat/passive parts |
| Scorched Earth | Each enemy you kill restores 20 armor durability to the most damaged intact section and grants +30% direct weapon damage for 6 seconds. Repair applies once per activation. The armor cannot exceed its repairable maximum. Cooldown: 15 seconds. | Supported combat/passive parts |

### LBT-6094A Slick Plate Carrier (Olive Drab)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Evergreen Oath | After 12 seconds without enemy damage, regenerate 2 total HP and 2 armor durability per second. Healing and repair stop on enemy damage. Repair targets the most damaged intact section. | Supported combat/passive parts |

### MF-UNTAR body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Blue Sanctuary | Ctrl+F creates a 100 HP combat shield for 10 seconds and immediately stops all current bleeds. New bleeds can occur after activation. Remaining shield expires; it does not protect against hazards. Cooldown: 60 seconds. | Disabled |
| Mercy Protocol | While using a medical item, gain 60% damage resistance. Finishing treatment restores 15 additional HP to the most injured surviving body part. Protection is available throughout each treatment; the 10-second cooldown applies only to bonus healing. Cooldown: 10 seconds. | Disabled |

### NFM THOR Concealable Reinforced Vest body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Storm Cell | A 50 HP combat shield recharges to full 8 seconds after the last enemy damage. When it breaks, gain +30% fire rate for 6 seconds. Shield recharges in one burst. | Supported combat/passive parts |
| Lightning Reflex | An enemy hit that removes HP instantly restores both stamina pools and grants +75% ADS speed and +50% weapon-swap speed for 5 seconds. Cooldown: 20 seconds. | Disabled |
| Thunderclap Vest | Your damaging melee hits release a shock pulse for 20 extra torso damage to enemies within 4 m and grant 40% damage resistance for 3 seconds. Pulse needs line of sight. It cannot trigger another pulse. Cooldown: 12 seconds. | Supported combat/passive parts |

### NFM THOR Integrated Carrier body armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Worldbreaker Frame | Deal 200% more melee damage, sprint 20% slower, and take 50% less direct enemy damage within 6 m while a melee weapon is drawn. | Supported combat/passive parts |
| Ragnorok Calls | Remove this armor's base penalties. Take 25% more damage, gain 33% less recoil, +33% fire rate, +33% reload speed and permanent pain suppression. Removes this armor's movement, ergonomics and turning penalties. | Supported combat/passive parts |

### NPP KlASS Kora-Kulon body armor (Black)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Midnight Repairman | Ctrl+F restores 30 durability to the most damaged protective section over 6 seconds, including a destroyed section. Cooldown: 60 seconds. | Disabled |
| Black Ledger | Each enemy hit adds 10% reload speed and 10% healing-item speed for 10 seconds, up to 50% each. Further hits refresh the timer. Shotgun pellets count once per cartridge. | Supported combat/passive parts |
| Graveyard Shift | After surviving an enemy hit below 30% total health, restore 40 total HP over 8 seconds and gain pain suppression for the same duration. Healing continues during combat but cannot undo death or restore blacked parts. Cooldown: 60 seconds. | Supported combat/passive parts |

### NPP KlASS Kora-Kulon body armor (EMR)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| March of Iron | While walking forward, gain 35% resistance to direct attacks from the front and restore 5% of maximum arm and leg stamina per second. Backpedaling, strafing, standing still and sprinting suspend both bonuses. | Disabled |
| Hard Reset Plate | Ctrl+F removes current light and heavy bleeds and fractures, then restores 30 total HP over 5 seconds. Does not restore blacked parts or prevent new wounds. No medical items are consumed. Cooldown: 90 seconds. | Disabled |
| Tagilla's Bane | Enemy melee attacks deal 75% less HP damage to you. Reflect twice the HP damage you actually took as torso damage to the attacker, up to 60 HP per hit. | Supported combat/passive parts |

### NPP KlASS Korund-VM body armor (Black)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Carbon Crucible | Below 50% total armor durability, gain 30% less recoil. Below 25%, also gain +30% fire rate. Below 10%, also gain 40% damage resistance. Threshold bonuses accumulate and end when durability rises past them. | Supported combat/passive parts |
| Hard Bargain | Gain 60% more direct weapon damage while your thorax is below 50% HP, but medical healing cannot raise the thorax above 50% while this armor is worn. Other body parts heal normally. Non-medical healing may cross the threshold and end the damage bonus. | Supported combat/passive parts |
| Change Of Heart | Reverse all damage-over-time effects on the player: their HP damage becomes healing instead, including bleeds, dehydration and energy depletion. Direct hits still damage you. | Disabled |

### PACA Soft Armor

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Budget Miracle | The first penetrating armor hit after 10 seconds without enemy damage deals 65% less final torso damage and grants +30% movement speed for 4 seconds. Cooldown: 50 seconds. | Supported combat/passive parts |
| Skin of Your Teeth | A direct enemy hit that would kill your living thorax instead leaves it at 1 HP and grants a 45 HP combat shield for 4 seconds. No bleed or hazard rescue; shield overflow can still kill afterward. | Supported combat/passive parts |

### PACA Soft Armor (Rivals Edition)

| Design | Signature and limits | Bot signature |
| --- | --- | --- |
| Final Round | The last cartridge fired before your weapon runs empty deals 100% more damage and restores 20 HP if it damages an enemy. The weapon must have fired at least 3 cartridges since loading. One healing payout per cartridge. Cooldown: 10 seconds. | Supported combat/passive parts |
| Hyper Carry | Every personal enemy kill grants one victory stack for the rest of the raid: +5% direct weapon damage and 2% damage resistance, up to 5 stacks. Stacks add within this signature, to +25% damage and 10% resistance. Swapping armor cannot duplicate stacks. | Supported combat/passive parts |
| Overtime Armor | Below 25% total health, gain 60% damage resistance and 40% movement speed for 8 seconds. If you kill an enemy during the effect, immediately restore 50 total HP. One healing payout per activation. Further damage does not extend the window. Cooldown: 90 seconds. | Supported combat/passive parts |

