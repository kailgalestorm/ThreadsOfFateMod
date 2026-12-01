# Threads of Fate: design spec

Status: approved by the owner on 2026-11-30 (task 5). Built against Bannerlord v1.5.7. Milestone 1 runs in vanilla Calradia.

## The idea

A fate is a **secret plot with a game-changing ending**. The Pattern means for something huge to happen: the Seanchan driven back into the sea by the Heroes of the Horn, saidin cleansed with the destruction of Shadar Logoth, or, in Calradia, *the Emperor returns*, and the three imperial factions become one empire again.

Nobody announces a fate. It grows out of ordinary-looking events: a marriage between two houses, a war, a ruler's death, a clan breaking its oath. These are the fate's **strands**, the things that have to become true before the ending can happen. To make them true, the mod attaches **threads** to heroes (and later, to the player). A thread is a quiet push: two lords like each other a little more each week, or a king is a bit more willing to make peace. No quest says "make this fate happen". To the player it just looks like the world moving.

When every strand is in place, the fate **ends**, and the world changes for good: a new emperor arrives, kingdoms merge, a new realm is born, an old one breaks apart. That ending is the point of the system.

A **ta'veren** (later) is a hero whose threads pull much harder, and around whom strands come together faster. In story mode, the random deck is replaced by the major fates of the books.

## Words

| Word | Meaning |
|---|---|
| **Fate card** | A definition in data: the roles it needs, its strands, and its ending. |
| **Fate** | A card drawn into a campaign, with its roles cast to real kingdoms, clans, heroes, and settlements. A secret plot in progress. |
| **Role** | A named slot on a card (`empireA`, `claimant`, `heirOfVlandia`), cast when the card is drawn, or later, when a strand needs it. |
| **Strand** | One thing that must become true for the fate to end. A strand is often an event on its own: a wedding between two houses, a war, a ruler's death. A strand can need other strands done first. |
| **Thread** | A push attached to a role, working toward one strand. |
| **Pull** | How strong a thread is: 1 (faint), 2, or 3 (strong). |
| **Portent** | A vague sign shown when a strand is woven ("The Pattern shifts in the east"), without saying what fate it belongs to. |
| **Ending** | The game-changing result when all of a fate's strands are woven. |

## Lifecycle of a fate

1. **Drawn.** At the start of a campaign, the deck draws 7 fate cards into a queue, weighted by each card's `weight`, and only from cards whose `prerequisite` holds (for example, "the three imperial factions still exist").
   Only **one fate is active at a time**: the first in the queue. The others wait, uncast.
2. **Cast.** When a fate becomes active, its roles are filled by selectors ("the imperial kingdom with the most towns"). A role can be cast late, when its strand becomes active. If a role can't be cast, the card goes back and another is drawn.
3. **Weaving.** Strands with no unfinished `after` strands are **active**. Each active strand spins its threads. Every day, the mod checks each active strand's condition.
4. **Strand woven.** When a strand's condition is true (for its `for_days`, if any), it is woven and stays woven: the mod remembers that the wedding happened, even if the couple later dies. Its threads are removed, a portent may show, and the strands that waited on it become active.
5. **Ending.** When every strand marked `required` is woven, the fate ends. The ending runs, a full-screen message tells the story, and the world changes.
6. **Unraveled.** A fate can unravel. Its `expires_after` days can pass first, or a `fails_if` condition can become true (for example, "one of the empires is destroyed by someone else"). The threads are removed and nothing changes. A portent may say so ("A thread of the Pattern frays").
7. **Next.** When the active fate ends or unravels, the next fate in the queue becomes active and is cast against the world as it is now. When all 7 are finished, the deck draws 7 more if the player's settings allow it (a campaign option: "New fates after the seventh", on by default).

Fates are slow: an ending should take years of game time, not weeks. `expires_after` is long (a default of 5 years of in-game days), and threads pull gently.

State saved with the campaign (`CampaignBehaviorBase.SyncData`): for each fate, the card id, the role bindings (by `StringId`), the state of each strand (waiting, active, woven, and the day it was woven), and the fate's start day.

## Fate card format

Cards are data files in `module/ModuleData/fates/`. They are XML, the format Bannerlord uses for its own data. The example is *The Emperor Returns*, in full:

```xml
<Fate id="emperor_returns" weight="10" expires_after="1800">
  <Title>The Emperor Returns</Title>
  <Prerequisite>
    <KingdomExists kingdom="empire" /> <KingdomExists kingdom="empire_w" /> <KingdomExists kingdom="empire_s" />
  </Prerequisite>

  <Roles>
    <Role id="north" select="kingdom" is="empire" />
    <Role id="west"  select="kingdom" is="empire_w" />
    <Role id="south" select="kingdom" is="empire_s" />
    <Role id="houseA" select="clan" filter="noble, in_kingdom:any_of(north,west,south), has_unmarried_adult" />
    <Role id="houseB" select="clan" filter="noble, in_kingdom:any_of(north,west,south), other_kingdom:houseA, has_unmarried_adult" />
  </Roles>

  <Strands>
    <Strand id="blood_of_two_houses" required="true" portent="Two eagles share a nest.">
      <Married a="houseA.unmarried_adult" b="houseB.unmarried_adult" />
      <Threads>
        <RelationDrift a="houseA.leader" b="houseB.leader" pull="2" />
        <Matchmaking a="houseA.unmarried_adult" b="houseB.unmarried_adult" pull="2" />
      </Threads>
    </Strand>

    <Strand id="an_emperor_falls" required="true" portent="A crown lies in the dust.">
      <AnyOf> <HeroDead hero="north.ruler" /> <HeroDead hero="west.ruler" /> <HeroDead hero="south.ruler" /> </AnyOf>
      <Threads>
        <DecisionBias on="north.ruler" decision="declare_war" target="west" pull="1" />
        <DecisionBias on="west.ruler"  decision="declare_war" target="south" pull="1" />
      </Threads>
    </Strand>

    <Strand id="the_empire_bleeds" required="true" portent="The old empire bleeds into the sand and snow.">
      <LostTowns kingdoms="north, west, south" to="not_imperial" count="3" since="fate_start" />
    </Strand>

    <Strand id="peace_among_eagles" required="true" after="an_emperor_falls, the_empire_bleeds" for_days="30"
            portent="The eagles fold their wings.">
      <AtPeace a="north" b="west" /> <AtPeace a="west" b="south" /> <AtPeace a="north" b="south" />
      <Threads>
        <DecisionBias on="north.ruler" decision="make_peace" target="west"  pull="3" />
        <DecisionBias on="west.ruler"  decision="make_peace" target="south" pull="3" />
        <DecisionBias on="south.ruler" decision="make_peace" target="north" pull="3" />
      </Threads>
    </Strand>
  </Strands>

  <FailsIf> <AnyOf> <KingdomDestroyed kingdom="north" /> <KingdomDestroyed kingdom="west" /> <KingdomDestroyed kingdom="south" /> </AnyOf> </FailsIf>

  <Ending>
    <CreateHero id="emperor" culture="empire" template="lord" age="35" name="{=tof_emperor}Arenicos the Returned"
                clan="new:{=tof_house}House of the Eagle" kin_of="blood_of_two_houses.couple" />
    <CreateKingdom id="calradic_empire" name="{=tof_ce}Calradic Empire" culture="empire" ruler="emperor" color_from="north" />
    <MoveClans from="north, west, south" to="calradic_empire" except="clans_that_refuse" />
    <MoveSettlements from="north.ruling_clan, west.ruling_clan, south.ruling_clan" to="emperor.clan" />
    <DestroyKingdoms kingdoms="north, west, south" />
    <Message title="The Emperor Returns">The Wheel turns, and the eagle rises again. ...</Message>
  </Ending>
</Fate>
```

- Roles can point into other roles: `north.ruler`, `houseA.leader`, `blood_of_two_houses.couple` (the pair that strand married).
- A condition list means "all of these". `<AnyOf>` means "one of these". `not="true"` negates any condition.
- `after` orders strands. Strands without it work in parallel.
- `required="false"` makes a strand optional: it helps (for example, it can make the ending bigger) but isn't needed.
- `clans_that_refuse`: clans whose leaders dislike the new emperor stay independent or join other kingdoms. Not every lord bends the knee.

## Strand conditions (milestone 1)

Checked every day from the world's current state. Campaign events (`WarDeclared`, `MakePeace`, `HeroesMarried`, `HeroKilledEvent`, `OnSettlementOwnerChangedEvent`, `OnClanChangedKingdomEvent`, `KingdomDestroyedEvent`, `RebellionFinished`) trigger an extra check straight away.

| Condition | True when | Game facts used |
|---|---|---|
| `AtWar a b` / `AtPeace a b` | two kingdoms are (not) at war | `FactionManager.IsAtWarAgainstFaction` |
| `Married a b` | two heroes are married | `Hero.Spouse` |
| `HeroDead hero` | a hero is dead | `Hero.IsDead` |
| `ClanInKingdom clan kingdom` | a clan belongs to a kingdom | `Clan.Kingdom` |
| `SettlementOwnedBy settlement faction` | a settlement belongs to a clan or kingdom | `Settlement.OwnerClan`, `MapFaction` |
| `LostTowns kingdoms to count since` | kingdoms have lost at least `count` towns since a day | counted from `OnSettlementOwnerChangedEvent` |
| `TownCount kingdom atleast/atmost` | a kingdom holds a number of towns | `Kingdom.Settlements` |
| `RelationAtLeast a b value` / `RelationAtMost` | two heroes' relation passes a value | `Hero.GetRelation` |
| `KingdomExists` / `KingdomDestroyed` | a kingdom exists or was destroyed | `Kingdom.IsEliminated` |

## Thread types (milestone 1)

Threads push; they never force. A fate should feel like the world drifting, never like a script.

| Thread | What it does each day | How it is done (no Harmony) |
|---|---|---|
| `RelationDrift a b` | moves two heroes' relation toward what the strand needs, a little per week, with a cap | `ChangeRelationAction.ApplyRelationChangeBetweenHeroes` |
| `DecisionBias on decision target` | makes an AI choice more likely: make peace, declare war, leave or join a kingdom | the mod's own `DiplomacyModel`, which passes everything through to the model before it (`BaseModel`) and adds the bias to `GetScoreOfDeclaringPeace`, `IsPeaceSuitable`, `GetScoreOfDeclaringWar`, `GetScoreOfClanToJoinKingdom`, `GetScoreOfClanToLeaveKingdom`; registered with `CampaignGameStarter.AddModel` |
| `Matchmaking a b` | a small daily chance that the cast couple marry, while the game says they are suitable | the fate engine rolls it and calls `MarriageAction.Apply` when `MarriageModel.IsCoupleSuitableForMarriage` holds (the game's own NPC marriages pick a random clan, so a model bias alone almost never reaches one couple) |
| `Whisper` (player only) | now and then, a rumor or a companion's remark that hints at a strand, with no quest and no journal entry | a notification at first; dialogue lines later |

**Why models and not Harmony:** the game already asks these models for the scores, so a model adds the bias without patching game code. Game models stack: each new one gets the one before it as `BaseModel`. So the mod wraps the current diplomacy model instead of replacing it, and other mods' models keep working. If a thread needs a choice no model covers (which town an army besieges, where a lord travels), that thread moves to a Harmony patch, and `Bannerlord.Harmony` goes back into `SubModule.xml` with its version pinned. War bias is weaker than peace bias: the game picks a random kingdom to consider for war, so a bias toward one target only counts on the days it is picked. Details: `docs/game-api-notes.md`.

**Pull strengths (task 8).** The numbers live in `src/ThreadsOfFate/Threads/ThreadPlan.cs`.
- `RelationDrift`: once a week (counted from the day its strand became active), the relation moves `pull` points toward the thread's `toward` value (default +50), and never past it. Pull 2 is about +8 a month.
- `Matchmaking`: `pull` × 0.5% a day (pull 2 is 1% a day, about 100 days on average), only while the game finds the couple suitable.
- `DecisionBias`: adds a share of the kingdom's own decision threshold to the score: 25% (pull 1), 50% (pull 2), 100% (pull 3). Pull 3 toward peace also lets peace count as suitable early in a war. Join and leave scores have no threshold, so they get the same share of the score's own size (at least 10,000).
- A thread stops the moment its strand is woven, or when the fate ends or unravels. The game log lists the active threads and their heroes whenever the list changes.

Some strands have no thread (`the_empire_bleeds` above). The fate waits for the world to get there on its own. That keeps endings from feeling forced.

Later thread types: `TravelPull` (draw a lord's party toward a place), `SiegeTarget` (make an army more likely to besiege a town), `Encounter` (put two heroes in the same town), and ta'veren (their threads pull ×2, and strands near them count double).

## Ending actions (milestone 1)

| Action | Does | Game API |
|---|---|---|
| `CreateHero` | a new hero, optionally kin of a strand's couple, in a new or existing clan | `HeroCreator.CreateSpecialHero`, `Clan.CreateClan`, following the game's rebellion recipe |
| `CreateKingdom` | a new kingdom with a ruler, name, culture, and colors | `Campaign.Current.KingdomManager.CreateKingdom` (does the whole setup) |
| `MoveClans` | clans join a kingdom, with their towns (except those that refuse) | `ChangeKingdomAction.ApplyByJoinToKingdom` |
| `MoveSettlements` | settlements change owner (only towns the fate hands to someone else; moved clans keep theirs) | `ChangeOwnerOfSettlementAction` |
| `DestroyKingdoms` | kingdoms end, once every clan has moved out (any clan left inside is destroyed with it) | `RulingClan = null`, then `DestroyKingdomAction.Apply` |
| `ChangeRuler` | a kingdom's ruling clan changes | `ChangeRulingClanAction` |
| `DeclareWar` / `MakePeace` | between factions | `DeclareWarAction`, `MakePeaceAction` |
| `Relation` | changes a relation, by a set amount | `ChangeRelationAction` |
| `Message` | a full-screen story message with a title | an inquiry popup |

All of these names exist in the v1.5.7 game files. The order is fixed by what the game code does: create the hero and clan, found the kingdom, move clans in (each old kingdom's ruling clan last), then destroy the empty kingdoms. See `docs/game-api-notes.md`.

**How endings behave (task 10).** The code is `src/ThreadsOfFate/Engine/EndingRunner.cs`; the rules are in `Fates/EndingRules.cs`.
- Roles the ending names (`north.ruling_clan`) are fixed when the ending starts, so they still mean the old rulers after the clans have moved.
- `CreateHero` with `kin_of`: the new hero is born in the couple's home town, likes both of them (+50), and every lord sees the new hero as the average of how they see the couple. So houses that hate the wedded pair hate the emperor too.
- `CreateKingdom` with `wars_from`: the new kingdom takes over the old kingdoms' wars with everyone outside them.
- `MoveClans` with `except="clans_that_refuse"`: a clan whose leader's relation with the new ruler is -20 or lower refuses. It leaves as an independent clan and keeps its towns, since an ordinary "leave" would hand its towns to the old ruler. The old ruling clans always join, so their towns can pass to the new ruler. Mercenary clans' contracts end.
- **The player:** the player's clan is never left inside a kingdom that is about to be destroyed (that would destroy it). A vassal player joins the new kingdom. If the player rules one of the old kingdoms, that kingdom, its clans, and the player's towns are left alone.
- `DestroyKingdoms` moves out any clan still inside (as independent) before the kingdom ends, so no clan is destroyed with it.
- If an action fails, the ending stops there and says so in red, since later steps depend on earlier ones.

## Fates for vanilla Calradia

Five game-changing plots: one each of uniting, merging, conquering, a birth, and a split.

| # | Fate | The secret plot (strands) | The ending |
|---|---|---|---|
| 1 | **The Emperor Returns** | two imperial houses wed; an imperial ruler dies; the empires lose 3 towns to outsiders; then the three empires hold peace for 30 days | a new emperor, long-lost kin of both wedded houses, arrives, the Calradic Empire is founded, and the three imperial factions fold into it |
| 2 | **Two Crowns, One Throne** | the heirs of two rival royal houses marry (Vlandia and Battania, or another pair that is at war); both kingdoms make peace; both old rulers die | the two kingdoms merge under the couple; clans that hate the union break away |
| 3 | **The Great Khan** | the Khuzait take 4 imperial towns; two Khuzait clans that were rivals reach a relation of 30; the Khuzait are at war with at least two empires at once | the Khuzait ruler becomes the Great Khan: minor nomad clans join, and imperial clans in the conquered lands defect to the khan |
| 4 | **A Kingdom Born of Rebellion** | a strong clan's leader comes to hate their ruler; that clan breaks its oath; two towns rebel or fall to the clan | the clan founds its own kingdom from the towns it holds, and its friends' clans follow it |
| 5 | **The Shattering** | a large kingdom's ruler dies with a weak heir; three of its clans come to hate the new ruler; it loses a war | the kingdom splits in two: the unhappy clans and their towns form a rival kingdom under the strongest of them |

Book fates come with the Westlands (story mode). The first two:

- **The Seanchan Driven into the Sea.** Strands: the Seanchan hold three coastal cities; the Horn of Valere is found and sounded; the Dragon Reborn fights at Falme. Ending: the Heroes of the Horn appear, the Seanchan lose their mainland holdings and withdraw over the Aryth Ocean.
- **Saidin Cleansed.** Strands: the Dragon Reborn holds the Choedan Kal (the access keys); Shadar Logoth stands; a circle of channelers gathers. Ending: Shadar Logoth is destroyed, and saidin is clean. Male channelers no longer go mad, which changes the channeling system.

## Milestone 1 scope

The plan's milestone 1 was "at least one fate firing in a 30-day test campaign". With fates this big, that can't happen on its own in 30 days, so:

- Build the full system (cards, strands, threads, portents, endings, save and load) with **one fate all the way through: The Emperor Returns**.
- Add the other four Calradia fates as data once the first one works.
- The milestone check becomes:
  - in a 30-day campaign, threads run and at least one strand is woven on its own;
  - `fate.weave <strand>` and `fate.end <fate>` run The Emperor Returns through to its ending, and the Calradic Empire stands with its clans and towns;
  - save and load work in the middle of a fate.

## Debug commands (task 9)

| Command | Does |
|---|---|
| `fate.list` | lists the queue; for the active fate: card, cast roles, each strand's state, days active |
| `fate.threads` | lists active threads: hero, type, pull, strand |
| `fate.weave <fate> <strand>` | marks a strand woven now |
| `fate.end <fate>` | runs a fate's ending now |
| `fate.draw <card>` | puts a specific card first in the queue and makes it active |
| `fate.redraw` | unravels the active fate and draws a new queue of 7 |

## How it maps to the code (tasks 6 to 9)

| Piece | Type | Task |
|---|---|---|
| Card, Role, Strand, Condition, Thread, Ending classes; XML loader | plain C# | 6 |
| `FateCampaignBehavior`: deck, casting, strand checks, portents, endings, unraveling, `SyncData` | `CampaignBehaviorBase`, added in `OnGameStart` | 7 |
| Thread runner, the wrapping `DiplomacyModel`, and the `Matchmaking` roll | `CampaignBehaviorBase` + `AddModel` | 8 |
| "New fates after the seventh" option | `ICampaignOptionProvider` + `module_strings.xml` | 7 |
| Console commands | `CommandLineFunctionality` | 9 |

## Decisions from review (2026-11-30)

All questions were decided by the owner; where the owner took the recommendation, it says so.

1. **Game version.** Answered by task 2: built against the installed v1.5.7, pinned in `SubModule.xml`.
2. **XML or JSON for fate cards?** Decided: XML (recommendation taken). Bannerlord's own data is XML, and modders know it. JSON is shorter to write by hand.
3. **How much does the player see?** Decided (recommendation taken): portents when a strand is woven, plus occasional whispers, and the fate named only at its ending. The other choices: fully hidden (a total surprise), or a "Pattern" screen listing active fates (more game-like, less mysterious).
4. **How many fates in a campaign?** Decided (owner, 2026-11-29): 7 drawn, only one active at a time.
5. **Are ended fates replaced?** Decided (owner, 2026-11-29): not one by one. When all 7 are finished, 7 more can be drawn, depending on the player's settings. The setting goes on the game's own campaign options screen: the game picks up any mod class that implements `ICampaignOptionProvider`, at campaign creation and in game, with no extra mods (see `docs/game-api-notes.md`). Default: on (recommendation taken); the player can turn it off.
6. **Can the player be cast in a role?** Decided (recommendation taken): not in milestone 1. Later, yes: the player can be one of the wedded houses, or even the returning emperor, with whispers instead of decision bias, since the player makes their own choices.
7. **Who is the returning emperor?** Decided (recommendation taken): a new hero, long-lost kin of both wedded houses (their blood joined by the wedding), so the wedding strand matters. The other choice: an existing imperial lord, chosen by the Pattern.
