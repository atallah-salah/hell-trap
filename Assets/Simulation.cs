using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;
using static System.Math;

namespace Tiptoe
{
    [Serializable] public class Campaign { public Level[] levels; }
    [Serializable]
    public class Point
    {
        public float x, y;
        public V Pos => new V(x, y);
    }
    [Serializable]
    public class Box : Point
    {
        public string id;
        public float w, h;
        public bool Has(V p) => p.X >= x && p.Y >= y && p.X <= x + w && p.Y <= y + h;
        public bool Cuts(V a, V b)
        {
            float lo = 0, hi = 1;
            return Clip(a.X, b.X - a.X, x, x + w, ref lo, ref hi) && Clip(a.Y, b.Y - a.Y, y, y + h, ref lo, ref hi);
        }
        static bool Clip(float a, float d, float min, float max, ref float lo, ref float hi)
        {
            if (Abs(d) < .00001f) return a >= min && a <= max;
            float s = (min - a) / d, t = (max - a) / d;
            lo = Max(lo, Min(s, t)); hi = Min(hi, Max(s, t)); return lo <= hi;
        }
    }
    [Serializable] public class Door : Point { public bool vertical; public int sign; public float open, hold; public Box solid; }
    [Serializable] public class Use { public int id; public float at; }
    [Serializable]
    public class Habit
    {
        public string key, title, going, during, ending;
        public float duration; public Box room; public Point seat, stop; public int icon; public Use[] uses;
    }
    [Serializable]
    public class Spot : Point
    {
        public string type, item, label, kind, name; public int id, prop; public int[] contains;
        [NonSerialized] public bool armed, done, found;
        [NonSerialized] public float until, ring;
    }
    [Serializable]
    public class Level
    {
        public string name; public int required; public float clock;
        public Habit[] routine; public Point pip, crabtree, biscuit, exit;
        public Box[] blocks, rooms, halls, walls; public Door[] doors; public Spot[] hotspots;
    }
    public class Actor
    {
        public V pos, dir = V.UnitY;
        public Queue<V> path = new Queue<V>();
        public float phase; public bool moving;
        public Actor(Point p) { pos = p.Pos; }
    }
    // Grid nodes lie at the centers of twelve-unit floor cells. Only connected
    // nodes are considered when projecting taps on furniture onto the floor.
    public class Floor
    {
        readonly Level level;
        readonly List<V> nodes = new List<V>();
        readonly List<List<int>> links = new List<List<int>>();
        readonly int[] parent, queue;
        public bool Clear(V a, V b) { foreach (var box in level.blocks) if (box.Cuts(a, b)) return false; return true; }
        public Floor(Level l)
        {
            level = l;
            var ids = new int[108, 61];
            for (int y = 0; y < 60; y++) for (int x = 0; x < 107; x++)
                {
                    var p = new V(x * 12 + 6, y * 12 + 6);
                    if (!(Array.Exists(l.rooms, r => r.Has(p)) || Array.Exists(l.halls, r => r.Has(p))) || !Clear(p, p)) continue;
                    int i = nodes.Count; ids[x + 1, y + 1] = i + 1; nodes.Add(p); links.Add(new List<int>());
                    for (int j = -1; j <= 0; j++) for (int k = -1; k <= (j == 0 ? -1 : 1); k++)
                        {
                            if (x + 1 + k >= 108) continue;
                            int n = ids[x + 1 + k, y + 1 + j] - 1;
                            if (n >= 0 && Clear(p, nodes[n])) { links[i].Add(n); links[n].Add(i); }
                        }
                }
            parent = new int[nodes.Count]; queue = new int[nodes.Count];
        }
        public V Route(Actor a, V goal)
        {
            a.path.Clear(); a.moving = false;
            int start = -1; float best = float.MaxValue;
            for (int i = 0; i < nodes.Count; i++)
            {
                float d = V.DistanceSquared(a.pos, nodes[i]);
                parent[i] = -2;
                if (d < best && Clear(a.pos, nodes[i])) { start = i; best = d; }
            }
            if (start < 0) return a.pos;
            int end = start; best = float.MaxValue; parent[start] = -1; queue[0] = start;
            for (int i = 0, count = 1; i < count; i++)
            {
                int n = queue[i]; float d = V.DistanceSquared(goal, nodes[n]);
                if (d < best) { end = n; best = d; if (best < 1) break; }
                foreach (int j in links[n]) if (parent[j] == -2) { parent[j] = n; queue[count++] = j; }
            }
            List<V> chain = new List<V>(); for (int i = end; i != -1; i = parent[i]) chain.Add(nodes[i]);
            V from = a.pos;
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                while (i > 0 && Clear(from, chain[i - 1])) i--;
                if (V.Distance(from, chain[i]) > .01f) a.path.Enqueue(chain[i]);
                from = chain[i];
            }
            return nodes[end];
        }
    }
    public class Session
    {
        public readonly Level l;
        public readonly Floor floor;
        public readonly Actor pip, man, dog;
        public readonly List<Spot> tasks = new List<Spot>();
        public float clock, time, rage, alarm, work, needed, stay, stun, investigate, bark, combo, exitTime, grace = 3;
        public int score, landed, index, outcome;
        public bool quiet, run, fast, chase;
        public Spot target, hide, leaving, focus;
        public string message = "";
        public float notice;
        public Action<int> sound;
        public Action<int, string, V> onFeedback;
        public Action<int[], V> onItemsFound;
        public bool dimActive { get; private set; }
        public float SightRange => (quiet ? 126f : 187f) * (dimActive ? .55f : 1f) * (l.name == "Midnight Snack" ? .75f : 1f);
        public float SightCos => rage > 0 ? .5f : .69f;
        public bool CrabtreeAsleep => busy && habit.key == "sleep";
        public Habit habit => l.routine[index];
        public bool busy => man.path.Count == 0 && stay > 0 && !chase && investigate <= 0 && stun <= 0;
        public int Stars => score >= (tasks.Count * 150 - 50) * .9f ? 3 : score >= (tasks.Count * 150 - 50) * .6f ? 2 : 1;
        public string thought => stun > 0 ? "Who did that?!" : chase ? "Got you!" : investigate > 0 ? "What was that?" : !busy ? habit.going : stay < 3 ? habit.ending : habit.during;
        float repath, steps, dogTime; V last;
        public Session(Level level)
        {
            l = level; floor = new Floor(l); clock = l.clock;
            pip = new Actor(l.pip); man = new Actor(l.crabtree); dog = new Actor(l.biscuit);
            foreach (var s in l.hotspots) { s.found = s.armed = s.done = false; s.until = s.ring = 0; if (s.type == "!") tasks.Add(s); }
            foreach (var d in l.doors) d.hold = d.open = 0;
            floor.Route(man, habit.stop.Pos); Tell("Search a blue ? for supplies");
        }
        public void Tell(string text) { message = text; notice = 2.4f; }
        public bool Blocked(V a, V b)
        {
            foreach (var w in l.walls) if (w.Cuts(a, b)) return true;
            foreach (var d in l.doors) if (d.open < .58f && d.solid.Cuts(a, b)) return true;
            return false;
        }
        public void Leave()
        {
            if (hide == null) return;
            leaving = hide; exitTime = .42f; hide = null; fast = false; work = 0; target = null; pip.path.Clear();
            pip.moving = false; grace = .65f; Tell("Back on your feet"); sound?.Invoke(1);
        }
        public void Go(V point, Spot s = null, bool rush = false)
        {
            if (outcome != 0) return;
            bool same = hide != null && hide == s; Leave(); if (same) return;
            run = rush; target = s; work = 0; needed = s == null ? 0 : s.type == "!" ? 1.35f : s.type == "~" ? .65f : .6f;
            if (s != null && s.type == "!" && !s.found) { focus = s; Tell("Find " + s.item + " in the glowing drawer"); }
            floor.Route(pip, point);
        }
        void Act(Spot s)
        {
            sound?.Invoke(1);
            if (s.type == "~")
            {
                hide = s; fast = false; run = false; pip.moving = false; alarm = 0; if (chase) { chase = false; investigate = 2; }
                notice = 0; work = 0;
            }
            else if (s.type == "?")
            {
                s.until = time + 1.2f; var got = new List<int>();
                foreach (var t in tasks) if (Array.IndexOf(s.contains, t.id) >= 0 && !t.found) { t.found = true; got.Add(t.id); }
                int n = got.Count;
                string foundMsg = n > 0 ? (n == 1 ? "Found item!" : "Found " + n + " items!") : "Empty";
                Tell(n > 0 ? "Found " + n + (n == 1 ? " item" : " items") : "Drawer empty"); focus = null;
                if (n > 0) { onFeedback?.Invoke(0, foundMsg, s.Pos); onItemsFound?.Invoke(got.ToArray(), s.Pos); }
            }
            else if (s.type == "!")
            {
                if (s.done || s.armed) Tell(s.done ? "Already landed" : "Already set");
                else if (!s.found) { focus = s; Tell("Search the glowing drawer for " + s.item); }
                else { s.armed = true; focus = null; Tell(s.label + "  •  Ready"); onFeedback?.Invoke(1, "Prank set!", s.Pos); }
            }
            else if (s.type == "exit") { if (landed >= l.required) outcome = 1; }
            else if (s.type == "♪") { if (s.until <= time) { s.until = time + 9; s.ring = time + 2.5f; Tell("Decoy set. Move away!"); onFeedback?.Invoke(3, "Decoy set!", s.Pos); } }
            else
            {
                s.until = time + 10; Tell(s.name + "  •  " + (Mask(s) ? "Masks footsteps" : Dim(s) ? "Shorter sight" : Slow(s) ? "Slows Crabtree" : "Calling Crabtree"));
                if (!Mask(s) && !Dim(s) && !Slow(s)) Hear(s.Pos, 1500);
            }
        }
        bool Mask(Spot s) => s.kind == "tv" || s.kind == "water" || s.kind == "wash" || s.kind == "motor";
        bool Dim(Spot s) => s.kind == "foam" || s.kind == "cold" || s.kind == "light";
        bool Slow(Spot s) => s.kind == "bounce" || s.kind == "books" || s.kind == "train";
        void Hear(V at, float radius)
        {
            if (chase || investigate > 0 || stun > 0 || grace > 0 || V.Distance(at, man.pos) > radius * (Blocked(at, man.pos) ? .32f : 1)) return;
            investigate = 2.5f; floor.Route(man, at); sound?.Invoke(2);
        }
        void Move(Actor a, float speed, float dt)
        {
            a.moving = false; if (a.path.Count == 0) return;
            V dest = a.path.Peek(), v = dest - a.pos;
            foreach (var d in l.doors) if (V.Distance(a.pos, d.Pos) < 69 && d.solid.Cuts(a.pos, dest))
                {
                    if (d.hold <= 0 && d.open < .1f) sound?.Invoke(1);
                    d.hold = .9f; if (d.open < .94f) return;
                }
            float step = Min(speed * dt, v.Length());
            if (step > 0) { a.dir = V.Normalize(v); a.pos += step * a.dir; a.moving = true; a.phase += step / 60; }
            if (V.DistanceSquared(a.pos, dest) < .01f) { a.path.Dequeue(); a.pos = dest; }
        }
        void Land(Spot s)
        {
            s.done = true; s.armed = false; landed++; int bonus = combo > 0 ? 150 : 100; score += bonus;
            bool wasCombo = combo > 0;
            combo = 15; rage = 15; stun = 2.1f; Tell(s.label + "   +" + bonus); sound?.Invoke(3);
            onFeedback?.Invoke(2, "+" + bonus + (wasCombo ? " COMBO!" : "!"), man.pos);
            if (s.id == 18) { dogTime = 7; floor.Route(dog, man.pos); }
            if (landed == tasks.Count) outcome = 1;
        }
        public void Tick(float dt)
        {
            if (outcome != 0) return;
            time += dt; clock -= dt; notice -= dt; combo -= dt; rage -= dt; grace -= dt; repath -= dt; steps -= dt; bark -= dt; stun -= dt;
            if (clock <= 0) { outcome = landed >= l.required ? 1 : -1; return; }
            foreach (var d in l.doors)
            {
                d.hold -= dt;
                if (d.open > .5f && (V.Distance(pip.pos, d.Pos) < 42 || V.Distance(man.pos, d.Pos) < 42 || V.Distance(dog.pos, d.Pos) < 42)) d.hold = Max(d.hold, .15f);
                d.open = Min(1, Max(0, d.open + dt * (d.hold > 0 ? 4 : -2.6f)));
            }
            if (leaving != null) { if ((exitTime -= dt) <= 0) leaving = null; }
            else if (hide == null)
            {
                Move(pip, quiet ? 95 : run ? 214 : 136, dt);
                if (target != null && pip.path.Count == 0 && (work += dt) >= needed) { var s = target; target = null; Act(s); }
            }
            bool mask = false, dim = false, slow = false;
            foreach (var s in l.hotspots)
            {
                if (s.ring > 0 && time >= s.ring) { s.ring = 0; sound?.Invoke(4); Hear(s.Pos, 5000); }
                if (s.type != "toy" || s.until <= time) continue;
                if (V.Distance(pip.pos, s.Pos) < 250) { mask |= Mask(s); dim |= Dim(s); }
                if (V.Distance(man.pos, s.Pos) < 240) slow |= Slow(s);
            }
            dimActive = dim;
            if (pip.moving && steps <= 0)
            {
                steps = quiet ? .38f : run ? .2f : .31f; sound?.Invoke(0);
                if (!quiet && !mask)
                {
                    Hear(pip.pos, run ? 300 : 122);
                    if (bark <= 0 && dogTime <= 0 && V.Distance(pip.pos, dog.pos) < 120 && !Blocked(pip.pos, dog.pos)) { bark = 3; investigate = 0; Hear(dog.pos, 5000); sound?.Invoke(4); }
                }
            }
            if (dogTime > 0) { dogTime -= dt; if (dog.path.Count == 0) floor.Route(dog, man.pos); if (dogTime <= 0) floor.Route(dog, l.biscuit.Pos); }
            Move(dog, 170, dt);
            V gap = pip.pos - man.pos;
            bool visible = hide == null && grace <= 0 && !Blocked(pip.pos, man.pos) && stun <= 0;
            bool seen = visible && !(busy && habit.key == "sleep") && gap.Length() < (quiet ? 126 : 187) * (dim ? .55 : 1) * (l.name == "Midnight Snack" ? .75 : 1) && V.Dot(gap, man.dir) > gap.Length() * (rage > 0 ? .5f : .69f);
            alarm = Min(1, Max(0, alarm + dt * (seen ? (rage > 0 ? 1.6f : 1) : -.72f)));
            if (visible && gap.Length() < 32) { outcome = -1; return; }
            if (alarm >= 1 && !chase) { chase = true; investigate = 0; repath = 0; sound?.Invoke(2); onFeedback?.Invoke(4, "Spotted!", man.pos); }
            if (stun > 0) { man.moving = false; return; }
            if (chase)
            {
                if (visible) last = pip.pos;
                if (repath <= 0) { floor.Route(man, last); repath = .26f; }
                if (!visible && man.path.Count == 0) { chase = false; investigate = 2; }
            }
            if (chase || investigate > 0)
            {
                Move(man, chase ? 184 : 138, dt);
                if (!chase && man.path.Count == 0)
                {
                    investigate -= dt; man.dir = new V((float)Cos(time * 3), (float)Sin(time * 3));
                    if (investigate <= 0) floor.Route(man, habit.stop.Pos);
                }
                return;
            }
            if (man.path.Count > 0) { Move(man, slow ? 54 : 94, dt); return; }
            man.moving = false;
            if (stay <= 0) { stay = habit.duration; man.dir = habit.key == "tv" ? V.UnitX : V.UnitY; }
            float before = habit.duration - stay; stay -= dt;
            foreach (var u in habit.uses) if (before <= u.at && before + dt >= u.at)
                    foreach (var s in tasks) if (s.id == u.id && s.armed) Land(s);
            if (stay <= 0) { index = (index + 1) % l.routine.Length; floor.Route(man, habit.stop.Pos); }
        }
    }
}
