using System;
using System.IO;
using System.Text.Json;
using System.Linq;
using Tiptoe;
using V = System.Numerics.Vector2;
class Regression
{
    static void Assert(bool ok, string s) { if (!ok) throw new Exception(s); }
    static void Main()
    {
        var camp = JsonSerializer.Deserialize<Campaign>(File.ReadAllText("Assets/Resources/Campaign.json"), new JsonSerializerOptions { IncludeFields = true });
        Auto.Play(camp);
        int spots = 0, doors = 0;
        foreach (var l in camp.levels)
        {
            var g = new Session(l); g.grace = 10000;
            foreach (var s in l.hotspots)
            {
                var a = new Actor(l.pip); var stop = g.floor.Route(a, s.Pos);
                Assert(V.Distance(s.Pos, stop) < 150, "hotspot out of reach");
                while (a.path.Count > 0) { var p = a.path.Dequeue(); Assert(g.floor.Clear(a.pos, p), "wall"); a.pos = p; }
            }
            foreach (var s in l.hotspots.Where(x => x.type == "~"))
            {
                g = new Session(l); g.grace = 9999;
                for (int n = 0; n < 3; n++)
                {
                    g.Go(s.Pos, s); for (int i = 0; i < 1000 && g.hide == null; i++) g.Tick(.03f);
                    Assert(g.hide == s, "enter " + l.name); g.fast = true; float tm = g.clock;
                    for (int i = 0; i < 100; i++) g.Tick(.03f);
                    Assert(g.clock < tm - 2, "frozen");
                    if (n == 0) g.Leave(); else if (n == 1) g.Go(s.Pos, s); else g.Go(l.pip.Pos);
                    g.grace = 999;
                    for (int i = 0; i < 30; i++) g.Tick(.03f);
                    Assert(g.hide == null && g.leaving == null && !g.fast, "leave"); spots++;
                }
            }
            foreach (var d in l.doors) foreach (int sign in new[] { -1, 1 })
                {
                    g = new Session(l); g.grace = 100; V offset = (d.vertical ? V.UnitX : V.UnitY) * 52 * sign;
                    g.pip.pos = d.Pos + offset; g.Go(d.Pos - offset);
                    for (int j = 0; j < 100; j++) { var a = g.pip.pos; g.Tick(.03f); Assert(!d.solid.Cuts(a, g.pip.pos) || d.open > .9, "closed"); }
                    Assert(V.Distance(g.pip.pos, d.Pos - offset) < 10, "door"); doors++;
                }
            g = new Session(l); g.grace = 999; foreach (var s in g.tasks) s.armed = true;
            for (int t = 0; t < 11000 && g.outcome == 0; t++) g.Tick(.03f);
            Console.WriteLine(l.name + " " + g.landed + "/" + g.tasks.Count); Assert(g.landed == g.tasks.Count, "task");
        }
        Console.WriteLine(spots + " hide/leave cycles, " + doors + " door crossings");
    }
}
