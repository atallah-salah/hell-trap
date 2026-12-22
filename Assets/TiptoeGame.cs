using UnityEngine;
using System.Collections.Generic;
using V = System.Numerics.Vector2;
using static UnityEngine.Mathf;

namespace Tiptoe
{
    public class TiptoeGame : MonoBehaviour
    {
        enum Page { Home, Chapters, Brief, Play, Pause, Results, Tasks, Plans }
        struct Popup { public string text; public float x, y, age, life; public Color color; }
        struct Ripple { public float x, y, age; }

        Page page;
        Campaign campaign;
        Session g;
        int level;
        Font font, book;
        AudioSource audioFx, music;
        AudioClip[] clips = new AudioClip[6];
        bool muted, audioUnlocked;
        Dictionary<string, Texture2D> assets = new Dictionary<string, Texture2D>();
        GUIStyle style, leftStyle;
        Material coneMat;
        List<Popup> popups = new List<Popup>();
        List<Ripple> ripples = new List<Ripple>();
        float shakeTime, shakeMag;
        float tiptoeAnim;
        float scale => Min(Screen.width / 1280f, Screen.height / 720f);
        float ox => (Screen.width - 1280 * scale) / 2;
        float oy => (Screen.height - 720 * scale) / 2;
        Color ink = new Color32(68, 37, 82, 255), plum = new Color32(136, 78, 194, 255);
        V mouse, previous;
        float lastTap = -1;
        bool clicked;
        Spot exit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindObjectOfType<TiptoeGame>() == null) new GameObject("Hell Trap").AddComponent<TiptoeGame>();
        }

        void Awake()
        {
            Input.simulateMouseWithTouches = true;
            if (!Camera.main)
            {
                var cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.11f, 0.06f, 0.14f);
            }
            if (!FindObjectOfType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            Application.targetFrameRate = 90;
            font = Resources.Load<Font>("rounded");
            book = Resources.Load<Font>("book");
            campaign = JsonUtility.FromJson<Campaign>(Resources.Load<TextAsset>("Campaign").text);
            audioFx = gameObject.AddComponent<AudioSource>();
            music = gameObject.AddComponent<AudioSource>();
            for (int i = 0; i < 6; i++) clips[i] = Tone(i);
            music.loop = true; music.clip = clips[5]; music.volume = .20f;
            muted = PlayerPrefs.GetInt("mute") == 1;
            music.mute = muted;
            if (!muted) music.Play();
        }

        void EnsureConeMaterial()
        {
            if (coneMat != null) return;
            var sh = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default");
            if (sh == null) return;
            coneMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            coneMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            coneMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            coneMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            coneMat.SetInt("_ZWrite", 0);
        }

        void UnlockAudio()
        {
            if (audioUnlocked) return;
            audioUnlocked = true;
            if (!muted && music != null && !music.isPlaying) music.Play();
        }

        AudioClip Tone(int n)
        {
            int rate = 22050, len = n == 5 ? rate * 12 : (int)(rate * new[] { .09f, .22f, .44f, .72f, .42f }[n]);
            var data = new float[len];
            float[] tune = { 0, 4, 7, 12, 9, 7, 4, 2, -5, 2, 5, 9, 7, 5, 2, 4, 0, 4, 9, 12, 11, 9, 7, 4, -5, 2, 7, 11, 9, 7, 4, 2 };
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

        void Cue(int i) { if (!muted && audioFx != null) audioFx.PlayOneShot(clips[i], i == 0 ? .25f : 1); }

        void SpawnPopup(string text, V pos, Color col, float life = 1.45f)
        {
            popups.Add(new Popup { text = text, x = pos.X, y = pos.Y - 46, age = 0, life = life, color = col });
        }

        void Shake(float mag, float dur = 0.24f)
        {
            shakeMag = Max(shakeMag, mag);
            shakeTime = Max(shakeTime, dur);
        }

        void Choose(int i)
        {
            level = i;
            g = new Session(campaign.levels[i]);
            g.sound = Cue;
            g.onFeedback = (kind, msg, pos) =>
            {
                if (kind == 0) SpawnPopup(msg, pos, new Color(0.22f, 0.72f, 1f));
                else if (kind == 1) SpawnPopup(msg, pos, new Color(0.26f, 0.85f, 0.45f));
                else if (kind == 2) { SpawnPopup(msg, pos, new Color(1f, 0.84f, 0.16f), 1.8f); Shake(5.5f, 0.28f); }
                else if (kind == 3) SpawnPopup(msg, pos, new Color(0.76f, 0.52f, 1f));
                else if (kind == 4) { SpawnPopup(msg, pos, new Color(1f, 0.26f, 0.24f), 1.3f); Shake(3.5f, 0.18f); }
            };
            exit = new Spot { type = "exit", x = g.l.exit.x, y = g.l.exit.y, prop = -1 };
            popups.Clear();
            ripples.Clear();
            shakeTime = 0; shakeMag = 0;
            tiptoeAnim = g.quiet ? 1 : 0;
            page = Page.Brief; lastTap = -1;
        }

        void Update()
        {
            float udt = Min(.05f, Time.unscaledDeltaTime);
            if (shakeTime > 0) shakeTime = Max(0, shakeTime - udt);
            for (int i = popups.Count - 1; i >= 0; i--)
            {
                var p = popups[i]; p.age += udt;
                if (p.age >= p.life) popups.RemoveAt(i); else popups[i] = p;
            }
            for (int i = ripples.Count - 1; i >= 0; i--)
            {
                var r = ripples[i]; r.age += udt;
                if (r.age >= 0.38f) ripples.RemoveAt(i); else ripples[i] = r;
            }
            if (g != null) tiptoeAnim = MoveTowards(tiptoeAnim, g.quiet ? 1f : 0f, udt * 7f);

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
                if (g.outcome < 0) Shake(7f, 0.32f);
                page = Page.Results;
                if (g.outcome > 0) { PlayerPrefs.SetInt("stars" + level, Max(g.Stars, PlayerPrefs.GetInt("stars" + level))); PlayerPrefs.Save(); }
            }
        }

        void OnApplicationFocus(bool yes)
        {
#if !UNITY_WEBGL
            if (!yes && page == Page.Play) page = Page.Pause;
#endif
        }

        Texture2D Art(string key)
        {
            if (!assets.TryGetValue(key, out var a)) assets[key] = a = Resources.Load<Texture2D>(key);
            return a;
        }

        void Image(string key, float x, float y, float w, float h, Color? tint = null)
        {
            var tex = Art(key); if (tex == null) return;
            GUI.color = tint ?? Color.white; GUI.DrawTexture(new Rect(x, y, w, h), tex); GUI.color = Color.white;
        }

        void RectFill(float x, float y, float w, float h, Color col)
        {
            GUI.color = col; GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture); GUI.color = Color.white;
        }

        void Sprite(string key, float x, float feet, float h, bool flip = false, float max = 120)
        {
            var a = Art(key); if (a == null) return;
            float w = Min(max, h * a.width / a.height);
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

        void TextLeft(string value, float x, float y, float w, int size = 18, Color? color = null, bool serif = false)
        {
            leftStyle.font = serif ? book : font; leftStyle.fontSize = size;
            leftStyle.normal.textColor = color ?? ink;
            var content = new GUIContent(value);
            float tw = leftStyle.CalcSize(content).x;
            if (tw > w) leftStyle.fontSize = Max(10, (int)(size * w / tw));
            GUI.Label(new Rect(x, y - size, w, 2 * size), content, leftStyle);
        }

        void TextShadow(string value, float x, float y, float w, int size, Color color, bool serif = false)
        {
            Text(value, x + 1.5f, y + 2f, w, size, new Color(0.14f, 0.05f, 0.18f, 0.75f), serif);
            Text(value, x, y, w, size, color, serif);
        }

        void Box(float x, float y, float w, float h, string key = "panel", Color? tint = null) { Image(key, x - 8, y - 6, w + 16, h + 16, tint); }

        bool Hit(float x, float y, float w, float h)
        {
            if (!clicked || mouse.X < x || mouse.Y < y || mouse.X > x + w || mouse.Y > y + h) return false;
            clicked = false; return true;
        }

        bool Button(string label, float x, float y, float w, bool primary = false, float h = 52)
        {
            bool hover = Abs(mouse.X - x) < w / 2 && Abs(mouse.Y - y) < h / 2;
            Color tint = primary
                ? (hover ? new Color(.70f, .47f, .97f) : new Color(.58f, .35f, .86f))
                : (hover ? new Color(.98f, .95f, 1f) : Color.white);
            Box(x - w / 2, y - h / 2, w, h, "pill", tint);
            Text(label, x, y, w - 22, 23, primary ? Color.white : ink);
            if (Hit(x - w / 2, y - h / 2, w, h)) { Cue(1); return true; }
            return false;
        }

        void Dim() { RectFill(0, 0, 1280, 720, new Color(.14f, .06f, .18f, .48f)); }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint && Event.current.type != EventType.MouseDown) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
                leftStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, wordWrap = false };
            }
            clicked = Event.current.type == EventType.MouseDown && Event.current.button == 0;
            if (clicked) UnlockAudio();
            var pos = Event.current.mousePosition;
            mouse = new V((pos.x - ox) / scale, (pos.y - oy) / scale);

            float sx = 0, sy = 0;
            if (shakeTime > 0 && page == Page.Play)
            {
                float k = shakeTime / 0.28f;
                sx = Sin(Time.unscaledTime * 75f) * shakeMag * k;
                sy = Cos(Time.unscaledTime * 61f) * shakeMag * k;
            }
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(ox + sx * scale, oy + sy * scale, 0), Quaternion.identity, new Vector3(scale, scale, 1));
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
                Text("Tiptoe", 640, 206, 495, 103, Color.white, true); Text("Tiptoe", 640, 200, 495, 103, ink, true);
                Text("Tricks", 640, 307, 480, 110, ink, true); Text("Tricks", 640, 301, 480, 110, new Color(1, .74f, .2f), true);
                if (Button("Play", 640, 458, 292, true, 76))
                {
                    int i = 0; while (i < 9 && PlayerPrefs.GetInt("stars" + i) > 0) i++; Choose(i);
                }
                if (Button("Chapters", 640, 550, 244, false, 54)) page = Page.Chapters;
#if !UNITY_WEBGL
                if (Button("Quit", 1184, 662, 124, false, 48)) Application.Quit();
#endif
                return;
            }
            Dim();
            Box(108, 90, 1064, 540, "list");
            Text("Choose a chapter", 640, 146, 750, 44, plum, true);
            for (int i = 0; i < 10; i++)
            {
                float x = 236 + i % 5 * 202, y = 266 + i / 5 * 168;
                bool hover = Abs(mouse.X - x) < 92 && Abs(mouse.Y - y) < 72;
                Box(x - 92, y - 70, 184, 144, "slot", hover ? new Color(1f, .97f, .90f) : Color.white);
                Text((i + 1).ToString(), x, y - 40, 120, 25, plum);
                Text(campaign.levels[i].name, x, y - 2, 172, 20);
                for (int k = 0; k < 3; k++) Image(k < PlayerPrefs.GetInt("stars" + i) ? "star1" : "star0", x - 45 + k * 30, y + 20, 30, 30);
                if (Hit(x - 92, y - 70, 184, 144)) { Cue(1); Choose(i); }
            }
            if (Button("Back", 640, 586, 205, false, 48)) page = Page.Home;
        }

        void Overlay()
        {
            // Compact, well-proportioned modal (524px tall, centered at y=98..622)
            #if UNITY_WEBGL
            float modalH = page == Page.Pause ? 430 : 524;
            float modalY = (720 - modalH) * 0.5f;
            Box(266, modalY, 748, modalH, "list");
#else
            Box(266, 98, 748, 524, "list");
#endif
            if (page == Page.Plans)
            {
                Text("Crabtree’s plans", 640, 152, 655, 42, ink, true);
                int count = g.l.routine.Length;
                float rowStep = count > 6 ? 76 : 86;
                for (int i = 0; i < count; i++)
                {
                    var habit = g.l.routine[(i + g.index) % count];
                    float x = 472 + i % 2 * 336, y = 236 + i / 2 * rowStep;
                    Sprite("pose" + habit.icon, x - 112, y + 28, 58, false, 66);
                    Text((i == 0 ? "Now" : (i + 1).ToString()) + "   " + habit.title, x + 28, y - 8, 236, 20, i == 0 ? plum : ink);
                    Text(CeilToInt(i == 0 && g.busy ? g.stay : habit.duration) + " seconds", x + 28, y + 15, 226, 16, plum);
                }
                if (Button("Resume", 640, 574, 240, true, 50)) page = Page.Play;
                return;
            }
            float titleY = page == Page.Pause ? 196 : 152;
            Text(page == Page.Pause ? "Taking a break" : page == Page.Results ? (g.outcome == 1 ? "Bravo!" : "Caught or out of time") : g.l.name, 640, titleY, 680, 42, ink, true);
            if (page == Page.Pause)
            {
                if (Button("Resume", 640, 272, 310, true, 52)) page = Page.Play;
                if (Button(muted ? "Sound: Off" : "Sound: On", 640, 340, 310, false, 52)) { muted = !muted; music.mute = muted; if (!muted && !music.isPlaying) music.Play(); PlayerPrefs.SetInt("mute", muted ? 1 : 0); }
                if (Button("Restart", 640, 408, 310, false, 52)) Choose(level);
                if (Button("Chapters", 640, 476, 310, false, 52)) page = Page.Chapters;
#if !UNITY_WEBGL
                if (Button("Quit", 640, 538, 310, false, 52)) Application.Quit();
#endif
                return;
            }
            if (page == Page.Results)
            {
                for (int i = 0; i < 3; i++) Image(g.outcome > 0 && i < g.Stars ? "star1" : "star0", 494 + i * 98, 214, 92, 92);
                Text(g.landed + " pranks     " + g.score + " points", 640, 362, 640, 34);
                Text(g.outcome > 0 ? "A standing ovation!" : g.clock > 0 ? "Break sight and hide before he catches you." : "Try another route before time runs out.", 640, 434, 620, 22, plum);
                if (Button("Chapters", 492, 548, 244, false, 52)) page = Page.Chapters;
                if (Button(g.outcome > 0 && level < 9 ? "Next chapter" : "Retry", 788, 548, 244, true, 52)) Choose(g.outcome > 0 && level < 9 ? level + 1 : level);
                return;
            }
            Text("Land " + g.l.required + " pranks, then reach the front door", 640, 200, 680, 22, plum);
            int n = 0;
            foreach (var s in g.tasks)
            {
                float x = 468 + (n % 2) * 344, y = 254 + (n / 2) * 48; n++;
                Image("item" + s.id, x - 158, y - 18, 36, 36);
                Color tc = s.done ? new Color(0.16f, 0.62f, 0.32f) : s.armed ? plum : ink;
                Text((s.done ? "✓  " : s.armed ? "Set  " : "") + s.label, x + 18, y, 270, 20, tc);
                if (page == Page.Tasks && Hit(x - 158, y - 22, 326, 44)) { g.focus = s; page = Page.Play; g.Tell(s.found ? s.label : "Find " + s.item); }
            }
            Text("?  Search      !  Prank      ~  Hide      +  Distract", 640, 474, 655, 21);
            Text("Click to walk. Double-click to run. Space to sneak or leave.", 640, 506, 680, 19, plum);
            if (Button("Chapters", 496, 568, 236, false, 50)) page = Page.Chapters;
            if (Button(page == Page.Brief ? "Start" : "Resume", 784, 568, 236, true, 50)) page = Page.Play;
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

        Vector2 ToScreen(float gx, float gy)
        {
            var pt = GUI.matrix.MultiplyPoint3x4(new Vector3(gx, gy, 0));
            return new Vector2(pt.x, pt.y);
        }

        void DrawVisionCone()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (g.CrabtreeAsleep || g.stun > 0) return;
            EnsureConeMaterial();
            if (coneMat == null) return;

            V origin = ManPoint() + new V(0, 10);
            float range = g.SightRange;
            float halfAngle = Acos(Clamp(g.SightCos, -1f, 1f));
            float baseAngle = Atan2(g.man.dir.Y, g.man.dir.X);

            const int steps = 40;
            Vector2[] pts = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float ang = baseAngle - halfAngle + (2f * halfAngle * i / steps);
                V dir = new V(Cos(ang), Sin(ang));
                V farPt = origin + dir * range;
                float dist = range;
                if (g.Blocked(origin, farPt))
                {
                    float lo = 0f, hi = range;
                    for (int b = 0; b < 8; b++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        if (g.Blocked(origin, origin + dir * mid)) hi = mid; else lo = mid;
                    }
                    dist = lo;
                }
                V hit = origin + dir * dist;
                pts[i] = ToScreen(hit.X, hit.Y);
            }
            Vector2 oScr = ToScreen(origin.X, origin.Y);

            float alertT = Clamp01(Max(g.alarm, g.chase ? 1f : (g.investigate > 0 ? 0.35f : 0f)));
            float pulse = g.chase ? (0.06f * Sin(g.time * 12f)) : 0f;
            Color innerCol = Color.Lerp(new Color(1.00f, 0.78f, 0.16f, 0.46f), new Color(1.00f, 0.25f, 0.20f, 0.54f + pulse), alertT);
            Color outerCol = Color.Lerp(new Color(1.00f, 0.76f, 0.18f, 0.24f), new Color(1.00f, 0.26f, 0.18f, 0.30f + pulse), alertT);
            Color rimCol = Color.Lerp(new Color(1.00f, 0.68f, 0.06f, 0.88f), new Color(1.00f, 0.22f, 0.16f, 0.94f), alertT);

            GL.PushMatrix();
            coneMat.SetPass(0);
            GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);

            // Translucent fan
            GL.Begin(GL.TRIANGLES);
            for (int i = 0; i < steps; i++)
            {
                GL.Color(innerCol); GL.Vertex3(oScr.x, oScr.y, 0);
                GL.Color(outerCol); GL.Vertex3(pts[i].x, pts[i].y, 0);
                GL.Color(outerCol); GL.Vertex3(pts[i + 1].x, pts[i + 1].y, 0);
            }
            GL.End();

            // Crisp glowing border around the cone
            float rimW = Max(1.8f, 2.6f * scale);
            GL.Begin(GL.QUADS);
            GL.Color(rimCol);
            DrawThickSegment(oScr, pts[0], rimW);
            DrawThickSegment(oScr, pts[steps], rimW);
            for (int i = 0; i < steps; i++) DrawThickSegment(pts[i], pts[i + 1], rimW);
            GL.End();

            GL.PopMatrix();
        }

        static void DrawThickSegment(Vector2 a, Vector2 b, float thickness)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.001f) return;
            Vector2 n = new Vector2(-d.y, d.x) * (thickness * 0.5f / len);
            GL.Vertex3(a.x - n.x, a.y - n.y, 0);
            GL.Vertex3(a.x + n.x, a.y + n.y, 0);
            GL.Vertex3(b.x + n.x, b.y + n.y, 0);
            GL.Vertex3(b.x - n.x, b.y - n.y, 0);
        }

        void World()
        {
            Image("house" + level, 0, 0, 1280, 720, level == 8 ? new Color(.72f, .75f, .98f) : Color.white);
            foreach (var d in g.l.doors) DoorArt(d);
            if (g.landed < g.l.required) Sprite("trim3", exit.x, level == 1 ? 690 : 707, 90, false, 105);
            else
            {
                float pulse = 1f + 0.05f * Sin(g.time * 5f);
                Box(exit.x - 54 * pulse, 574, 108 * pulse, 44, "pill", new Color(.84f, 1f, .88f));
                Text("EXIT", exit.x, 596, 94, 24, new Color(.10f, .54f, .28f));
            }

            // Crisp click ripples
            foreach (var r in ripples)
            {
                float t = r.age / 0.38f;
                float sz = 12 + t * 34;
                Image("dot", r.x - sz / 2, r.y - sz / 2, sz, sz, new Color(1f, 0.96f, 0.80f, (1f - t) * 0.45f));
            }

            // Upgraded dotted walk path preview + destination ring
            if (g.pip.path.Count > 0)
            {
                V a = g.pip.pos;
                V dest = a;
                foreach (var end in g.pip.path)
                {
                    float len = V.Distance(a, end);
                    for (float k = (g.time * 42f) % 16f; k < len; k += 16f)
                    {
                        V p = V.Lerp(a, end, k / len);
                        Image("dot", p.X - 4f, p.Y - 2.5f, 8.5f, 8.5f, new Color(0.22f, 0.12f, 0.06f, 0.28f));
                        Image("dot", p.X - 4.5f, p.Y - 4.5f, 8.5f, 8.5f, new Color(1f, 1f, 0.98f, 0.94f));
                    }
                    a = end; dest = end;
                }
                float ringSz = 18f + 3f * Sin(g.time * 7f);
                Image("dot", dest.X - ringSz * 0.5f, dest.Y - ringSz * 0.5f, ringSz, ringSz, new Color(1f, 0.90f, 0.35f, 0.48f));
                Image("dot", dest.X - 4.5f, dest.Y - 4.5f, 9f, 9f, new Color(1f, 1f, 1f, 0.95f));
            }

            // Mr. Crabtree's wall-clipped golden/red vision cone on the floor
            DrawVisionCone();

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

            // Interactive pins with shadows, hover boost, and focus/armed pulse
            foreach (var t in g.l.hotspots)
            {
                if (t.done || t == g.hide) continue;
                var p = Pin(t);
                bool hover = page == Page.Play && Min(V.Distance(mouse, p), V.Distance(t.Pos, mouse)) < 32;
                float bob = Sin(g.time * 3.2f + t.x * 0.08f) * 2.5f;
                float x = p.X, y = p.Y + bob;
                if (t.type == "toy")
                {
                    float s = hover ? 28 : 24 + 2 * Sin(g.time * 4f + t.x);
                    Image("star1", x - s / 2, y - s / 2, s, s);
                    continue;
                }
                int id = t.armed ? 4 : t.type == "!" ? 0 : t.type == "?" ? 1 : t.type == "~" ? 2 : 3;
                bool lit = g.focus != null && (g.focus.found ? t == g.focus : t.contains != null && System.Array.IndexOf(t.contains, g.focus.id) >= 0);
                if (lit || t.armed)
                {
                    float halo = 50 + 6 * Sin(g.time * 5.5f);
                    Color hcol = t.armed ? new Color(0.32f, 0.92f, 0.52f, 0.45f) : new Color(1f, 0.91f, 0.36f, 0.72f);
                    Image("dot", x - halo / 2, y - halo / 2, halo, halo, hcol);
                }
                float sc = hover ? 1.12f : 1f;
                Image("dot", x - 14 * sc, y + 24 * sc, 28 * sc, 9 * sc, new Color(0.14f, 0.06f, 0.02f, 0.28f));
                Image("pin" + id, x - 23 * sc, y - 20 * sc, 46 * sc, 53 * sc);
                Text(t.armed ? "OK" : id == 3 ? "+" : t.type, x, y, 34 * sc, (int)(24 * sc), Color.white);
            }

            // Crabtree thought bubble & suspicion indicators
            V pos = ManPoint();
            if (g.chase || g.investigate > 0)
            {
                float pop = 1f + 0.12f * Abs(Sin(g.time * 10f));
                Color bcol = g.chase ? new Color(1f, 0.22f, 0.20f) : new Color(1f, 0.74f, 0.14f);
                Image("dot", pos.X - 18 * pop, pos.Y - 96 * pop, 36 * pop, 36 * pop, bcol);
                TextShadow(g.chase ? "!" : "?", pos.X, pos.Y - 78 * pop, 32, (int)(24 * pop), Color.white);
            }
            float bx = Clamp(pos.X + (pos.X < 1030 ? 98 : -98), 118, 1162), by = Clamp(pos.Y - 88, 118, 578);
            Image("dot", pos.X + (bx - pos.X) * .32f - 4, pos.Y - 45, 9, 9);
            Image("dot", pos.X + (bx - pos.X) * .54f - 7, pos.Y - 59, 14, 14);
            Box(bx - 107, by - 24, 214, 47, "pill");
            Text(g.thought, bx, by - 4, 190, 19);
            if (g.busy) Bar(bx - 73, by + 10, 146, 5, 1 - g.stay / g.habit.duration, plum);
            if (g.alarm > 0.02f) Bar(pos.X - 30, pos.Y - 50, 60, 8, g.alarm, Color.Lerp(new Color(1f, 0.78f, 0.15f), new Color(1f, 0.2f, 0.18f), g.alarm));
            if (g.target != null && g.work > 0) Bar(g.pip.pos.X - 34, g.pip.pos.Y - 50, 68, 8, g.work / g.needed, new Color(1, .8f, .15f));

            // Floating feedback popups
            foreach (var p in popups)
            {
                float t = Clamp01(p.age / p.life);
                float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
                float py = p.y - t * 38f;
                Color c = new Color(p.color.r, p.color.g, p.color.b, alpha);
                Text(p.text, p.x + 1.5f, py + 2f, 220, 23, new Color(0.14f, 0.05f, 0.18f, alpha * 0.8f));
                Text(p.text, p.x, py, 220, 23, c);
            }
        }

        V ManPoint()
        {
            if (!g.busy || (g.habit.key != "tv" && g.habit.key != "sleep")) return g.man.pos;
            return g.habit.seat.Pos;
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
            if (who == 2 && !a.moving) { key = g.bark > 0 ? "dog15" : "face8"; flip = false; TextShadow(g.bark > 0 ? "Woof!" : "z Z", p.X + 27, p.Y - 40 + bounce * 4, 76, 22, Color.white); }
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
                    case "sleep": frame = 8; h = 52; TextShadow("Zzz", p.X + 33, p.Y - 37, 80, 22, Color.white); break;
                    case "dinner": case "breakfast": case "dog": frame = t % 4 < 2 ? 6 : 7; break;
                    case "tea": frame = t % 5 < 3 ? 4 : 5; break;
                }
                key = "pose" + frame; bounce += Sin(t * 4) * 1.7f;
            }
            Image("dot", p.X - h * .34f, p.Y + h * .34f, h * .68f, h * .19f, new Color(.18f, .08f, .03f, .29f));
            Sprite(key, p.X, p.Y + h * .44f - bounce, h, flip, who == 2 ? 74 : 92);
        }

        V Pin(Spot s) => new V(s.x, Max(104, s.y - (s.type == "toy" ? 0 : s.prop >= 0 ? 54 : 20)));

        void Bar(float x, float y, float w, float h, float value, Color col)
        {
            RectFill(x - 1, y - 1, w + 2, h + 2, new Color(0.54f, 0.44f, 0.60f, 0.55f));
            RectFill(x, y, w, h, new Color(.84f, .78f, .88f));
            RectFill(x, y, w * Clamp01(value), h, col);
        }

        void DrawCheckbox(float x, float y, bool done, bool armed)
        {
            RectFill(x, y, 16, 16, done ? new Color(0.18f, 0.72f, 0.36f) : armed ? plum : new Color(0.56f, 0.45f, 0.64f));
            if (!done && !armed) RectFill(x + 2, y + 2, 12, 12, new Color(0.98f, 0.96f, 1f));
            else Text(done ? "✓" : "•", x + 8, y + 8, 16, 13, Color.white);
        }

        void Hud()
        {
            // Top-left checklist card with safe edge padding (x=20, y=16)
            Box(20, 16, 282, 114, "list");
            TextLeft(g.l.name, 36, 37, 232, 22, ink, true);
            Text("+", 284, 37, 24, 22, plum);
            TextLeft("Pranks " + g.landed + "/" + g.l.required, 36, 61, 220, 18, plum);
            int shown = 0;
            foreach (var s in g.tasks)
            {
                if (shown >= 2) break;
                if (s.done && g.tasks.Count > 2) continue;
                float ry = 85 + 23 * shown++;
                DrawCheckbox(36, ry - 8, s.done, s.armed);
                TextLeft(s.label, 58, ry, 232, 17, s.done ? new Color(0.32f, 0.56f, 0.38f) : ink);
            }
            if (Hit(16, 12, 290, 122)) { Cue(1); page = Page.Tasks; return; }

            // Top-center Timer pill
            Box(322, 16, 152, 54, "pill");
            int sec = CeilToInt(g.clock);
            bool lowTime = sec <= 30;
            Color tCol = lowTime ? (Sin(g.time * 8f) > 0 ? new Color(0.92f, 0.18f, 0.18f) : ink) : ink;
            Text((sec / 60).ToString("00") + ":" + (sec % 60).ToString("00"), 398, 43, 132, 30, tCol);

            // Audience bar pill
            Box(492, 16, 306, 54, "pill");
            TextLeft("Audience", 516, 31, 130, 18, ink);
            Text(g.score.ToString(), 756, 31, 64, 18, plum);
            Bar(516, 46, 256, 11, g.score / Max(1f, g.tasks.Count * 150f - 50), new Color(1, .80f, .14f));
            for (int j = 0; j < 3; j++) Image(g.landed >= g.l.required && j < g.Stars ? "star1" : "star0", 572 + j * 76, 36, 30, 30);

            // Rage / Plans pill
            Box(816, 16, 344, 54, "pill");
            Sprite("face4", 856, 68, 52);
            TextLeft(g.chase ? "Chasing!" : g.investigate > 0 ? "Listening..." : "Rage", 892, 31, 135, 18, g.chase ? new Color(0.92f, 0.18f, 0.18f) : ink);
            Text("Plans ›", 1110, 31, 78, 17, plum);
            Bar(892, 46, 244, 12, g.chase ? 1f : g.rage / 15f, new Color(0.95f, .27f, .30f));
            if (Hit(814, 14, 348, 58)) { Cue(1); page = Page.Plans; return; }

            // Pause button with comfortable right margin
            if (Button("II", 1218, 43, 62, false, 54)) { page = Page.Pause; return; }

            // Bottom-left Inventory slots with comfortable padding (x=22, y=636)
            int count = 0;
            foreach (var t in g.tasks) if (t.found && !t.armed && !t.done)
                {
                    float x = 22 + count++ * 68;
                    bool focused = g.focus == t;
                    Box(x, 636, 62, 62, "slot", focused ? new Color(1f, 0.94f, 0.68f) : Color.white);
                    Image("item" + t.id, x + 5, 641, 52, 52);
                    if (Hit(x, 636, 62, 62)) { Cue(1); g.focus = t; g.Tell(t.label); return; }
                }
            for (int i = count; i < 4; i++) Box(22 + i * 68, 636, 62, 62, "slot");

            // Bottom-right Tiptoe pill toggle (Bubble Trouble reference style) or Hide controls
            if (g.hide != null)
            {
                if (Button(g.fast ? "1x" : "3x", 942, 667, 88, g.fast, 56)) { g.fast = !g.fast; return; }
                if (Button("Leave • Space", 1126, 667, 246, true, 60)) { g.Leave(); return; }
                Box(456, 574, 368, 44, "pill");
                Text("Hidden  •  Click the floor to leave", 640, 596, 344, 19);
            }
            else
            {
                float tx = 1004, ty = 636, tw = 254, th = 62;
                bool hover = mouse.X >= tx && mouse.X <= tx + tw && mouse.Y >= ty && mouse.Y <= ty + th;
                Color pillCol = g.quiet
                    ? (hover ? new Color(0.68f, 0.45f, 0.96f) : new Color(0.60f, 0.37f, 0.90f))
                    : (hover ? new Color(0.84f, 0.76f, 0.95f) : new Color(0.77f, 0.68f, 0.90f));
                Box(tx, ty, tw, th, "pill", pillCol);
                Text("Tiptoe", tx + 86, ty + th * 0.5f, 130, 26, Color.white);

                // Sliding toggle switch track + knob
                float sx = tx + 174, sy = ty + 15, sw = 60, sh = 32;
                Color trackCol = Color.Lerp(new Color(0.56f, 0.48f, 0.66f), new Color(0.18f, 0.80f, 0.36f), tiptoeAnim);
                Image("pill", sx - 3, sy - 3, sw + 6, sh + 6, trackCol);
                float kx = Lerp(sx + 4, sx + sw - 28, tiptoeAnim);
                Image("dot", kx, sy + 4, 24, 24, Color.white);

                if (Hit(tx, ty, tw, th)) { Cue(1); g.quiet = !g.quiet; return; }
            }

            if (g.notice > 0) { Box(376, 548, 528, 46, "pill"); Text(g.message, 640, 571, 496, 20); }
            if (!clicked || mouse.X < 0 || mouse.X > 1280 || mouse.Y < 0 || mouse.Y > 720) return;

            ripples.Add(new Ripple { x = mouse.X, y = mouse.Y, age = 0 });
            if (g.landed >= g.l.required && V.Distance(exit.Pos, mouse) < 62) { g.Go(exit.Pos, exit); return; }
            float best = 34; Spot pick = null;
            foreach (var t in g.l.hotspots)
            {
                if (t.done) continue;
                float d = Min(V.Distance(mouse, Pin(t)), V.Distance(t.Pos, mouse));
                if (d < best) { best = d; pick = t; }
            }
            if (pick == null && g.hide == null) foreach (var d in g.l.doors) if (V.Distance(mouse, d.Pos) < 40)
                    {
                        d.hold = d.open > .5f ? 0 : 4; Cue(1); return;
                    }
            bool rush = Time.unscaledTime - lastTap < .34f && V.Distance(previous, mouse) < 56;
            previous = mouse; lastTap = Time.unscaledTime;
            g.Go(pick == null ? mouse : pick.Pos, pick, rush);
        }
    }
}
