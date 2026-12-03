/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Staging;
using Xunit;

namespace MechJebLibTest.StagingTests
{
    public class PayloadFairingsTests
    {
        private static FairingCandidate Candidate(uint craftID, uint parentId, string name, int stage,
            FairingKind kind = FairingKind.Decoupler, bool interstage = false) =>
            new FairingCandidate(PayloadFairings.Key(craftID, name), parentId, name, stage, kind, interstage);

        [Fact]
        public void AStockFairingCappedWithANoseIsGuessed() => Assert.True(PayloadFairings.Guess(FairingKind.Stock, false));

        [Fact]
        public void AStockFairingClosedOntoAPartAboveIsNotGuessed() => Assert.False(PayloadFairings.Guess(FairingKind.Stock, true));

        [Fact]
        public void AProceduralFairingOnAPayloadBaseIsGuessed() => Assert.True(PayloadFairings.Guess(FairingKind.Procedural, false));

        [Fact]
        public void AProceduralFairingOnAnAdapterBaseIsNotGuessed() => Assert.False(PayloadFairings.Guess(FairingKind.Procedural, true));

        // an RSB payload fairing half, radially on the tank: it carries nothing
        [Fact]
        public void AFairingDecouplerThatCarriesNothingIsGuessed() => Assert.True(PayloadFairings.Guess(FairingKind.Decoupler, false));

        // a fairing adapter, or a stack decoupler named a fairing, in a rocket built from the top down: the stack below hangs from it
        [Fact]
        public void AFairingDecouplerThatCarriesPartsIsNotGuessed() => Assert.False(PayloadFairings.Guess(FairingKind.Decoupler, true));

        // a mod's shroud halves, or a decoupler left with nothing on it: the player picks it
        [Fact]
        public void ADecouplerThatSaysNothingOfAFairingIsNeverGuessed() => Assert.False(PayloadFairings.Guess(FairingKind.PlainDecoupler, false));

        [Fact]
        public void ADecouplerThatCarriesPartsDropsThem()
        {
            Assert.True(PayloadFairings.DropsOtherParts(FairingKind.Decoupler, true));
            Assert.True(PayloadFairings.DropsOtherParts(FairingKind.PlainDecoupler, true));
        }

        [Fact]
        public void AFairingDropsNoOtherPart()
        {
            Assert.False(PayloadFairings.DropsOtherParts(FairingKind.Decoupler, false));
            Assert.False(PayloadFairings.DropsOtherParts(FairingKind.PlainDecoupler, false));
            Assert.False(PayloadFairings.DropsOtherParts(FairingKind.Stock, true));
            Assert.False(PayloadFairings.DropsOtherParts(FairingKind.Procedural, true));
        }

        private static bool Offered(bool omni, bool releasesItself, bool isFairingBase, bool carriesParts, string name, string title, string tags,
            out FairingKind kind) =>
            PayloadFairings.DecouplerCandidate(omni, releasesItself, isFairingBase, carriesParts, name, title, tags, out kind);

        [Fact]
        public void APanelTitledAFairingIsOffered()
        {
            Assert.True(Offered(false, true, false, false, "rn.r7.soyuz.fairing", "Soyuz Payload Fairing", "", out FairingKind kind));
            Assert.Equal(FairingKind.Decoupler, kind);
        }

        // RO retitles RSB's payload fairings ("Atlas V 500 Series SPLF"), and keeps "fairing" and "plf" in the tags
        [Fact]
        public void APanelWhoseTagsSayFairingIsOffered()
        {
            Assert.True(Offered(false, true, false, false, "RSB.Atlas500", "Atlas V 500 Series", "?rsb ?clamshell fairing shroud", out FairingKind kind));
            Assert.Equal(FairingKind.Decoupler, kind);
        }

        [Fact]
        public void APanelNamedAPlfIsOffered()
        {
            Assert.True(Offered(false, true, false, false, "RSB.PLF.Atlas400", "Atlas V 400", "", out FairingKind kind));
            Assert.Equal(FairingKind.Decoupler, kind);
        }

        // a mod's shroud halves that never say "fairing": offered, so that the player can pick them
        [Fact]
        public void ADecouplerThatCarriesNothingIsOfferedWhateverItsName()
        {
            Assert.True(Offered(false, true, false, false, "acme.shroud.half", "Payload Shroud", "", out FairingKind kind));
            Assert.Equal(FairingKind.PlainDecoupler, kind);
        }

        // a stack or radial decoupler in a rocket built from the top down releases itself with the stack or booster below it
        [Fact]
        public void ADecouplerThatCarriesPartsAndSaysNothingOfAFairingIsNotOffered() =>
            Assert.False(Offered(false, true, false, true, "Decoupler.1", "TD-12 Decoupler", "separator stage", out _));

        [Fact]
        public void AnAdapterNamedAFairingIsOfferedThoughItCarriesParts()
        {
            Assert.True(Offered(false, true, false, true, "TE.F9.Fairing.Adapter", "Falcon 9 Fairing Adapter", "", out FairingKind kind));
            Assert.Equal(FairingKind.Decoupler, kind);
        }

        [Fact]
        public void AnOmniDecouplerIsNotOffered() =>
            Assert.False(Offered(true, true, false, false, "fairingSeparator", "Fairing Separator", "", out _));

        // in a rocket built from the bottom up, a stack decoupler releases the part above it
        [Fact]
        public void ADecouplerThatReleasesAnotherPartIsNotOffered() =>
            Assert.False(Offered(false, false, false, false, "TE.F9.Fairing.Adapter", "Falcon 9 Fairing Adapter", "", out _));

        [Fact]
        public void AProceduralFairingBaseIsNotOffered() =>
            Assert.False(Offered(false, true, true, false, "KzResizableFairingBase", "Fairing Base", "", out _));

        [Fact]
        public void ShroudAloneIsNoFairing() => Assert.False(PayloadFairings.NamesAFairing("restock-engineplate-25-1", "Engine Plate", "shroud"));

        [Fact]
        public void TheHalvesOfAFairingAreOneRow()
        {
            var candidates = new List<FairingCandidate> { Candidate(10, 1, "RSB.PLF.Atlas500", 3), Candidate(11, 1, "RSB.PLF.Atlas500", 3) };

            List<List<int>> groups = PayloadFairings.Group(candidates);

            Assert.Single(groups);
            Assert.Equal(new[] { 0, 1 }, groups[0]);
        }

        [Fact]
        public void PartsOnAnotherParentAreAnotherRow()
        {
            var candidates = new List<FairingCandidate> { Candidate(10, 1, "KzProcFairingSide1", 3), Candidate(11, 2, "KzProcFairingSide1", 3) };

            Assert.Equal(2, PayloadFairings.Group(candidates).Count);
        }

        // one half has a part hanging from it: its row isn't guessed and drops parts, whichever half comes first
        [Fact]
        public void AHalfThatCarriesPartsIsAnotherRow()
        {
            var candidates = new List<FairingCandidate>
            {
                Candidate(10, 1, "RSB.PLF.Atlas500", 3), Candidate(11, 1, "RSB.PLF.Atlas500", 3, FairingKind.Decoupler, true)
            };

            Assert.Equal(2, PayloadFairings.Group(candidates).Count);
        }

        [Fact]
        public void PartsInAnotherStageAreAnotherRow()
        {
            var candidates = new List<FairingCandidate> { Candidate(10, 1, "KzProcFairingSide1", 3), Candidate(11, 1, "KzProcFairingSide1", 2) };

            Assert.Equal(2, PayloadFairings.Group(candidates).Count);
        }

        [Fact]
        public void RowsComeInTheOrderTheStagesFire()
        {
            var candidates = new List<FairingCandidate>
            {
                Candidate(10, 1, "KzProcFairingSide1", 1), Candidate(20, 2, "fairingSize2", 4), Candidate(30, 3, "fairingSize1", 1)
            };

            List<List<int>> groups = PayloadFairings.Group(candidates);

            Assert.Equal(new[] { 1, 0, 2 }, new[] { groups[0][0], groups[1][0], groups[2][0] });
        }

        [Fact]
        public void ADecisionBeatsTheGuess()
        {
            var choice = new PayloadFairingChoice();
            string key = PayloadFairings.Key(10, "fairingSize2");

            choice.Choose(key, false);

            Assert.False(choice.IsChosen(key, FairingKind.Stock, false));
        }

        [Fact]
        public void APartWithNoDecisionIsGuessed()
        {
            var choice = new PayloadFairingChoice();
            choice.Choose(PayloadFairings.Key(10, "fairingSize2"), false);

            Assert.True(choice.IsChosen(PayloadFairings.Key(11, "fairingSize2"), FairingKind.Stock, false));
        }

        [Fact]
        public void ClearGuessesAgain()
        {
            var choice = new PayloadFairingChoice();
            string key = PayloadFairings.Key(10, "RSB.PLF.Atlas500");
            choice.Choose(key, false);

            choice.Clear();

            Assert.True(choice.IsChosen(key, FairingKind.Decoupler, false));
            Assert.False(choice.HasDecision(key));
        }

        // the symmetry changed in the editor: the new half comes first, its sibling keeps the player's decision
        [Fact]
        public void APartAddedToADecidedFairingTakesItsDecision()
        {
            var choice = new PayloadFairingChoice();
            choice.Choose(PayloadFairings.Key(10, "KzProcFairingSide1"), false);

            Assert.False(choice.IsChosen(new[] { PayloadFairings.Key(12, "KzProcFairingSide1"), PayloadFairings.Key(10, "KzProcFairingSide1") },
                FairingKind.Procedural, false));
        }

        [Fact]
        public void AFairingNobodyDecidedOnIsGuessed()
        {
            var choice = new PayloadFairingChoice();
            choice.Choose(PayloadFairings.Key(30, "fairingSize1"), false);

            Assert.True(choice.IsChosen(new[] { PayloadFairings.Key(10, "RSB.PLF.Atlas500"), PayloadFairings.Key(11, "RSB.PLF.Atlas500") },
                FairingKind.Decoupler, false));
        }

        // a craftID from another design saved under the same vessel name
        [Fact]
        public void TheSameCraftIDOnAnotherPartTakesNoDecision()
        {
            var choice = new PayloadFairingChoice();
            choice.Choose(PayloadFairings.Key(10, "RSB.PLF.Atlas500"), true);

            Assert.False(choice.HasDecision(PayloadFairings.Key(10, "Decoupler.1")));
        }

        [Fact]
        public void DecisionsRoundTrip()
        {
            var saved = new PayloadFairingChoice();
            saved.Choose(PayloadFairings.Key(4294477394, "fairingSize2"), false);
            saved.Choose(PayloadFairings.Key(4294465114, "RSB.PLF.Atlas500"), true);

            var loaded = new PayloadFairingChoice();
            loaded.Load(saved.Entries());

            Assert.Equal(2, loaded.Count);
            Assert.False(loaded.IsChosen(PayloadFairings.Key(4294477394, "fairingSize2"), FairingKind.Stock, false));
            Assert.True(loaded.IsChosen(PayloadFairings.Key(4294465114, "RSB.PLF.Atlas500"), FairingKind.Decoupler, false));
        }

        [Fact]
        public void LoadReplacesTheDecisionsAndSkipsBadLines()
        {
            var choice = new PayloadFairingChoice();
            choice.Choose(PayloadFairings.Key(1, "old"), true);

            choice.Load(new[] { "10:fairingSize2,True", "no decision here", ",True", "11:x,maybe" });

            Assert.Equal(1, choice.Count);
            Assert.True(choice.HasDecision("10:fairingSize2"));
        }

        [Fact]
        public void EntriesAreOrderedByKey()
        {
            var choice = new PayloadFairingChoice();
            choice.Choose("b", true);
            choice.Choose("a", false);

            Assert.Equal(new[] { "a,False", "b,True" }, choice.Entries());
        }
    }
}
