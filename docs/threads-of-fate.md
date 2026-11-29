# Threads of Fate: design spec

Status: draft for review (task 5). Built against Bannerlord v1.5.7. Milestone 1 runs in vanilla Calradia.

## The idea

The Pattern has things it means to happen. The mod draws **fate cards**: big events, such as a wedding that binds two houses, a war between old friends, or a lord breaking his oath. Each fate needs certain things to be true in the world before it can happen. To make them true, the mod attaches **threads** to heroes, including the player. A thread is a quiet push: two lords like each other a little more each week, a king is slightly more willing to declare war, a clan is a bit readier to leave its kingdom. Nobody gets a quest that says "make this fate happen". When a fate's requirements are all met, it **fires**: the player is told, and the world changes.

Later, ta'veren pull harder (their threads are stronger), and story mode replaces the random deck with the major events of the books.

## Words

| Word | Meaning |
|---|---|
| **Fate card** | A definition, in data: what has to become true, who is involved, and what threads it spins. |
| **Fate** | A fate card drawn into a campaign, with its roles cast to real heroes, clans, kingdoms, and settlements. |
| **Role** | A named slot on a card (`groom`, `bride`, `kingdomA`), cast when the card is drawn. |
| **Requirement** | A fact about the world that is checked every day: `AtWar(kingdomA, kingdomB)`. |
| **Thread** | A push attached to a role, working toward one requirement. |
| **Pull** | How strong a thread is: 1 (faint), 2, or 3 (strong). |

## Lifecycle of a fate

1. **Drawn.** At the start of a campaign, the deck draws **7** cards, weighted by each card's `weight`. A card is not drawn again while a fate from it is active.
2. **Cast.** Each role is filled by a selector, such as "two kingdoms at peace whose rulers like each other". If a role can't be filled, the card goes back and another is drawn.
3. **Weaving.** The fate's threads are attached and apply their pull every day. Requirements are checked every day.
4. **Fired.** All requirements are true at once: the fate fires. It shows its message and applies its outcome.
5. **Unraveled.** The fate reached its `expires_after` days without firing, or a role was lost (a cast hero died, a kingdom was destroyed) and the card can't recast it. Its threads are removed.
6. **Replaced.** After a fate fires or unravels, a new card is drawn after `redraw_after` days, so 7 fates stay in play. (This is open question 4.)

The state is saved with the campaign (`CampaignBehaviorBase.SyncData`): each fate's card id, its role bindings (by `StringId`), its state, and how many days it has been active.

## Fate card format

Cards are data files in `module/ModuleData/fates/`. This is a draft in XML, the format Bannerlord uses for its own data (open question 2):

```xml
<Fate id="wedding_binds_houses" weight="10" expires_after="120">
  <Title>A Wedding Binds Two Houses</Title>
  <Message>The Wheel weaves as the Wheel wills. {groom.NAME} and {bride.NAME} are wed, and two proud houses are bound.</Message>
  <Roles>
    <Role id="groom" select="hero" filter="noble, male, unmarried, adult, not_player" />
    <Role id="bride" select="hero" filter="noble, female, unmarried, adult, not_player, other_clan:groom, same_kingdom:groom" />
  </Roles>
  <Requirements>
    <Married a="groom" b="bride" />
  </Requirements>
  <Threads>
    <RelationDrift a="groom" b="bride" pull="2" />
    <DecisionBias on="groom" decision="marriage_acceptance" target="bride" pull="2" />
  </Threads>
  <Outcome>
    <ClanRelation a="groom.clan" b="bride.clan" change="+20" />
  </Outcome>
</Fate>
```

- `{role.FIELD}` in the message is filled in from the cast role.
- A requirement can be negated with `not="true"` and can have a minimum duration: `<AtWar a="kingdomA" b="kingdomB" for_days="30" />`.
- An `Outcome` is optional. Most fates are their own event: the wedding is the fate.

## Requirement types (milestone 1)

Each requirement is checked every day from the world's current state.

| Requirement | True when | Game facts used |
|---|---|---|
| `AtWar a b` | two kingdoms are at war | `FactionManager.IsAtWarAgainstFaction` |
| `AtPeace a b` | two kingdoms are not at war | same, negated |
| `Married a b` | two heroes are married to each other | `Hero.Spouse` |
| `HeroDead a` | a hero is dead | `Hero.IsDead` |
| `ClanInKingdom clan kingdom` | a clan belongs to a kingdom | `Clan.Kingdom` |
| `SettlementOwnedBy settlement faction` | a settlement belongs to a clan or kingdom | `Settlement.OwnerClan`, `MapFaction` |
| `RelationAtLeast a b value` | two heroes' relation is at or above a value | `Hero.GetRelation` |
| `RelationAtMost a b value` | ... at or below a value | same |

Campaign events (`WarDeclared`, `MakePeace`, `HeroesMarried`, `HeroKilledEvent`, `OnSettlementOwnerChangedEvent`, `OnClanChangedKingdomEvent`) trigger an extra check straight away, so a fate fires on the day it happens and not only on the next daily tick.

## Thread types (milestone 1)

Threads push; they never force. A fate should feel like the world drifting, never like a script.

| Thread | What it does each day | How it is done (no Harmony) |
|---|---|---|
| `RelationDrift a b` | moves two heroes' relation toward the requirement: +pull or -pull per week, capped so it stays believable | `ChangeRelationAction.ApplyRelationChangeBetweenHeroes` |
| `DecisionBias on decision target` | makes an AI choice more likely: declaring war, making peace, accepting a marriage, a clan leaving or joining a kingdom | the mod's own game models, subclassing the defaults (`DefaultDiplomacyModel`, `DefaultMarriageModel`, `DefaultClanPoliticsModel`) and adding the bias to their scores (`GetScoreOfDeclaringWar`, `GetScoreOfDeclaringPeace`, `IsCoupleSuitableForMarriage`, `GetScoreOfClanToJoinKingdom`, `GetScoreOfClanToLeaveKingdom`); registered with `CampaignGameStarter.AddModel` |
| `Whisper` (player only) | now and then, a tavern rumor or a companion's remark hints at the fate, with no quest or journal entry | a notification at first; dialogue lines later (open question 3) |

**Pull:** 1 is about a week's worth of drift per month, 2 is twice that, and 3 is four times. The numbers get tuned in the milestone 1 playtest.

**Why models and not Harmony:** the game already asks its models for these scores, so subclassing a default model adds the bias without patching game code, which is why the mod no longer depends on Harmony. The catch is that only one mod can replace each model, so another mod that replaces the same one wins or clashes. If that turns out to matter, or a thread needs a choice no model covers (for example, where a lord's party travels), that thread moves to a Harmony patch, and `Bannerlord.Harmony` goes back in `SubModule.xml`, pinned.

Later thread types: `TravelPull` (draw a hero's party toward a place), `Encounter` (put two heroes in the same town), and ta'veren (pull x2 for heroes marked ta'veren).

## Starter fates for vanilla Calradia

These five use only vanilla heroes, clans, kingdoms, and settlements, and their roles are cast by selectors, so they work in any campaign.

| # | Fate | Roles (selector) | Requirements | Threads | Outcome |
|---|---|---|---|---|---|
| 1 | **A Wedding Binds Two Houses** | `groom`, `bride`: unmarried adult nobles of different clans in the same kingdom | `Married groom bride` | `RelationDrift groom bride` (2); `DecisionBias groom marriage_acceptance bride` (2) | their clans' relation +20 |
| 2 | **Old Friends, New Enemies** | `kingdomA`, `kingdomB`: kingdoms at peace whose rulers have a relation of at least 10 | `AtWar kingdomA kingdomB` | `RelationDrift kingdomA.ruler kingdomB.ruler` (-2); `DecisionBias kingdomA.ruler declare_war kingdomB` (2) | none: the war is the fate |
| 3 | **The Broken Oath** | `clan`: a non-ruling clan whose leader dislikes their ruler; `rival`: a kingdom bordering theirs | `ClanInKingdom clan rival` | `RelationDrift clan.leader clan.kingdom.ruler` (-2); `RelationDrift clan.leader rival.ruler` (+2); `DecisionBias clan leave_kingdom` (2); `DecisionBias clan join_kingdom rival` (1) | none |
| 4 | **A City Changes Hands** | `town`: a town; `taker`: a kingdom at war with the town's owner, or likely to be | `SettlementOwnedBy town taker` | `DecisionBias taker.ruler declare_war town.owner` (1); `DecisionBias town.owner make_peace taker` (-1) | message only |
| 5 | **Peace at Last** | `kingdomA`, `kingdomB`: kingdoms at war for at least 60 days | `AtPeace kingdomA kingdomB` | `DecisionBias kingdomA.ruler make_peace kingdomB` (2); `DecisionBias kingdomB.ruler make_peace kingdomA` (2); `RelationDrift kingdomA.ruler kingdomB.ruler` (+1) | the rulers' relation +10 |

Fate 4 shows the limit of milestone 1: no model covers which town an army besieges, so it can only push toward war. A `TravelPull` or siege-target thread would make it much stronger later.

## Debug commands (task 9)

| Command | Does |
|---|---|
| `fate.list` | lists the 7 fates: card, cast roles, state, days active, which requirements are met |
| `fate.threads` | lists the active threads: hero, type, pull, fate |
| `fate.force <id>` | fires a fate now (for testing outcomes and messages) |
| `fate.redraw` | unravels all fates and draws 7 new ones |

## How it maps to the code (tasks 6 to 9)

| Piece | Type | Task |
|---|---|---|
| Card, Role, Requirement, Thread, Outcome classes; XML loader | plain C# | 6 |
| `FateCampaignBehavior`: deck, casting, daily checks, firing, unraveling, `SyncData` | `CampaignBehaviorBase`, added in `OnGameStart` | 7 |
| Thread runner and the three subclassed models | `CampaignBehaviorBase` + `AddModel` | 8 |
| Console commands | `CommandLineFunctionality` | 9 |

## Open questions for review

1. **Game version.** Answered by task 2: the mod is built against the installed v1.5.7, and `SubModule.xml` pins it.
2. **XML or JSON for fate cards?** Recommended: XML. Bannerlord's own data is XML, the loader can reuse the game's XML tools, and modders know the format. JSON is shorter to write by hand.
3. **Does the player see a fate building?** Recommended: mostly hidden. `Whisper` threads give occasional rumors, and the fate is only named when it fires. The other choices are fully hidden (it's just a surprise) or a "Pattern" screen that shows active fates (more game-like, less mysterious).
4. **Are fired fates replaced?** Recommended: yes, after `redraw_after` days (default 30), so 7 stay in play. The other choice is that the 7 drawn at the start are the whole campaign.
5. **Can the player be cast in a role?** For example as the groom, or the clan that breaks its oath. Recommended: not in milestone 1 (`not_player` on every role). Later, as an option, with `Whisper` threads instead of decision bias, since the player makes their own choices.
6. **How long does a fate have?** Recommended: `expires_after` of 120 days for most cards, longer for wars and city falls.
