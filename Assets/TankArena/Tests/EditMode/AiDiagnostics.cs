using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

namespace TankArena.Sim.Tests
{
    /// <summary>Not a pass/fail test: prints the story behind the first few self-hits, for debugging the AI.</summary>
    public class AiDiagnostics
    {
        private sealed class Fired
        {
            public int Tick;
            public string Kind;
            public string Intent;
            public Vec2 Pos, Vel;
            public float Turret;
            public int Bounces;
            public List<Vec2> OwnerTrack = new List<Vec2>();
            public List<Vec2> ShellTrack = new List<Vec2>();
        }

        [Test, Explicit("diagnostic")]
        public void PrintSelfHits()
        {
            var rules = new MatchRules();
            var sb = new StringBuilder();
            int printed = 0;

            for (ulong seed = 1; seed <= 30 && printed < 6; seed++)
            {
                var world = new World(rules, MapGenerator.Generate(seed, rules));
                var boards = new[] { new TeamBoard(), new TeamBoard() };
                var ais = new TacticalAi[world.Tanks.Count];
                foreach (Tank t in world.Tanks) ais[t.Id] = TacticalAi.ForTank(t, seed, new AiSkill(), boards[t.Team]);
                var inputs = new TankInput[ais.Length];
                var fired = new Dictionary<int, Fired>();

                while (!world.IsOver && printed < 6)
                {
                    foreach (Tank t in world.Tanks) inputs[t.Id] = t.Alive ? ais[t.Id].Think(world, t) : default;
                    world.Step(inputs);

                    foreach (Shell s in world.Shells)
                        if (fired.TryGetValue(s.Id, out Fired f))
                        {
                            f.ShellTrack.Add(s.Pos);
                            f.OwnerTrack.Add(world.Tanks[s.OwnerId].Pos);
                        }

                    foreach (SimEvent e in world.Events)
                    {
                        if (e.Type == SimEventType.ShellFired)
                        {
                            Tank t = world.Tanks[e.A];
                            fired[e.ShellId] = new Fired
                            {
                                Tick = world.Tick, Kind = ais[t.Id].Shot.ToString(), Intent = ais[t.Id].Intent,
                                Pos = t.PrevPos, Vel = t.Velocity, Turret = t.TurretAngle, Bounces = rules.ShellBounces,
                            };
                        }
                        if (e.Type == SimEventType.TankHit && e.A == e.B && fired.TryGetValue(e.ShellId, out Fired h))
                        {
                            printed++;
                            sb.AppendLine($"seed {seed}: tank {e.A} ({ais[e.A].Personality.Label}) hit itself at tick {world.Tick}, " +
                                          $"{(world.Tick - h.Tick) / 60f:0.00}s after firing a {h.Kind} shot while '{h.Intent}'");
                            sb.AppendLine($"  fired from {h.Pos} vel {h.Vel} turret {h.Turret:0.000} rad");
                            var path = ShotPredictor.Trace(world.Arena.Map, h.Pos, h.Turret, h.Bounces, 24f, new ShotPath());
                            sb.Append("  predicted path:");
                            for (int i = 0; i < path.Count; i++) sb.Append($" {path.Points[i]}");
                            sb.AppendLine($" stop={path.Stop}");
                            sb.Append("  owner track (every 6 ticks):");
                            for (int i = 0; i < h.OwnerTrack.Count; i += 6) sb.Append($" {h.OwnerTrack[i]}");
                            sb.AppendLine();
                            sb.Append("  shell track (every 6 ticks):");
                            for (int i = 0; i < h.ShellTrack.Count; i += 6) sb.Append($" {h.ShellTrack[i]}");
                            sb.AppendLine();
                            sb.AppendLine($"  hit at {e.Pos}; owner intent now '{ais[e.A].Intent}'");
                        }
                    }
                }
            }
            TestContext.WriteLine(sb.ToString());
            Assert.Pass(sb.ToString());
        }
    }
}
