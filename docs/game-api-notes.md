# Game API notes (Bannerlord v1.5.7)

These notes come from decompiling the game's own DLLs on 2026-11-30, with ILSpy (`ilspycmd` 11.2) and REA metadata reads. They describe what the shipped code does, read without running it. The files are `TaleWorlds.CampaignSystem.dll` (SHA-256 `d7e5c67a…5d462`), `TaleWorlds.Core.dll` and `TaleWorlds.CampaignSystem.ViewModelCollection.dll`.

Each point is marked as **read** when it was seen in the code, or **to check** when it still needs a test in game.

## Game models stack; they don't replace each other

- **Read:** `DiplomacyModel`, `MarriageModel` and `ClanPoliticsModel` each extend `MBGameModel<T>`. That base class has a `BaseModel` property, set by `Initialize(T baseModel)`.
- **Read:** `CampaignGameStarter.AddModel<T>(MBGameModel<T>)` finds the model already registered (`GetModel<T>`, which searches from the newest), passes it to the new model as its `BaseModel`, then adds the new model.
- **Read:** the game uses the newest registered model of each type (`GameModelsManager.GetGameModel<T>` searches from the end).

**So:** the mod should subclass the *abstract* model (`DiplomacyModel`), pass every method through to `BaseModel`, and add its pull only where it needs one. If another mod replaced the diplomacy model first, ours wraps theirs instead of throwing it away. Subclassing `DefaultDiplomacyModel` would quietly undo any other mod's diplomacy model.

The cost is size. `DiplomacyModel` has 61 abstract members, which must all be passed through. This is mechanical, and can be generated.

## War and peace go through the diplomacy model

- **Read:** `KingdomDecisionProposalBehavior.DailyTickClan` decides, for each AI clan with more than 100 influence, whether to propose peace, war, a trade agreement, an alliance, a policy or an annexation.
- **Read:** a war proposal picks a **random** kingdom it is not at war with, then checks `DeclareWarBarterable` (which uses `GetScoreOfDeclaringWar`) against `GetDecisionMakingThreshold`, then simulates the vote.
- **Read:** a peace proposal picks a random kingdom it is at war with. It needs `IsPeaceSuitable`, and then `GetScoreOfDeclaringPeace` above `GetDecisionMakingThreshold`.

**So:** a pull toward peace between two cast kingdoms works well through `GetScoreOfDeclaringPeace` and `IsPeaceSuitable`. A pull toward war with *one particular* kingdom is weaker, because the target is picked at random first. It only matters on the days that kingdom happens to be picked.

## NPC marriages pick a random clan

- **Read:** `RomanceCampaignBehavior.DailyTickClan`: for each lord who can marry, the game picks **one random clan out of all clans**, checks `ShouldNpcMarriageBetweenClansBeAllowed`, then rolls `NpcCoupleMarriageChance` for each lord in that clan.
- **Read:** the base chance is 0.002, halved across kingdoms, and scaled by age and clan relation (`DefaultMarriageModel`).

**So:** raising `NpcCoupleMarriageChance` for one couple almost never matters, because their clans rarely meet in the random pick. The wedding strand needs a thread that acts on the cast couple directly. The fate engine can roll a small daily chance for that couple and call `MarriageAction.Apply` when `MarriageModel.IsCoupleSuitableForMarriage` holds. This is still a push, not a script: a small chance each day, and only while the couple is suitable.

## Founding a kingdom

- **Read:** `Campaign.Current.KingdomManager.CreateKingdom(name, informalName, culture, founderClan, policies, …, stringId, banner, colors)` does the whole job:
  - creates the kingdom and initializes it;
  - sets the founder clan as ruler (`ChangeKingdomAction.ApplyByCreateKingdom`);
  - copies the founder clan's wars;
  - adds policies;
  - fires `OnKingdomCreated`.

  The player's own kingdom creation uses this same call.
- **Read:** a new clan and leader can follow the game's rebellion recipe (`RebellionsCampaignBehavior`):
  - `HeroCreator.CreateSpecialHero(template, settlement, …)` from the culture's hero templates;
  - `Clan.CreateClan(id)`, then the clan's name, culture, banner, colors, home settlement, `SetLeader`, tier and `IsNoble`;
  - `hero.Clan = clan`, then `hero.ChangeState(Hero.CharacterStates.Active)`;
  - `MobilePartyHelper.SpawnLordParty(hero, settlement)`;
  - `CampaignEventDispatcher.Instance.OnClanCreated`.

## Moving clans and destroying kingdoms: order matters

- **Read:** `DestroyKingdomAction.Apply(kingdom)` **destroys every clan still in the kingdom** (`DestroyClanAction`). The game's own safe pattern (`FactionDiscontinuationCampaignBehavior.DiscontinueKingdom`) is:
  1. move every clan out;
  2. set `kingdom.RulingClan = null`;
  3. call `DestroyKingdomAction.Apply`.
- **Read:** `ChangeKingdomAction.ApplyByJoinToKingdom(clan, newKingdom)` moves a clan **with its fiefs**; only `LeaveKingdom` gives fiefs back. It also adjusts the clan's wars to match the new kingdom.
- **Read:** if a kingdom's ruling clan leaves and nothing else changes, a daily check (`ClanVariablesCampaignBehavior`) gives the kingdom a new ruler or destroys it.

**So, the order for The Emperor Returns:**
1. Create the emperor's hero and clan.
2. Found the Calradic Empire with `KingdomManager.CreateKingdom`.
3. Move each old empire's clans in with `ApplyByJoinToKingdom`: the other clans first, its ruling clan last. Each clan's towns come with it, so `MoveSettlements` is only needed for towns the fate gives to someone else.
4. For each old empire, now empty: set `RulingClan = null`, then call `DestroyKingdomAction.Apply`.

Clans that refuse should go somewhere else first: `ApplyByLeaveKingdom` makes them independent, or `ApplyByJoinToKingdom` sends them to another kingdom. Otherwise step 4 destroys them.

## Campaign options: built in, no extra mods

- **Read:** `CampaignOptionsManager.Initialize` scans every active module's assemblies for classes that implement `ICampaignOptionProvider`, and creates them.
- **Read:** their options show in the game's own campaign options screen. `GetCharacterCreationCampaignOptions` covers the new-campaign screen, and `GetGameplayCampaignOptions` covers the in-game screen.
- **Read:** `BooleanCampaignOptionData(identifier, priority, enableState, getValue, setValue)` makes an on/off option.
- **Read:** an option's label is looked up as `GameTexts.FindText("str_campaign_options_type", identifier)`, and its description as `str_campaign_options_description`.
- **To check:** the mod supplies these through its own `ModuleData/module_strings.xml`, with ids `str_campaign_options_type.<identifier>` and `str_campaign_options_description.<identifier>`.
- **To check:** the value has to live in the mod's own campaign behavior, so that it is saved with the campaign. The game's own options keep their values in `CampaignOptions`.

**So:** "New fates after the seventh" can be an option on the game's own screen, set at campaign start and changeable later. It needs no Mod Configuration Menu and no Harmony. Code that implements `ICampaignOptionProvider` references `TaleWorlds.CampaignSystem.ViewModelCollection.dll`, which the project already references (it takes every `TaleWorlds.*.dll`).
