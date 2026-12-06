using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace TankArena.Sim.Tests
{
    /// <summary>
    /// Watches whole AI vs AI rounds for the things that make an AI look broken on screen:
    /// vibrating (flipping direction back and forth), dithering (driving a lot but going nowhere),
    /// and being stuck (asking to move but not moving).
    ///
    /// The first version of the AI was stuck in 34% of half-second windows, strafing into walls and
    /// flipping direction every tick; these tests hold the current one to far stricter limits.
    /// </summary>
    public class AiBehaviourTests
    {
        public sealed class Report
        {
            public int TankSeconds;
            public int Reversals;
            /// <summary>Reversals within 0.3 s of the previous one: actual vibrating.</summary>
            public int RapidFlips;
            public int StuckWindows;
            public int DitherWindows;
            public int Windows;
            public int Rounds;
            public int Eliminations;
            public int EnemyHits;
            public int FriendlyHits;
            public int Shots;
            public int SelfHits;
            public readonly Dictionary<string, int> ShotsByKind = new Dictionary<string, int>();
            public readonly Dictionary<string, int> EnemyHitsByKind = new Dictionary<string, int>();
            public readonly Dictionary<string, int> FriendlyHitsByKind = new Dictionary<string, int>();
            public readonly Dictionary<string, int> ReversalsByIntent = new Dictionary<string, int>();
            public readonly Dictionary<string, int> StuckByIntent = new Dictionary<string, int>();
            public readonly Dictionary<string, int> DitherByIntent = new Dictionary<string, int>();

            public float ReversalsPerTankMinute => Reversals * 60f / Math.Max(1, TankSeconds);
            public float RapidFlipsPerTankMinute => RapidFlips * 60f / Math.Max(1, TankSeconds);
            public float StuckShare => StuckWindows / (float)Math.Max(1, Windows);
            public float DitherShare => DitherWindows / (float)Math.Max(1, Windows);

            private static string Top(Dictionary<string, int> d) =>
                string.Join(", ", d.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"));

            public override string ToString() =>
                $"{Eliminations}/{Rounds} rounds ended in a fight, {Shots} shots, {EnemyHits} enemy hits, {FriendlyHits} friendly hits ({SelfHits} on itself)\n" +
                $"shots [{Top(ShotsByKind)}]  enemy hits [{Top(EnemyHitsByKind)}]  friendly hits [{Top(FriendlyHitsByKind)}]\n" +
                $"reversals: {ReversalsPerTankMinute:0.0} per tank-minute, rapid flips: {RapidFlipsPerTankMinute:0.00} per tank-minute  [{Top(ReversalsByIntent)}]\n" +
                $"stuck: {StuckShare:P1} of half-second windows  [{Top(StuckByIntent)}]\n" +
                $"dither: {DitherShare:P1} of half-second windows  [{Top(DitherByIntent)}]";
        }

        public static Report Watch(Func<World, Tank, ulong, ITankBrain> makeBrain, Func<ITankBrain, string> intentOf,
            int seeds, MatchRules rules = null, Func<ITankBrain, string> shotOf = null)
        {
            rules ??= new MatchRules();
            var report = new Report();
            const int window = 30;
            const int lag = 6;

            for (ulong seed = 1; seed <= (ulong)seeds; seed++)
            {
                var world = new World(rules, MapGenerator.Generate(seed, rules));
                int n = world.Tanks.Count;
                var brains = new ITankBrain[n];
                foreach (Tank t in world.Tanks) brains[t.Id] = makeBrain(world, t, seed);
                var inputs = new TankInput[n];
                var history = new Vec2[n, lag];
                var windowStart = new Vec2[n];
                var windowWanted = new float[n];
                var windowTravel = new float[n];
                var shellKind = new Dictionary<int, string>();
                var lastReversal = new int[n];
                for (int i = 0; i < n; i++) lastReversal[i] = -1000;

                while (!world.IsOver)
                {
                    int slot = world.Tick % lag;
                    for (int i = 0; i < n; i++)
                    {
                        Tank t = world.Tanks[i];
                        if (!t.Alive) { inputs[i] = default; continue; }
                        inputs[i] = brains[i].Think(world, t);

                        // A reversal: heading now vs a tenth of a second ago points the other way.
                        Vec2 m = inputs[i].Move, before = history[i, slot];
                        // One smooth turn trips this test for several ticks in a row, so a turn only
                        // counts once per 0.2 s; turning back again within 0.4 s is vibrating.
                        if (m.LengthSq > 0.09f && before.LengthSq > 0.09f &&
                            Vec2.Dot(m.Normalized, before.Normalized) < -0.5f &&
                            world.Tick - lastReversal[i] >= 12)
                        {
                            report.Reversals++;
                            if (world.Tick - lastReversal[i] < 24) report.RapidFlips++;
                            lastReversal[i] = world.Tick;
                            Count(report.ReversalsByIntent, intentOf(brains[i]));
                        }
                        history[i, slot] = m;
                        windowWanted[i] += m.Length;
                    }

                    world.Step(inputs);
                    foreach (Tank t in world.Tanks) if (t.Alive) windowTravel[t.Id] += Vec2.Distance(t.Pos, t.PrevPos);
                    foreach (SimEvent e in world.Events)
                    {
                        if (e.Type == SimEventType.ShellFired)
                        {
                            report.Shots++;
                            string kind = shotOf?.Invoke(brains[e.A]) ?? "?";
                            shellKind[e.ShellId] = kind;
                            Count(report.ShotsByKind, kind);
                        }
                        if (e.Type != SimEventType.TankHit) continue;
                        shellKind.TryGetValue(e.ShellId, out string hitKind);
                        if (world.Tanks[e.A].Team == world.Tanks[e.B].Team)
                        {
                            report.FriendlyHits++;
                            if (e.A == e.B) report.SelfHits++;
                            Count(report.FriendlyHitsByKind, hitKind);
                        }
                        else
                        {
                            report.EnemyHits++;
                            Count(report.EnemyHitsByKind, hitKind);
                        }
                    }

                    if (world.Tick % window == 0)
                    {
                        for (int i = 0; i < n; i++)
                        {
                            Tank t = world.Tanks[i];
                            if (t.Alive && world.Tick > window)
                            {
                                report.Windows++;
                                float net = Vec2.Distance(t.Pos, windowStart[i]);
                                bool wanted = windowWanted[i] / window > 0.5f;
                                if (wanted && net < 0.25f && windowTravel[i] < 0.4f)
                                {
                                    report.StuckWindows++;
                                    Count(report.StuckByIntent, intentOf(brains[i]));
                                }
                                else if (windowTravel[i] > 0.6f && net < windowTravel[i] * 0.3f)
                                {
                                    report.DitherWindows++;
                                    Count(report.DitherByIntent, intentOf(brains[i]));
                                }
                            }
                            windowStart[i] = t.Pos;
                            windowWanted[i] = 0f;
                            windowTravel[i] = 0f;
                        }
                    }
                    if (world.Tick % World.TickRate == 0)
                        foreach (Tank t in world.Tanks) if (t.Alive) report.TankSeconds++;
                }

                report.Rounds++;
                if (world.Time < rules.RoundTime) report.Eliminations++;
            }
            return report;
        }

        private static void Count(Dictionary<string, int> d, string key)
        {
            key ??= "?";
            d.TryGetValue(key, out int v);
            d[key] = v + 1;
        }

        private static Report WatchTactical(int seeds, MatchRules rules = null, AiSkill skill = null)
        {
            skill ??= new AiSkill();
            var boards = new Dictionary<(ulong, int), TeamBoard>();
            return Watch((world, t, seed) =>
                {
                    if (!boards.TryGetValue((seed, t.Team), out TeamBoard b)) boards[(seed, t.Team)] = b = new TeamBoard();
                    return TacticalAi.ForTank(t, seed, skill, b);
                },
                b => ((TacticalAi)b).Intent, seeds, rules, b => ((TacticalAi)b).Shot.ToString());
        }

        [Test]
        public void TacticalAi_DoesNotVibrateDitherOrStick()
        {
            Report r = WatchTactical(30);
            TestContext.WriteLine(r.ToString());

            // Measured on 2026-11-29: 2.5 rapid flips and 19 turns per tank-minute (mostly dodging
            // incoming shells), stuck 0.4%, dither 3.1%. Vibrating would be several flips a second.
            Assert.That(r.RapidFlipsPerTankMinute, Is.LessThan(4f), r.ToString());
            Assert.That(r.ReversalsPerTankMinute, Is.LessThan(25f), r.ToString());
            Assert.That(r.StuckShare, Is.LessThan(0.01f), r.ToString());
            Assert.That(r.DitherShare, Is.LessThan(0.04f), r.ToString());
            Assert.That(r.Eliminations, Is.GreaterThanOrEqualTo(r.Rounds * 7 / 10), r.ToString());
            Assert.That(r.FriendlyHits, Is.LessThanOrEqualTo(Math.Max(2, r.EnemyHits / 10)), r.ToString());
        }

        [Test]
        public void TacticalAi_GetsMovingAtTheStartOfARound()
        {
            // Spawns are out of sight of each other, so every tank starts out hunting. None of them
            // should sit at its spawn waiting for the round clock to push it.
            var rules = new MatchRules();
            int idle = 0, tanks = 0;
            var notes = new List<string>();
            for (ulong seed = 1; seed <= 30; seed++)
            {
                var world = new World(rules, MapGenerator.Generate(seed, rules));
                var boards = new[] { new TeamBoard(), new TeamBoard() };
                var ais = new TacticalAi[world.Tanks.Count];
                foreach (Tank t in world.Tanks) ais[t.Id] = TacticalAi.ForTank(t, seed, new AiSkill(), boards[t.Team]);
                var spawn = new Vec2[ais.Length];
                foreach (Tank t in world.Tanks) spawn[t.Id] = t.Pos;
                var inputs = new TankInput[ais.Length];

                for (int tick = 0; tick < 5 * World.TickRate && !world.IsOver; tick++)
                {
                    foreach (Tank t in world.Tanks) inputs[t.Id] = t.Alive ? ais[t.Id].Think(world, t) : default;
                    world.Step(inputs);
                }
                foreach (Tank t in world.Tanks)
                {
                    tanks++;
                    // Staying put is fine for a tank that is already trading shots from its spawn.
                    if (Vec2.Distance(t.Pos, spawn[t.Id]) >= 1.5f || !t.Alive || t.ShotsFired > 0) continue;
                    idle++;
                    notes.Add($"seed {seed} tank {t.Id} ({ais[t.Id].Personality.Label}) '{ais[t.Id].Intent}'");
                }
            }
            TestContext.WriteLine($"{idle}/{tanks} tanks still near spawn after 5 s: {string.Join("; ", notes)}");
            Assert.That(idle, Is.LessThanOrEqualTo(tanks / 20), string.Join("; ", notes));
        }

        [Test]
        public void TacticalAi_RandomTeamsStillFightCleanly()
        {
            // The game rolls fresh sliders for both teams every match and keeps one line-up for the
            // match, so check that combination, not just the default AI.
            var skills = new Dictionary<ulong, AiSkill[]>();
            var lineups = new Dictionary<ulong, Lineup>();
            var boards = new Dictionary<(ulong, int), TeamBoard>();
            Report r = Watch((world, t, seed) =>
                {
                    if (!skills.TryGetValue(seed, out AiSkill[] s))
                    {
                        var rng = new Rng(Rng.Derive(seed, 78));
                        skills[seed] = s = new[] { AiSkill.Roll(rng), AiSkill.Roll(rng) };
                        lineups[seed] = new Lineup(Rng.Derive(seed, 77));
                    }
                    if (!boards.TryGetValue((seed, t.Team), out TeamBoard b)) boards[(seed, t.Team)] = b = new TeamBoard();
                    return new TacticalAi(s[t.Team], lineups[seed].Get(t.Team, t.Slot), Rng.Derive(seed, 1000UL + (ulong)t.Id), b);
                },
                b => ((TacticalAi)b).Intent, 30, null, b => ((TacticalAi)b).Shot.ToString());
            TestContext.WriteLine(r.ToString());

            Assert.That(r.RapidFlipsPerTankMinute, Is.LessThan(5f), r.ToString());
            Assert.That(r.StuckShare, Is.LessThan(0.01f), r.ToString());
            Assert.That(r.DitherShare, Is.LessThan(0.045f), r.ToString());
            Assert.That(r.Eliminations, Is.GreaterThanOrEqualTo(r.Rounds * 7 / 10), r.ToString());
            Assert.That(r.FriendlyHits, Is.LessThanOrEqualTo(Math.Max(3, r.EnemyHits / 8)), r.ToString());
        }

        [Test]
        public void TacticalAi_HoldsUpIn4v4()
        {
            Report r = WatchTactical(15, new MatchRules { TanksPerTeam = 4 });
            TestContext.WriteLine(r.ToString());

            Assert.That(r.RapidFlipsPerTankMinute, Is.LessThan(5f), r.ToString());
            Assert.That(r.StuckShare, Is.LessThan(0.01f), r.ToString());
            Assert.That(r.DitherShare, Is.LessThan(0.045f), r.ToString());
            Assert.That(r.ReversalsPerTankMinute, Is.LessThan(30f), r.ToString());
            Assert.That(r.Eliminations, Is.GreaterThanOrEqualTo(r.Rounds * 7 / 10), r.ToString());
            Assert.That(r.FriendlyHits, Is.LessThanOrEqualTo(Math.Max(2, r.EnemyHits / 10)), r.ToString());
        }
    }
}
