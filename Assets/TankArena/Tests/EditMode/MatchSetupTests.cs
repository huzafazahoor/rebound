using System.Collections.Generic;
using NUnit.Framework;

namespace TankArena.Sim.Tests
{
    /// <summary>Line-ups, random team AI, staged round settings and match stats.</summary>
    public class MatchSetupTests
    {
        [Test]
        public void Lineup_NeverRepeatsACallsignAndReplaysFromItsSeed()
        {
            for (ulong seed = 1; seed <= 50; seed++)
            {
                var a = new Lineup(seed);
                var b = new Lineup(seed);
                var names = new HashSet<string>();
                for (int team = 0; team < 2; team++)
                for (int slot = 0; slot < Lineup.MaxPerTeam; slot++)
                {
                    Assert.That(names.Add(a.Get(team, slot).Callsign), Is.True, $"seed {seed}: {a.Get(team, slot).Callsign} used twice");
                    Assert.That(b.Get(team, slot).Callsign, Is.EqualTo(a.Get(team, slot).Callsign));
                    Assert.That(b.Get(team, slot).Kind, Is.EqualTo(a.Get(team, slot).Kind));
                }
            }
        }

        [Test]
        public void AiSkillRoll_StaysPlayableAndVaries()
        {
            var rng = new Rng(7);
            var words = new HashSet<string>();
            for (int i = 0; i < 200; i++)
            {
                AiSkill s = AiSkill.Roll(rng);
                Assert.That(s.Accuracy, Is.InRange(0.55f, 0.95f));
                Assert.That(s.Aggression, Is.InRange(0.2f, 0.9f));
                Assert.That(s.ReactionTime, Is.InRange(AiSkill.MinReaction, AiSkill.MaxReaction));
                words.Add(s.Describe());
            }
            Assert.That(words.Count, Is.GreaterThan(10), "team styles should differ from match to match");
            Assert.That(new AiSkill().Describe(), Is.EqualTo("Balanced"));
        }

        [Test]
        public void RoundSettings_WaitForTheNextRound()
        {
            var live = new MatchRules();
            var staged = live.Clone();
            staged.TanksPerTeam = 4;
            staged.MaxHp = 5;
            staged.ShellSpeed = 20f;   // a live setting: not part of the round settings

            Assert.That(live.RoundSettingsDiffer(staged), Is.True);
            live.ApplyRoundSettings(staged);
            Assert.That(live.TanksPerTeam, Is.EqualTo(4));
            Assert.That(live.MaxHp, Is.EqualTo(5));
            Assert.That(live.ShellSpeed, Is.EqualTo(new MatchRules().ShellSpeed));
            Assert.That(live.RoundSettingsDiffer(staged), Is.False);
        }

        [Test]
        public void MatchStats_AddUpToTheWorldsOwnCounters()
        {
            var rules = new MatchRules();
            var stats = new MatchStats();
            int worldShots = 0, worldHits = 0, worldKills = 0, deaths = 0;

            for (ulong seed = 1; seed <= 4; seed++)
            {
                var world = new World(rules, MapGenerator.Generate(seed, rules));
                var lineup = new Lineup(seed);
                var brains = new ITankBrain[world.Tanks.Count];
                var skill = new AiSkill();
                foreach (Tank t in world.Tanks)
                    brains[t.Id] = new TacticalAi(skill, lineup.Get(t.Team, t.Slot), Rng.Derive(seed, (ulong)t.Id));

                stats.BeginRound(world);
                var inputs = new TankInput[world.Tanks.Count];
                for (int tick = 0; tick < 60 * 90 && !world.IsOver; tick++)
                {
                    foreach (Tank t in world.Tanks) inputs[t.Id] = t.Alive ? brains[t.Id].Think(world, t) : default;
                    world.Step(inputs);
                    foreach (SimEvent e in world.Events) stats.Observe(e);
                }
                foreach (Tank t in world.Tanks)
                {
                    worldShots += t.ShotsFired;
                    worldHits += t.Hits;
                    worldKills += t.Kills;
                    if (!t.Alive) deaths++;
                }
            }

            int shots = 0, hits = 0, kills = 0, died = 0, bank = 0;
            for (int team = 0; team < 2; team++)
            for (int slot = 0; slot < rules.TanksPerTeam; slot++)
            {
                TankStats s = stats.Get(team, slot);
                Assert.That(s.RoundsPlayed, Is.EqualTo(4));
                Assert.That(s.BankHits, Is.LessThanOrEqualTo(s.Hits));
                shots += s.Shots; hits += s.Hits; kills += s.Kills; died += s.Deaths; bank += s.BankHits;
            }
            Assert.That(shots, Is.EqualTo(worldShots));
            Assert.That(hits, Is.EqualTo(worldHits));
            Assert.That(kills, Is.EqualTo(worldKills));
            Assert.That(died, Is.EqualTo(deaths));
            Assert.That(shots, Is.GreaterThan(0));
            Assert.That(stats.Mvp(rules.TanksPerTeam), Is.Not.Null);
            TestContext.WriteLine($"4 rounds: {shots} shots, {hits} hits ({bank} off a wall), {kills} kills");
        }
    }
}
