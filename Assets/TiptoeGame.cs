using UnityEngine;
using System.Collections.Generic;
using V = System.Numerics.Vector2;
using static UnityEngine.Mathf;

namespace Tiptoe
{
    public class TiptoeGame : MonoBehaviour
    {
        enum Page { Home, Chapters, Brief, Play, Pause, Results, Tasks, Plans }
        Page page;
        Campaign campaign;
        Session g;
        int level;
        Font font, book;
        AudioSource audioFx, music;
        AudioClip[] clips = new AudioClip[6];
        bool muted;
        Dictionary<string, Texture2D> assets = new Dictionary<string, Texture2D>();
        GUIStyle style;
        float scale => Min(Screen.width / 1280f, Screen.height / 720f);
        float ox => (Screen.width - 1280 * scale) / 2; float oy => (Screen.height - 720 * scale) / 2;
        Color ink = new Color32(68, 37, 82, 255), plum = new Color32(136, 78, 194, 255);
        V mouse, previous;
        float lastTap = -1;
        bool clicked;
        Spot exit;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindObjectOfType<TiptoeGame>() == null) new GameObject("Tiptoe Tricks").AddComponent<TiptoeGame>();
        }
        void Awake()
        {
            if (!Camera.main) { var cam = new GameObject("Main Camera").AddComponent<Camera>(); cam.tag = "MainCamera"; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; }
            if (!FindObjectOfType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            Application.targetFrameRate = 90;
            font = Resources.Load<Font>("rounded"); book = Resources.Load<Font>("book");
            campaign = JsonUtility.FromJson<Campaign>(Resources.Load<TextAsset>("Campaign").text);
            audioFx = gameObject.AddComponent<AudioSource>(); music = gameObject.AddComponent<AudioSource>();
            for (int i = 0; i < 6; i++) clips[i] = Tone(i);
            music.loop = true; music.clip = clips[5]; music.volume = .22f; music.Play();
            muted = PlayerPrefs.GetInt("mute") == 1; music.mute = muted;
        }
        AudioClip Tone(int n)
        {
            int rate = 22050, len = n == 5 ? rate * 12 : (int)(rate * new[] { .09f, .22f, .44f, .72f, .42f }[n]);
            var data = new float[len]; float[] tune = { 0, 4, 7, 12, 9, 7, 4, 2, -5, 2, 5, 9, 7, 5, 2, 4, 0, 4, 9, 12, 11, 9, 7, 4, -5, 2, 7, 11, 9, 7, 4, 2 };
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)rate, u = i / (float)len, f;
                if (n == 5)
                {
                    int j = FloorToInt(t / .375f) % 32; float a = t % .375f; f = 261.63f * Pow(2, tune[j] / 12);
                    data[i] = .25f * Sin(2 * PI * f * a) * Exp(-10 * a) + .09f * Sin(PI * 130.8f * a) * Sin(PI * a / .375f);
                }
                else
                {
                    f = n == 0 ? 96 : n == 1 ? 390 - 190 * u : n == 2 ? 570 + 180 * u : n == 3 ? 275 + 120 * Floor(u * 4) : 210 + 90 * Sin(42 * t);
                    data[i] = .26f * Sin(2 * PI * f * t) * Sin(PI * u) * (1 - u);
                }
            }
            var clip = AudioClip.Create("Cue" + n, len, 1, rate, false); clip.SetData(data, 0); return clip;
        }
        void Cue(int i) { if (!muted) audioFx.PlayOneShot(clips[i], i == 0 ? .25f : 1); }
        void Choose(int i)
        {
            level = i; g = new Session(campaign.levels[i]); g.sound = Cue;
            exit = new Spot { type = "exit", x = g.l.exit.x, y = g.l.exit.y, prop = -1 };
            page = Page.Brief; lastTap = -1;
        }
        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (page == Page.Play) page = Page.Pause;
                else if (page == Page.Pause || page == Page.Tasks || page == Page.Plans) page = Page.Play;
                else if (page == Page.Brief || page == Page.Results) page = Page.Chapters;
                else if (page == Page.Chapters) page = Page.Home;
            }
            if (page != Page.Play) return;
            if (Input.GetKeyDown(KeyCode.Space)) { if (g.hide != null) g.Leave(); else g.quiet = !g.quiet; }
            float dt = Min(.1f, Time.deltaTime) * (g.fast && g.hide != null ? 3 : 1);
            while (dt > 0) { float step = Min(dt, .02f); g.Tick(step); dt -= step; }
            if (g.outcome != 0)
            {
                page = Page.Results;
                if (g.outcome > 0) { PlayerPrefs.SetInt("stars" + level, Max(g.Stars, PlayerPrefs.GetInt("stars" + level))); PlayerPrefs.Save(); }
            }
        }
        void OnApplicationFocus(bool yes) { if (!yes && page == Page.Play) page = Page.Pause; }
        Texture2D Art(string key)
        {
            if (!assets.TryGetValue(key, out var a)) assets[key] = a = Resources.Load<Texture2D>(key);
            return a;
        }
        void Image(string key, float x, float y, float w, float h, Color? tint = null)
        {
            GUI.color = tint ?? Color.white; GUI.DrawTexture(new Rect(x, y, w, h), Art(key)); GUI.color = Color.white;
        }
        void Sprite(string key, float x, float feet, float h, bool flip = false, float max = 120)
        {
            var a = Art(key); float w = Min(max, h * a.width / a.height);
            var m = GUI.matrix; if (flip) GUIUtility.ScaleAroundPivot(new Vector2(-1, 1), new Vector2(x, feet));
            Image(key, x - w / 2, feet - h, w, h); GUI.matrix = m;
        }
        void Text(string value, float x, float y, float w, int size = 22, Color? color = null, bool serif = false)
        {
            style.font = serif ? book : font; style.fontSize = size;
            style.normal.textColor = color ?? ink;
            var content = new GUIContent(value);
            float tw = style.CalcSize(content).x;
            if (tw > w) style.fontSize = Max(10, (int)(size * w / tw));
            GUI.Label(new Rect(x - w / 2, y - size, w, 2 * size), content, style);
        }
        void Box(float x, float y, float w, float h, string key = "panel", Color? tint = null) { Image(key, x - 8, y - 6, w + 16, h + 16, tint); }
        bool Hit(float x, float y, float w, float h)
        {
            if (!clicked || mouse.X < x || mouse.Y < y || mouse.X > x + w || mouse.Y > y + h) return false;
            clicked = false; return true;
        }
        bool Button(string label, float x, float y, float w, bool primary = false, float h = 56)
        {
            bool hover = Abs(mouse.X - x) < w / 2 && Abs(mouse.Y - y) < h / 2;
            Box(x - w / 2, y - h / 2, w, h, "pill", primary ? (hover ? new Color(.69f, .46f, .96f) : new Color(.59f, .36f, .87f)) : Color.white);
            Text(label, x, y, w - 22, 24, primary ? Color.white : ink);
            if (Hit(x - w / 2, y - h / 2, w, h)) { Cue(1); return true; }
            return false;
        }
        void Dim() { GUI.color = new Color(.14f, .06f, .18f, .47f); GUI.DrawTexture(new Rect(0, 0, 1280, 720), Texture2D.whiteTexture); GUI.color = Color.white; }
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint && Event.current.type != EventType.MouseDown) return;
            if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            clicked = Event.current.type == EventType.MouseDown && Event.current.button == 0;
            var pos = Event.current.mousePosition; mouse = new V((pos.x - ox) / scale, (pos.y - oy) / scale);
            var old = GUI.matrix; GUI.matrix = Matrix4x4.TRS(new Vector3(ox, oy, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            if (page == Page.Home || page == Page.Chapters) Menu();
            else
            {
                World();
                if (page == Page.Play) Hud();
                else { Dim(); Overlay(); }
            }
            GUI.matrix = old;
        }
        void Menu()
        {
            Image("title", 0, 0, 1280, 720);
            if (page == Page.Home)
            {
                Text("Tiptoe", 640, 209, 495, 103, Color.white, true); Text("Tiptoe", 640, 203, 495, 103, ink, true);
                Text("Tricks", 640, 310, 480, 110, ink, true); Text("Tricks", 640, 304, 480, 110, new Color(1, .74f, .2f), true);
                if (Button("Play", 640, 461, 292, true, 80))
                {
                    int i = 0; while (i < 9 && PlayerPrefs.GetInt("stars" + i) > 0) i++; Choose(i);
                }
                if (Button("Chapters", 640, 558, 244)) page = Page.Chapters;
                if (Button("Quit", 1190, 668, 124)) Application.Quit();
                return;
            }
            Dim(); Box(102, 75, 1076, 565, "list"); Text("Choose a chapter", 640, 139, 750, 48, plum, true);
            for (int i = 0; i < 10; i++)
            {
                float x = 232 + i % 5 * 204, y = 268 + i / 5 * 181;
                Box(x - 94, y - 74, 188, 153, "slot");
                Text((i + 1).ToString(), x, y - 43, 120, 26, plum);
                Text(campaign.levels[i].name, x, y, 175, 22);
                for (int k = 0; k < 3; k++) Image(k < PlayerPrefs.GetInt("stars" + i) ? "star1" : "star0", x - 48 + k * 32, y + 23, 32, 32);
                if (Hit(x - 94, y - 74, 188, 153)) Choose(i);
            }
            if (Button("Back", 640, 584, 205)) page = Page.Home;
        }
        void Overlay()
        {
            Box(261, 65, 758, 590, "list");
            if (page == Page.Plans)
            {
                Text("Crabtree’s plans", 640, 137, 655, 46, ink, true);
                for (int i = 0; i < g.l.routine.Length; i++)
                {
                    var habit = g.l.routine[(i + g.index) % g.l.routine.Length];
                    float x = 469 + i % 2 * 341, y = 242 + i / 2 * 87;
                    Sprite("pose" + habit.icon, x - 115, y + 31, 64, false, 71);
                    Text((i == 0 ? "Now" : (i + 1).ToString()) + "   " + habit.title, x + 29, y - 10, 243, 21, i == 0 ? plum : ink);
                    Text(CeilToInt(i == 0 && g.busy ? g.stay : habit.duration) + " seconds", x + 30, y + 16, 233, 17, plum);
                }
                if (Button("Resume", 640, 589, 253, true)) page = Page.Play;
                return;
            }
            Text(page == Page.Pause ? "Taking a break" : page == Page.Results ? g.outcome == 1 ? "Bravo!" : "Caught or out of time" : g.l.name, 640, 136, 702, 47, ink, true);
            if (page == Page.Pause)
            {
                if (Button("Resume", 640, 246, 320, true)) page = Page.Play;
                if (Button(muted ? "Sound off" : "Sound on", 640, 329, 320)) { muted = !muted; music.mute = muted; PlayerPrefs.SetInt("mute", muted ? 1 : 0); }
                if (Button("Restart", 640, 412, 320)) Choose(level);
                if (Button("Chapters", 640, 495, 320)) page = Page.Chapters;
                if (Button("Quit", 640, 578, 320)) Application.Quit(); return;
            }
            if (page == Page.Results)
            {
                for (int i = 0; i < 3; i++) Image(g.outcome > 0 && i < g.Stars ? "star1" : "star0", 490 + i * 100, 202, 96, 96);
                Text(g.landed + " pranks     " + g.score + " points", 640, 365, 660, 37);
                Text(g.outcome > 0 ? "A standing ovation!" : g.clock > 0 ? "Break sight and hide before he catches you." : "Try another route before time runs out.", 640, 450, 630, 24);
                if (Button("Chapters", 488, 553, 252)) page = Page.Chapters;
                if (Button(g.outcome > 0 && level < 9 ? "Next chapter" : "Retry", 784, 553, 252, true)) Choose(g.outcome > 0 && level < 9 ? level + 1 : level);
                return;
            }
            Text("Land " + g.l.required + " pranks, then reach the front door", 640, 194, 690, 24, plum);
            int n = 0;
            foreach (var s in g.tasks)
            {
                float x = 464 + (n % 2) * 350, y = 251 + (n / 2) * 51; n++;
                Image("item" + s.id, x - 163, y - 19, 38, 38); Text((s.done ? "Done  " : s.armed ? "Set  " : "") + s.label, x + 16, y, 275, 21);
                if (page == Page.Tasks && Hit(x - 160, y - 23, 330, 46)) { g.focus = s; page = Page.Play; g.Tell(s.found ? s.label : "Find " + s.item); }
            }
            Text("?  Search      !  Prank      ~  Hide      +  Distract", 640, 502, 655, 23);
            Text("Click to walk. Double-click to run. Space to sneak or leave.", 640, 536, 683, 20);
            if (Button("Chapters", 494, 594, 240)) page = Page.Chapters;
            if (Button(page == Page.Brief ? "Start" : "Resume", 786, 594, 240, true)) page = Page.Play;
        }
        void DoorArt(Door d)
        {
            float x = d.x, y = d.y;
            var m = GUI.matrix;
            if (d.vertical) GUIUtility.RotateAroundPivot(90, new Vector2(x, y));
            Image("sill", x - 49, y - 21, 98, 43);
            GUIUtility.RotateAroundPivot((d.vertical ? -1 : 1) * d.sign * 89 * SmoothStep(0, 1, d.open), new Vector2(x - 42, y));
            Image("door", x - 44, y - 15, 88, 29); GUI.matrix = m;
        }
        void World()
        {
            Image("house" + level, 0, 0, 1280, 720, level == 8 ? new Color(.72f, .75f, .98f) : Color.white);
            foreach (var d in g.l.doors) DoorArt(d);
            if (g.landed < g.l.required) Sprite("trim3", exit.x, level == 1 ? 690 : 707, 90, false, 105);
            else { Box(exit.x - 51, 575, 102, 44); Text("EXIT", exit.x, 597, 90, 24, new Color(.12f, .55f, .32f)); }
            V a = g.pip.pos;
            foreach (var end in g.pip.path)
            {
                float len = V.Distance(a, end);
                for (float k = (g.time * 36) % 15; k < len; k += 15) { V p = V.Lerp(a, end, k / len); Image("dot", p.X - 3, p.Y - 3, 6, 6); }
                a = end;
            }
            foreach (var t in g.l.hotspots)
            {
                if (t.prop >= 0)
                {
                    bool opening = t == g.leaving || t == g.target && g.work > 0 || t.type == "?" && t.until > g.time;
                    if (level != 1 || t.type != "~" || opening || t == g.hide)
                        Sprite("prop" + (t.prop + (opening && t.prop < 8 ? 1 : 0)), t.x + (t.ring > 0 ? 3 * Sin(g.time * 24) : 0), t.y, t.type == "♪" ? 40 : t.prop == 0 ? 80 : 53, false, 72);
                }
                if (t.type == "toy" && t.until > g.time)
                {
                    for (int j = 0; j < 5; j++)
                    {
                        float q = (g.time * .65f + j * .2f) % 1;
                        Image("dot", t.x + 19 * Sin(j * 12 + q * 4), t.y - 46 * q, 6 + q * 8, 6 + q * 8, new Color(.8f, .96f, 1, 1 - q));
                    }
                }
            }
            Character(g.dog, 2);
            if (g.man.pos.Y < g.pip.pos.Y) { Character(g.man, 1); Character(g.pip, 0); }
            else { Character(g.pip, 0); Character(g.man, 1); }
            foreach (var t in g.l.hotspots)
            {
                if (t.done || t == g.hide) continue;
                var p = Pin(t); float x = p.X, y = p.Y + Sin(g.time * 3 + t.x) * 2;
                if (t.type == "toy") { Image("star1", x - 12, y - 12, 24, 24); continue; }
                int id = t.armed ? 4 : t.type == "!" ? 0 : t.type == "?" ? 1 : t.type == "~" ? 2 : 3;
                bool lit = g.focus != null && (g.focus.found ? t == g.focus : t.contains != null && System.Array.IndexOf(t.contains, g.focus.id) >= 0);
                if (lit) Image("dot", x - 26, y - 26, 52, 52, new Color(1, .91f, .41f, .76f));
                Image("pin" + id, x - 23, y - 20, 46, 53); Text(t.armed ? "OK" : id == 3 ? "+" : t.type, x, y, 34, 25, Color.white);
            }
            V pos = ManPoint();
            float bx = Clamp(pos.X + (pos.X < 1030 ? 94 : -94), 115, 1165), by = Clamp(pos.Y - 85, 115, 580);
            Image("dot", pos.X + (bx - pos.X) * .32f - 4, pos.Y - 45, 9, 9);
            Image("dot", pos.X + (bx - pos.X) * .54f - 7, pos.Y - 59, 14, 14);
            Box(bx - 107, by - 24, 214, 47, "pill");
            Text(g.thought, bx, by - 4, 190, 19);
            if (g.busy) Bar(bx - 73, by + 10, 146, 5, 1 - g.stay / g.habit.duration, plum);
            if (g.alarm > 0) Bar(pos.X - 29, pos.Y - 48, 58, 7, g.alarm, Color.red);
            if (g.target != null && g.work > 0) Bar(g.pip.pos.X - 32, g.pip.pos.Y - 49, 64, 8, g.work / g.needed, new Color(1, .8f, .15f));
        }
        V ManPoint()
        {
            if (!g.busy || (g.habit.key != "tv" && g.habit.key != "sleep")) return g.man.pos;
            return V.Lerp(g.man.pos, g.habit.seat.Pos, Clamp01(Min(g.stay, g.habit.duration - g.stay) * 1.7f));
        }
        void Character(Actor a, int who)
        {
            if (who == 0 && g.hide != null) return;
            V p = who == 1 ? ManPoint() : a.pos;
            float h = who == 0 ? 78 : who == 1 ? 86 : 58;
            bool side = Abs(a.dir.X) > Abs(a.dir.Y), flip = side && a.dir.X < 0;
            int row = side ? 8 : a.dir.Y < 0 ? 4 : 0;
            int f = a.moving ? (int)(a.phase * 4) % 4 : 1;
            bool running = who == 0 ? g.run && !g.quiet : g.chase;
            string key = (who == 2 ? "dog" : who == 1 ? running ? "rush" : "stroll" : running ? "run" : "walk") + ((who == 0 && side && g.quiet && a.moving ? 12 : row) + f);
            float bounce = a.moving ? Abs(Sin(a.phase * 2 * PI)) * (running ? 5 : 2) : Sin(g.time * 3 + p.X);
            if (who == 2 && !a.moving) { key = g.bark > 0 ? "dog15" : "face8"; flip = false; Text(g.bark > 0 ? "Woof!" : "z Z", p.X + 27, p.Y - 40 + bounce * 4, 76, 22, Color.white); }
            if (who == 0)
            {
                Spot container = g.leaving ?? (g.work > 0 && g.target != null && g.target.type == "~" ? g.target : null);
                if (container != null)
                {
                    float t = Clamp01(g.leaving != null ? g.exitTime / .42f : g.work / g.needed);
                    p = V.Lerp(p, container.Pos, t); bounce += 22 * Sin(PI * t); h *= 1 - t * .96f;
                }
                else if (g.work > 0 && g.target != null) { key = "run" + (12 + (int)(g.time * 5) % 2); bounce += 3 * Sin(g.time * 18); }
            }
            if (who == 1 && g.stun > 0) { key = "pose9"; flip = false; bounce += Abs(Sin(g.time * 10)) * 10; }
            else if (who == 1 && g.busy)
            {
                float t = g.habit.duration - g.stay; int frame = g.habit.icon; flip = false;
                switch (g.habit.key)
                {
                    case "tv": frame = t < 2 ? 1 : t % 9 < 3 ? 2 : t > 20 ? 3 : 0; break;
                    case "sleep": frame = 8; h = 52; Text("Zzz", p.X + 33, p.Y - 37, 80, 22, Color.white); break;
                    case "dinner": case "breakfast": case "dog": frame = t % 4 < 2 ? 6 : 7; break;
                    case "tea": frame = t % 5 < 3 ? 4 : 5; break;
                }
                key = "pose" + frame; bounce += Sin(t * 4) * 1.7f;
            }
            Image("dot", p.X - h * .34f, p.Y + h * .34f, h * .68f, h * .19f, new Color(.18f, .08f, .03f, .29f));
            Sprite(key, p.X, p.Y + h * .44f - bounce, h, flip, who == 2 ? 74 : 92);
        }
        V Pin(Spot s) => new V(s.x, Max(96, s.y - (s.type == "toy" ? 0 : s.prop >= 0 ? 54 : 20)));
        void Bar(float x, float y, float w, float h, float value, Color col)
        {
            GUI.color = new Color(.79f, .7f, .82f); GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = col; GUI.DrawTexture(new Rect(x, y, w * Clamp01(value), h), Texture2D.whiteTexture); GUI.color = Color.white;
        }
        void Hud()
        {
            Box(10, 8, 277, 109, "list"); Text(g.l.name, 149, 29, 256, 23, ink, true);
            Text("Pranks  " + g.landed + " / " + g.l.required + "      +", 148, 54, 250, 20);
            int shown = 0; foreach (var s in g.tasks) if (!s.done && shown < 2) Text((s.armed ? "Set  " : "•  ") + s.label, 148, 78 + 22 * shown++, 245, 18);
            if (Hit(8, 6, 280, 113)) { page = Page.Tasks; return; }
            Box(313, 10, 155, 53, "pill"); int sec = CeilToInt(g.clock); Text((sec / 60).ToString("00") + ":" + (sec % 60).ToString("00"), 390, 36, 130, 31);
            Box(488, 10, 311, 53, "pill"); Text("Audience    " + g.score, 635, 25, 258, 19);
            Bar(520, 41, 240, 11, g.score / (g.tasks.Count * 150f - 50), new Color(1, .79f, .1f));
            for (int j = 0; j < 3; j++) Image(g.landed >= g.l.required && j < g.Stars ? "star1" : "star0", 572 + j * 78, 32, 30, 30);
            Box(819, 10, 345, 53, "pill"); Sprite("face4", 859, 63, 52);
            Text(g.chase ? "Chasing" : g.investigate > 0 ? "Listening" : "Rage     •     Plans  ›", 1008, 25, 216, 19);
            Bar(895, 40, 235, 12, g.rage / 15, new Color(1, .29f, .31f));
            if (Hit(819, 10, 345, 53)) { page = Page.Plans; return; }
            if (Button("II", 1228, 36, 66)) { page = Page.Pause; return; }
            int count = 0;
            foreach (var t in g.tasks) if (t.found && !t.armed && !t.done)
                {
                    float x = 10 + count++ * 65; Box(x, 645, 60, 62, "slot"); Image("item" + t.id, x + 4, 651, 52, 52);
                    if (Hit(x, 645, 61, 65)) { g.focus = t; g.Tell(t.label); }
                }
            for (int i = count; i < 4; i++) Box(10 + i * 65, 645, 60, 62, "slot");
            if (g.hide != null)
            {
                if (Button(g.fast ? "1x" : "3x", 956, 674, 90)) g.fast = !g.fast;
                if (Button("Leave  •  Space", 1136, 674, 235, true, 65)) { g.Leave(); return; }
                Box(465, 578, 350, 43, "pill"); Text("Hidden  •  Click the floor to leave", 640, 599, 328, 19);
            }
            else if (Button(g.quiet ? "Tiptoe   ON" : "Tiptoe   OFF", 1130, 674, 267, g.quiet, 68)) g.quiet = !g.quiet;
            if (g.notice > 0) { Box(380, 554, 520, 47, "pill"); Text(g.message, 640, 577, 491, 21); }
            if (!clicked || mouse.X < 0 || mouse.X > 1280 || mouse.Y < 0 || mouse.Y > 720) return;
            if (g.landed >= g.l.required && V.Distance(exit.Pos, mouse) < 60) { g.Go(exit.Pos, exit); return; }
            float best = 31; Spot pick = null;
            foreach (var t in g.l.hotspots)
            {
                if (t.done) continue;
                float d = Min(V.Distance(mouse, Pin(t)), V.Distance(t.Pos, mouse));
                if (d < best) { best = d; pick = t; }
            }
            if (pick == null && g.hide == null) foreach (var d in g.l.doors) if (V.Distance(mouse, d.Pos) < 38)
                    {
                        d.hold = d.open > .5f ? 0 : 4; Cue(1); return;
                    }
            bool rush = Time.unscaledTime - lastTap < .34f && V.Distance(previous, mouse) < 56;
            previous = mouse; lastTap = Time.unscaledTime;
            g.Go(pick == null ? mouse : pick.Pos, pick, rush);
        }
    }
}
