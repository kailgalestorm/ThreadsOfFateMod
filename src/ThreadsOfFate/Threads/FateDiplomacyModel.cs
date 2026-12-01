using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.BarterSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.LogEntries;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace ThreadsOfFate.Threads
{
    /// <summary>DecisionBias threads. Wraps the diplomacy model registered before it (the game's, or another mod's):
    /// every member passes straight through to BaseModel, and only the war, peace, and join/leave scores get the
    /// active threads' bias added (docs/game-api-notes.md, "Game models stack").</summary>
    public sealed class FateDiplomacyModel : DiplomacyModel
    {
        private readonly DecisionBiasTable _bias;

        public FateDiplomacyModel(DecisionBiasTable bias) { _bias = bias; }

        // ---------- the biased members ----------

        private float PeaceBias(IFaction from, IFaction to)
        {
            var pull = _bias.Pull("make_peace", from?.StringId, to?.StringId);
            return pull == 0 ? 0f : ThreadPlan.BiasShare(pull) * Math.Abs(BaseModel.GetDecisionMakingThreshold(from));
        }

        private float WarBias(IFaction from, IFaction to)
        {
            var pull = _bias.Pull("declare_war", from?.StringId, to?.StringId);
            // The war proposal compares the score with the target's threshold (KingdomDecisionProposalBehavior).
            return pull == 0 ? 0f : ThreadPlan.BiasShare(pull) * Math.Abs(BaseModel.GetDecisionMakingThreshold(to));
        }

        /// <summary>Join and leave scores have no threshold to scale by, so the bias is a share of the score's own size,
        /// with a floor so a score near zero still moves.</summary>
        private static float ClanBias(int pull, float baseScore) =>
            pull == 0 ? 0f : ThreadPlan.BiasShare(pull) * Math.Max(Math.Abs(baseScore), 10000f);

        public override float GetScoreOfDeclaringPeace(IFaction factionDeclaresPeace, IFaction factionDeclaredPeace) =>
            BaseModel.GetScoreOfDeclaringPeace(factionDeclaresPeace, factionDeclaredPeace) + PeaceBias(factionDeclaresPeace, factionDeclaredPeace);

        public override float GetScoreOfDeclaringPeaceForClan(IFaction factionDeclaresPeace, IFaction factionDeclaredPeace, Clan evaluatingClan, out TextObject reason, bool includeReason = false) =>
            BaseModel.GetScoreOfDeclaringPeaceForClan(factionDeclaresPeace, factionDeclaredPeace, evaluatingClan, out reason, includeReason) + PeaceBias(factionDeclaresPeace, factionDeclaredPeace);

        public override bool IsPeaceSuitable(IFaction factionDeclaresPeace, IFaction factionDeclaredPeace)
        {
            if (BaseModel.IsPeaceSuitable(factionDeclaresPeace, factionDeclaredPeace)) return true;
            if (factionDeclaresPeace == null || factionDeclaredPeace == null || factionDeclaresPeace.IsEliminated || factionDeclaredPeace.IsEliminated) return false;
            return ThreadPlan.OverridesPeaceSuitability(_bias.Pull("make_peace", factionDeclaresPeace.StringId, factionDeclaredPeace.StringId));
        }

        public override float GetScoreOfDeclaringWar(IFaction factionDeclaresWar, IFaction factionDeclaredWar, Clan evaluatingClan, out TextObject reason, bool includeReason = false) =>
            BaseModel.GetScoreOfDeclaringWar(factionDeclaresWar, factionDeclaredWar, evaluatingClan, out reason, includeReason) + WarBias(factionDeclaresWar, factionDeclaredWar);

        public override float GetScoreOfClanToJoinKingdom(Clan clan, Kingdom kingdom)
        {
            var score = BaseModel.GetScoreOfClanToJoinKingdom(clan, kingdom);
            return score + ClanBias(_bias.Pull("join_kingdom", clan?.StringId, kingdom?.StringId), score);
        }

        public override float GetScoreOfClanToLeaveKingdom(Clan clan, Kingdom kingdom)
        {
            var score = BaseModel.GetScoreOfClanToLeaveKingdom(clan, kingdom);
            return score + ClanBias(_bias.Pull("leave_kingdom", clan?.StringId, kingdom?.StringId), score);
        }

        // ---------- everything else passes through ----------

        public override int MaxRelationLimit => BaseModel.MaxRelationLimit;
        public override int MinRelationLimit => BaseModel.MinRelationLimit;
        public override int MaxNeutralRelationLimit => BaseModel.MaxNeutralRelationLimit;
        public override int MinNeutralRelationLimit => BaseModel.MinNeutralRelationLimit;
        public override int MinimumRelationWithConversationCharacterToJoinKingdom => BaseModel.MinimumRelationWithConversationCharacterToJoinKingdom;
        public override int GiftingTownRelationshipBonus => BaseModel.GiftingTownRelationshipBonus;
        public override int GiftingCastleRelationshipBonus => BaseModel.GiftingCastleRelationshipBonus;
        public override float WarDeclarationScorePenaltyAgainstTradePartners => BaseModel.WarDeclarationScorePenaltyAgainstTradePartners;

        public override float GetStrengthThresholdForNonMutualWarsToBeIgnoredToJoinKingdom(Kingdom kingdomToJoin) => BaseModel.GetStrengthThresholdForNonMutualWarsToBeIgnoredToJoinKingdom(kingdomToJoin);
        public override int GetEffectiveRelationChange(Hero originalHero, Hero originalGainedRelationWith, int relationChange) => BaseModel.GetEffectiveRelationChange(originalHero, originalGainedRelationWith, relationChange);
        public override int GetInfluenceAwardForSettlementCapturer(Settlement settlement) => BaseModel.GetInfluenceAwardForSettlementCapturer(settlement);
        public override float GetHourlyInfluenceAwardForRaidingEnemyVillage(MobileParty mobileParty) => BaseModel.GetHourlyInfluenceAwardForRaidingEnemyVillage(mobileParty);
        public override float GetHourlyInfluenceAwardForBesiegingEnemyFortification(MobileParty mobileParty) => BaseModel.GetHourlyInfluenceAwardForBesiegingEnemyFortification(mobileParty);
        public override float GetHourlyInfluenceAwardForBeingArmyMember(MobileParty mobileParty) => BaseModel.GetHourlyInfluenceAwardForBeingArmyMember(mobileParty);
        public override float GetScoreOfKingdomToGetClan(Kingdom kingdom, Clan clan) => BaseModel.GetScoreOfKingdomToGetClan(kingdom, clan);
        public override float GetScoreOfKingdomToSackClan(Kingdom kingdom, Clan clan) => BaseModel.GetScoreOfKingdomToSackClan(kingdom, clan);
        public override float GetScoreOfMercenaryToJoinKingdom(Clan clan, Kingdom kingdom) => BaseModel.GetScoreOfMercenaryToJoinKingdom(clan, kingdom);
        public override float GetScoreOfMercenaryToLeaveKingdom(Clan clan, Kingdom kingdom) => BaseModel.GetScoreOfMercenaryToLeaveKingdom(clan, kingdom);
        public override float GetScoreOfKingdomToHireMercenary(Kingdom kingdom, Clan mercenaryClan) => BaseModel.GetScoreOfKingdomToHireMercenary(kingdom, mercenaryClan);
        public override float GetScoreOfKingdomToSackMercenary(Kingdom kingdom, Clan mercenaryClan) => BaseModel.GetScoreOfKingdomToSackMercenary(kingdom, mercenaryClan);
        public override ExplainedNumber GetWarProgressScore(IFaction factionDeclaresWar, IFaction factionDeclaredWar, bool includeDescriptions = false) => BaseModel.GetWarProgressScore(factionDeclaresWar, factionDeclaredWar, includeDescriptions);
        public override float GetScoreOfLettingPartyGo(MobileParty party, MobileParty partyToLetGo) => BaseModel.GetScoreOfLettingPartyGo(party, partyToLetGo);
        public override float GetValueOfHeroForFaction(Hero examinedHero, IFaction targetFaction, bool forMarriage = false) => BaseModel.GetValueOfHeroForFaction(examinedHero, targetFaction, forMarriage);
        public override int GetRelationCostOfExpellingClanFromKingdom() => BaseModel.GetRelationCostOfExpellingClanFromKingdom();
        public override int GetInfluenceCostOfSupportingClan() => BaseModel.GetInfluenceCostOfSupportingClan();
        public override int GetInfluenceCostOfExpellingClan(Clan proposingClan) => BaseModel.GetInfluenceCostOfExpellingClan(proposingClan);
        public override int GetInfluenceCostOfProposingPeace(Clan proposingClan) => BaseModel.GetInfluenceCostOfProposingPeace(proposingClan);
        public override int GetInfluenceCostOfProposingWar(Clan proposingClan) => BaseModel.GetInfluenceCostOfProposingWar(proposingClan);
        public override int GetInfluenceValueOfSupportingClan() => BaseModel.GetInfluenceValueOfSupportingClan();
        public override int GetRelationValueOfSupportingClan() => BaseModel.GetRelationValueOfSupportingClan();
        public override int GetInfluenceCostOfAnnexation(Clan proposingClan) => BaseModel.GetInfluenceCostOfAnnexation(proposingClan);
        public override int GetInfluenceCostOfChangingLeaderOfArmy() => BaseModel.GetInfluenceCostOfChangingLeaderOfArmy();
        public override int GetInfluenceCostOfDisbandingArmy() => BaseModel.GetInfluenceCostOfDisbandingArmy();
        public override int GetRelationCostOfDisbandingArmy(bool isLeaderParty) => BaseModel.GetRelationCostOfDisbandingArmy(isLeaderParty);
        public override int GetInfluenceCostOfPolicyProposalAndDisavowal(Clan proposingClan) => BaseModel.GetInfluenceCostOfPolicyProposalAndDisavowal(proposingClan);
        public override int GetInfluenceCostOfAbandoningArmy() => BaseModel.GetInfluenceCostOfAbandoningArmy();
        public override int GetEffectiveRelation(Hero hero, Hero hero1) => BaseModel.GetEffectiveRelation(hero, hero1);
        public override int GetBaseRelation(Hero hero, Hero hero1) => BaseModel.GetBaseRelation(hero, hero1);
        public override void GetHeroesForEffectiveRelation(Hero hero1, Hero hero2, out Hero effectiveHero1, out Hero effectiveHero2) => BaseModel.GetHeroesForEffectiveRelation(hero1, hero2, out effectiveHero1, out effectiveHero2);
        public override int GetRelationChangeAfterClanLeaderIsDead(Hero deadLeader, Hero relationHero) => BaseModel.GetRelationChangeAfterClanLeaderIsDead(deadLeader, relationHero);
        public override int GetRelationChangeAfterVotingInSettlementOwnerPreliminaryDecision(Hero supporter, bool hasHeroVotedAgainstOwner) => BaseModel.GetRelationChangeAfterVotingInSettlementOwnerPreliminaryDecision(supporter, hasHeroVotedAgainstOwner);
        public override float GetClanStrength(Clan clan) => BaseModel.GetClanStrength(clan);
        public override float GetHeroCommandingStrengthForClan(Hero hero) => BaseModel.GetHeroCommandingStrengthForClan(hero);
        public override float GetHeroGoverningStrengthForClan(Hero hero) => BaseModel.GetHeroGoverningStrengthForClan(hero);
        public override uint GetNotificationColor(ChatNotificationType notificationType) => BaseModel.GetNotificationColor(notificationType);
        public override int GetDailyTributeToPay(Clan factionToPay, Clan factionToReceive, out int tributeDurationInDays) => BaseModel.GetDailyTributeToPay(factionToPay, factionToReceive, out tributeDurationInDays);
        public override float GetDecisionMakingThreshold(IFaction consideringFaction) => BaseModel.GetDecisionMakingThreshold(consideringFaction);
        public override float GetValueOfSettlementsForFaction(IFaction faction) => BaseModel.GetValueOfSettlementsForFaction(faction);
        public override bool CanSettlementBeGifted(Settlement settlement) => BaseModel.CanSettlementBeGifted(settlement);
        public override bool IsClanEligibleToBecomeRuler(Clan clan) => BaseModel.IsClanEligibleToBecomeRuler(clan);
        public override IEnumerable<BarterGroup> GetBarterGroups() => BaseModel.GetBarterGroups();
        public override int GetCharmExperienceFromRelationGain(Hero hero, float relationChange, ChangeRelationAction.ChangeRelationDetail detail) => BaseModel.GetCharmExperienceFromRelationGain(hero, relationChange, detail);
        public override float DenarsToInfluence() => BaseModel.DenarsToInfluence();
        public override DiplomacyStance? GetShallowDiplomaticStance(IFaction faction1, IFaction faction2) => BaseModel.GetShallowDiplomaticStance(faction1, faction2);
        public override DiplomacyStance GetDefaultDiplomaticStance(IFaction faction1, IFaction faction2) => BaseModel.GetDefaultDiplomaticStance(faction1, faction2);
        public override bool IsAtConstantWar(IFaction faction1, IFaction faction2) => BaseModel.IsAtConstantWar(faction1, faction2);
    }
}
