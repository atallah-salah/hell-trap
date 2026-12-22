using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Tiptoe;
using V = System.Numerics.Vector2;
class Auto
{
    static void Wait(Session g, float seconds) { for (int i = 0; i < seconds * 30 && g.outcome == 0; i++) g.Tick(1f / 30); }
    public static void Play(Campaign c)
    {
        var rng = new Random(110);
        foreach (var l in c.levels)
        {
            int n;
            for (n = 0; n < 120; n++)
            {
                var g = new Session(l); g.quiet = true;
                Wait(g, n % 10);
                var order = g.tasks.OrderBy(t => rng.Next()).Take(l.required).ToArray();
                foreach (var t in order)
                {
                    if (!t.found)
                    {
                        var s = l.hotspots.First(p => p.type == "?" && p.contains.Contains(t.id));
                        g.Go(s.Pos, s); while (g.target != null && g.outcome == 0) g.Tick(.03f);
                    }
                    if (g.outcome != 0) break;
                    g.Go(t.Pos, t); while (g.target != null && g.outcome == 0) g.Tick(.03f);
                    if (g.outcome != 0) break;
                }
                if (g.outcome < 0) continue;
                var h = l.hotspots.Where(s => s.type == "~").OrderBy(s => V.Distance(g.pip.pos, s.Pos)).First();
                g.Go(h.Pos, h); Wait(g, l.clock + 1); if (g.outcome == 1) break;
            }
            Console.WriteLine(l.name + " attempts " + (n + 1)); if (n == 120) throw new Exception("failed");
        }
    }
}
