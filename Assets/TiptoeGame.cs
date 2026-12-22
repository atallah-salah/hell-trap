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
        struct Particle { public float x, y, vx, vy, size, age, life; public Color color; public int kind; } // 0=dot, 1=star, 2=ring
        struct FlyingItem { public int id; public float sx, sy, ex, ey, age, life; }

        const float WORLD_W = 1280f, WORLD_H = 720f;

        Page page, lastModalPage;
        Campaign campaign;
        Session g;
        int level;
        Font font, book;
        AudioSource audioFx, music;
        AudioClip[] clips = new AudioClip[6];
        bool muted, audioUnlocked;
        Dictionary<string, Texture2D> assets = new Dictionary<string, Texture2D>();
        GUIStyle style, leftStyle, rightStyle;
        Material glMat;

        // Camera state (world coords, zoomed & smoothly centered on Pip)
        V camPos = new V(WORLD_W * 0.5f, WORLD_H * 0.5f);
        float camZoom => Max(Screen.width / WORLD_W, Screen.height / WORLD_H) * 1.55f;

        // Responsive UI coordinate space (fills 100% of screen, zero letterbox)
        float uiScale => Clamp(Min(Screen.width / 1280f, Screen.height / 720f), 0.45f, 4.0f);
        float uiW => Screen.width / uiScale;
        float uiH => Screen.height / uiScale;

        // Animation & juice state
        List<Popup> popups = new List<Popup>();
        List<Particle> particles = new List<Particle>();
        List<FlyingItem> flyingItems = new List<FlyingItem>();
        float shakeTime, shakeMag;
        float tiptoeAnim, modalAnim = 1f, resultsAnim;
        float displayScoreFill, displayRageFill, invBounce;
        float pipStepEmit, manStepEmit, decoyRingEmit, sleepZEmit;
        float homeTime;

        // Palette (crisp modern casual UI)
        Color ink = new Color32(54, 34, 68, 255);
        Color mutedInk = new Color32(118, 96, 136, 255);
        Color plum = new Color32(116, 62, 198, 255);
        Color plumDark = new Color32(84, 38, 154, 255);
        Color cardFill = new Color(0.985f, 0.975f, 0.960f, 0.965f);
        Color cardBorder = new Color(0.83f, 0.78f, 0.87f, 0.95f);
        Color gold = new Color32(255, 198, 42, 255);

        Vector2 screenMouse;
        V uiMouse, worldMouse, previousWorld;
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

        void EnsureGLMaterial()
        {
            if (glMat != null) return;
            var sh = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default");
            if (sh == null) return;
            glMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            glMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            glMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            glMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            glMat.SetInt("_ZWrite", 0);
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

        void SetPage(Page p)
        {
            page = p;
            if (p != Page.Play && p != Page.Home) { modalAnim = 0f; lastModalPage = p; }
            if (p == Page.Results) resultsAnim = 0f;
        }

        void SpawnPopup(string text, V pos, Color col, float life = 1.45f)
        {
            popups.Add(new Popup { text = text, x = pos.X, y = pos.Y - 46, age = 0, life = life, color = col });
        }

        void SpawnBurst(V pos, Color col, int count, int kind = 1, float speed = 95f)
        {
            for (int i = 0; i < count; i++)
            {
                float ang = (2f * PI * i / count) + Random.Range(-0.28f, 0.28f);
                float spd = speed * Random.Range(0.55f, 1.25f);
                particles.Add(new Particle
                {
                    x = pos.X, y = pos.Y - 14,
                    vx = Cos(ang) * spd, vy = Sin(ang) * spd - 26f,
                    size = kind == 1 ? Random.Range(10f, 17f) : Random.Range(5f, 10f),
                    age = 0, life = Random.Range(0.45f, 0.85f),
                    color = col, kind = kind
                });
            }
        }

        void SpawnRing(V pos, Color col, float maxSize = 68f, float life = 0.55f)
        {
            particles.Add(new Particle { x = pos.X, y = pos.Y, vx = maxSize, vy = 0, size = 10f, age = 0, life = life, color = col, kind = 2 });
        }

        void Shake(float mag, float dur = 0.24f)
        {
            shakeMag = Max(shakeMag, mag);
            shakeTime = Max(shakeTime, dur);
        }

        Vector2 WorldToScreen(V w)
        {
            float z = camZoom;
            return new Vector2((w.X - camPos.X) * z + Screen.width * 0.5f, (w.Y - camPos.Y) * z + Screen.height * 0.5f);
        }

        V ScreenToWorld(Vector2 s)
        {
            float z = camZoom;
            return new V((s.x - Screen.width * 0.5f) / z + camPos.X, (s.y - Screen.height * 0.5f) / z + camPos.Y);
        }

        V ClampCamera(V target)
        {
            float z = camZoom;
            float halfW = (Screen.width * 0.5f) / z;
            float halfH = (Screen.height * 0.5f) / z;
            float minX = Min(WORLD_W * 0.5f, halfW);
            float maxX = Max(WORLD_W * 0.5f, WORLD_W - halfW);
            float minY = Min(WORLD_H * 0.5f, halfH);
            float maxY = Max(WORLD_H * 0.5f, WORLD_H - halfH);
            return new V(Clamp(target.X, minX, maxX), Clamp(target.Y, minY, maxY));
        }

        void Choose(int i)
        {
            level = i;
            g = new Session(campaign.levels[i]);
            g.sound = Cue;
            g.onFeedback = (kind, msg, pos) =>
            {
                if (kind == 0) { SpawnPopup(msg, pos, new Color(0.18f, 0.68f, 0.98f)); SpawnBurst(pos, new Color(0.35f, 0.82f, 1f), 10, 1, 78f); }
                else if (kind == 1) { SpawnPopup(msg, pos, new Color(0.16f, 0.78f, 0.42f)); SpawnBurst(pos, new Color(0.30f, 0.92f, 0.52f), 10, 1, 74f); }
                else if (kind == 2)
                {
                    SpawnPopup(msg, pos, gold, 1.8f);
                    SpawnBurst(pos, gold, 16, 1, 130f);
                    SpawnBurst(pos, new Color(1f, 0.42f, 0.36f), 10, 0, 115f);
                    Shake(6.5f, 0.30f);
                }
                else if (kind == 3) { SpawnPopup(msg, pos, new Color(0.72f, 0.46f, 1f)); SpawnRing(pos, new Color(0.72f, 0.46f, 1f, 0.85f), 90f, 0.55f); }
                else if (kind == 4) { SpawnPopup(msg, pos, new Color(1f, 0.24f, 0.22f), 1.3f); SpawnRing(pos, new Color(1f, 0.24f, 0.22f, 0.85f), 84f, 0.45f); Shake(4f, 0.20f); }
            };
            g.onItemsFound = (ids, pos) =>
            {
                Vector2 scr = WorldToScreen(pos);
                float startUiX = scr.x / uiScale;
                float startUiY = scr.y / uiScale;
                int slotIdx = 0;
                foreach (var t in g.tasks) if (t.found && !t.armed && !t.done) slotIdx++;
                int baseSlot = Max(0, slotIdx - ids.Length);
                for (int k = 0; k < ids.Length; k++)
                {
                    float endX = 18 + (baseSlot + k) * 64 + 28;
                    float endY = uiH - 44;
                    flyingItems.Add(new FlyingItem { id = ids[k], sx = startUiX, sy = startUiY, ex = endX, ey = endY, age = -k * 0.08f, life = 0.52f });
                }
                invBounce = 1f;
            };
            exit = new Spot { type = "exit", x = g.l.exit.x, y = g.l.exit.y, prop = -1 };
            popups.Clear();
            particles.Clear();
            flyingItems.Clear();
            shakeTime = 0; shakeMag = 0;
            displayScoreFill = 0; displayRageFill = 0; invBounce = 0;
            tiptoeAnim = g.quiet ? 1 : 0;
            camPos = ClampCamera(g.pip.pos);
            SetPage(Page.Brief);
            lastTap = -1;
        }

        void Update()
        {
            float udt = Min(.05f, Time.unscaledDeltaTime);
            homeTime += udt;
            if (shakeTime > 0) shakeTime = Max(0, shakeTime - udt);
            if (modalAnim < 1f) modalAnim = Min(1f, modalAnim + udt * 5.8f);
            if (page == Page.Results) resultsAnim += udt;
            if (invBounce > 0) invBounce = Max(0, invBounce - udt * 3.5f);

            for (int i = popups.Count - 1; i >= 0; i--)
            {
                var p = popups[i]; p.age += udt;
                if (p.age >= p.life) popups.RemoveAt(i); else popups[i] = p;
            }
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var p = particles[i]; p.age += udt;
                if (p.kind != 2) { p.x += p.vx * udt; p.y += p.vy * udt; p.vx *= 0.94f; p.vy = p.vy * 0.94f + (p.kind == 1 ? 60f * udt : 0f); }
                if (p.age >= p.life) particles.RemoveAt(i); else particles[i] = p;
            }
            for (int i = flyingItems.Count - 1; i >= 0; i--)
            {
                var f = flyingItems[i]; f.age += udt;
                if (f.age >= f.life) { flyingItems.RemoveAt(i); invBounce = 1f; }
                else flyingItems[i] = f;
            }

            if (g != null)
            {
                tiptoeAnim = MoveTowards(tiptoeAnim, g.quiet ? 1f : 0f, udt * 7.5f);
                float targetScore = Clamp01(g.score / Max(1f, g.tasks.Count * 150f - 50f));
                float targetRage = Clamp01(g.chase ? 1f : g.rage / 15f);
                displayScoreFill = Lerp(displayScoreFill, targetScore, 1f - Exp(-8f * udt));
                displayRageFill = Lerp(displayRageFill, targetRage, 1f - Exp(-10f * udt));

                // Smooth camera follow centered on Pip (clamped cleanly to house bounds)
                V focusTarget = g.hide != null ? g.hide.Pos : (g.pip.pos + (g.pip.moving ? g.pip.dir * 26f : V.Zero));
                V clampedTarget = ClampCamera(focusTarget);
                camPos = V.Lerp(camPos, clampedTarget, 1f - Exp(-7.5f * udt));
                camPos = ClampCamera(camPos);
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (page == Page.Play) SetPage(Page.Pause);
                else if (page == Page.Pause || page == Page.Tasks || page == Page.Plans) SetPage(Page.Play);
                else if (page == Page.Brief || page == Page.Results) SetPage(Page.Chapters);
                else if (page == Page.Chapters) SetPage(Page.Home);
            }
            if (page != Page.Play) return;
            if (Input.GetKeyDown(KeyCode.Space)) { if (g.hide != null) g.Leave(); else g.quiet = !g.quiet; }

            float dt = Min(.1f, Time.deltaTime) * (g.fast && g.hide != null ? 3 : 1);
            while (dt > 0) { float step = Min(dt, .02f); g.Tick(step); dt -= step; }

            // Ambient gameplay particle emitters
            if (g.hide == null && g.pip.moving)
            {
                pipStepEmit -= udt;
                if (pipStepEmit <= 0)
                {
                    if (g.run && !g.quiet)
                    {
                        pipStepEmit = 0.08f;
                        particles.Add(new Particle { x = g.pip.pos.X + Random.Range(-6f, 6f), y = g.pip.pos.Y + 24, vx = -g.pip.dir.X * 24f + Random.Range(-10f, 10f), vy = -g.pip.dir.Y * 18f - 8f, size = Random.Range(7f, 12f), age = 0, life = 0.36f, color = new Color(0.96f, 0.90f, 0.80f, 0.65f), kind = 0 });
                    }
                    else if (g.quiet)
                    {
                        pipStepEmit = 0.16f;
                        particles.Add(new Particle { x = g.pip.pos.X, y = g.pip.pos.Y + 26, vx = 0, vy = 0, size = 6f, age = 0, life = 0.55f, color = new Color(0.84f, 0.72f, 1f, 0.55f), kind = 0 });
                    }
                }
            }
            if (g.chase && g.man.moving)
            {
                manStepEmit -= udt;
                if (manStepEmit <= 0)
                {
                    manStepEmit = 0.09f;
                    particles.Add(new Particle { x = g.man.pos.X + Random.Range(-7f, 7f), y = g.man.pos.Y + 28, vx = -g.man.dir.X * 28f, vy = -10f, size = Random.Range(9f, 14f), age = 0, life = 0.35f, color = new Color(1f, 0.85f, 0.72f, 0.6f), kind = 0 });
                }
            }
            decoyRingEmit -= udt;
            if (decoyRingEmit <= 0)
            {
                decoyRingEmit = 0.42f;
                foreach (var t in g.l.hotspots)
                    if (t.type == "♪" && t.ring > g.time)
                        SpawnRing(t.Pos, new Color(0.68f, 0.40f, 1f, 0.82f), 96f, 0.65f);
                if (g.bark > 0) SpawnRing(g.dog.pos, new Color(1f, 0.76f, 0.25f, 0.85f), 88f, 0.52f);
            }

            if (g.outcome != 0)
            {
                if (g.outcome < 0) Shake(7f, 0.32f);
                SetPage(Page.Results);
                if (g.outcome > 0) { PlayerPrefs.SetInt("stars" + level, Max(g.Stars, PlayerPrefs.GetInt("stars" + level))); PlayerPrefs.Save(); }
            }
        }

        void OnApplicationFocus(bool yes)
        {
#if !UNITY_WEBGL
            if (!yes && page == Page.Play) SetPage(Page.Pause);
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

        // Crisp vector-sharp rounded rect (NO stretched oval PNGs!)
        void RoundRect(float x, float y, float w, float h, float r, Color fill)
        {
            float cr = Min(r, Min(w, h) * 0.5f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, fill, Vector4.zero, new Vector4(cr, cr, cr, cr));
        }

        void RoundBorder(float x, float y, float w, float h, float r, float bw, Color col)
        {
            float cr = Min(r, Min(w, h) * 0.5f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, col, new Vector4(bw, bw, bw, bw), new Vector4(cr, cr, cr, cr));
        }

        void Card(float x, float y, float w, float h, float r = 10f, Color? fill = null, Color? border = null)
        {
            RoundRect(x, y + 3, w, h, r, new Color(0.10f, 0.04f, 0.16f, 0.22f));
            RoundRect(x, y, w, h, r, fill ?? cardFill);
            RoundBorder(x, y, w, h, r, 1.5f, border ?? cardBorder);
        }

        void Sprite(string key, float x, float feet, float h, bool flip = false, float max = 120, float sx = 1f, float sy = 1f)
        {
            var a = Art(key); if (a == null) return;
            float w = Min(max, h * a.width / a.height);
            var m = GUI.matrix;
            if (flip || sx != 1f || sy != 1f)
                GUI.matrix = m * Matrix4x4.Translate(new Vector3(x, feet, 0)) * Matrix4x4.Scale(new Vector3((flip ? -1f : 1f) * sx, sy, 1f)) * Matrix4x4.Translate(new Vector3(-x, -feet, 0));
            Image(key, x - w / 2, feet - h, w, h);
            GUI.matrix = m;
        }

        void Text(string value, float x, float y, float w, int size = 20, Color? color = null, bool serif = false)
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

        void TextRight(string value, float x, float y, float w, int size = 18, Color? color = null, bool serif = false)
        {
            rightStyle.font = serif ? book : font; rightStyle.fontSize = size;
            rightStyle.normal.textColor = color ?? ink;
            var content = new GUIContent(value);
            float tw = rightStyle.CalcSize(content).x;
            if (tw > w) rightStyle.fontSize = Max(10, (int)(size * w / tw));
            GUI.Label(new Rect(x - w, y - size, w, 2 * size), content, rightStyle);
        }

        void TextShadow(string value, float x, float y, float w, int size, Color color, bool serif = false)
        {
            Text(value, x + 1.5f, y + 2f, w, size, new Color(0.10f, 0.04f, 0.14f, 0.78f), serif);
            Text(value, x, y, w, size, color, serif);
        }

        bool HitUI(float x, float y, float w, float h)
        {
            if (!clicked || uiMouse.X < x || uiMouse.Y < y || uiMouse.X > x + w || uiMouse.Y > y + h) return false;
            clicked = false; return true;
        }

        bool Button(string label, float cx, float cy, float w, bool primary = false, float h = 46, float r = 10f)
        {
            float x = cx - w * 0.5f, y = cy - h * 0.5f;
            bool hover = uiMouse.X >= x && uiMouse.X <= x + w && uiMouse.Y >= y && uiMouse.Y <= y + h;
            float lift = hover ? -1.5f : 0f;
            if (primary)
            {
                RoundRect(x, y + 3, w, h, r, plumDark);
                RoundRect(x, y + lift, w, h, r, hover ? new Color(0.50f, 0.29f, 0.84f) : plum);
                RoundBorder(x, y + lift, w, h, r, 1.5f, new Color(0.66f, 0.46f, 0.96f, 0.65f));
                Text(label, cx, cy + lift, w - 20, h >= 52 ? 22 : 19, Color.white);
            }
            else
            {
                RoundRect(x, y + 2.5f, w, h, r, new Color(0.12f, 0.05f, 0.18f, 0.16f));
                RoundRect(x, y + lift, w, h, r, hover ? Color.white : cardFill);
                RoundBorder(x, y + lift, w, h, r, 1.5f, hover ? plum : cardBorder);
                Text(label, cx, cy + lift, w - 20, h >= 52 ? 21 : 19, ink);
            }
            if (HitUI(x, y, w, h)) { Cue(1); return true; }
            return false;
        }

        void Dim(float alpha = 0.50f) { RoundRect(0, 0, uiW, uiH, 0, new Color(0.10f, 0.05f, 0.15f, alpha)); }

        // Marker visibility helpers
        bool HasUnfoundItems(Spot s)
        {
            if (s.contains == null || s.contains.Length == 0) return false;
            foreach (var t in g.tasks)
                if (!t.found && System.Array.IndexOf(s.contains, t.id) >= 0) return true;
            return false;
        }

        bool IsSpotInteractive(Spot s)
        {
            if (s.done || s == g.hide) return false;
            if (s.type == "?") return HasUnfoundItems(s);
            if (s.type == "!") return !s.armed;
            if (s.type == "♪") return s.until <= g.time;
            if (s.type == "toy") return s.until <= g.time;
            return true;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint && Event.current.type != EventType.MouseDown) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
                leftStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, wordWrap = false };
                rightStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, wordWrap = false };
            }
            clicked = Event.current.type == EventType.MouseDown && Event.current.button == 0;
            if (clicked) UnlockAudio();

            screenMouse = Event.current.mousePosition;
            uiMouse = new V(screenMouse.x / uiScale, screenMouse.y / uiScale);
            worldMouse = ScreenToWorld(screenMouse);

            var oldMat = GUI.matrix;
            if (page == Page.Home || page == Page.Chapters)
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1));
                Menu();
            }
            else
            {
                float sx = 0, sy = 0;
                if (shakeTime > 0 && page == Page.Play)
                {
                    float k = shakeTime / 0.30f;
                    sx = Sin(Time.unscaledTime * 75f) * shakeMag * k;
                    sy = Cos(Time.unscaledTime * 61f) * shakeMag * k;
                }
                float z = camZoom;
                float tx = Screen.width * 0.5f - camPos.X * z + sx * z;
                float ty = Screen.height * 0.5f - camPos.Y * z + sy * z;

                // 1. World pass (zoomed, camera-centered on Pip, fills 100% of screen)
                GUI.matrix = Matrix4x4.TRS(new Vector3(tx, ty, 0), Quaternion.identity, new Vector3(z, z, 1));
                World();

                // 2. UI pass (anchored to real screen edges, zero letterbox)
                GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1));
                if (page == Page.Play)
                {
                    Hud();
                    DrawFlyingItems();
                }
                else
                {
                    Dim(0.52f);
                    Overlay();
                }
            }
            GUI.matrix = oldMat;
        }

        void DrawCoverTexture(string key, float panX = 0, float panY = 0, float extraZoom = 1f)
        {
            var tex = Art(key); if (tex == null) return;
            float imgAspect = (float)tex.width / tex.height;
            float viewAspect = uiW / uiH;
            float w, h;
            if (viewAspect > imgAspect) { w = uiW * extraZoom; h = w / imgAspect; }
            else { h = uiH * extraZoom; w = h * imgAspect; }
            float x = (uiW - w) * 0.5f + panX;
            float y = (uiH - h) * 0.5f + panY;
            GUI.DrawTexture(new Rect(x, y, w, h), tex);
        }

        void Menu()
        {
            // Full-bleed animated background with gentle cinematic pan (zero black bars)
            float panX = Sin(homeTime * 0.25f) * 16f;
            float panY = Cos(homeTime * 0.19f) * 8f;
            DrawCoverTexture("title", panX, panY, 1.06f);

            // Subtle warm plum vignette so foreground UI pops cleanly
            RoundRect(0, 0, uiW, uiH, 0, new Color(0.11f, 0.05f, 0.16f, 0.24f));

            float cx = uiW * 0.5f;
            if (page == Page.Home)
            {
                int totalStars = 0;
                for (int i = 0; i < 10; i++) totalStars += PlayerPrefs.GetInt("stars" + i);
                int nextCh = 0;
                while (nextCh < 9 && PlayerPrefs.GetInt("stars" + nextCh) > 0) nextCh++;

                // Compact frosted hero card centered cleanly
                float cardW = Min(410f, uiW - 48f), cardH = 336f;
                float cy = uiH * 0.5f;
                Card(cx - cardW * 0.5f, cy - cardH * 0.5f, cardW, cardH, 14f, new Color(0.985f, 0.975f, 0.960f, 0.92f), new Color(0.84f, 0.78f, 0.90f, 0.95f));

                // Eyebrow tag
                RoundRect(cx - 88, cy - 134, 176, 24, 6f, new Color(0.45f, 0.24f, 0.78f, 0.14f));
                Text("STEALTH PRANK PUZZLE", cx, cy - 122, 168, 12, plum);

                // Bold crisp title
                Text("HELL TRAP", cx, cy - 72, cardW - 40, 56, ink, true);
                Text("Tiptoe Tricks", cx, cy - 30, cardW - 60, 20, mutedInk, true);

                // Subtle divider
                RoundRect(cx - 90, cy - 8, 180, 2, 1f, new Color(0.82f, 0.76f, 0.88f, 0.75f));

                // Primary & secondary crisp buttons (10px radius)
                string playLabel = totalStars > 0 ? ("Continue  •  Ch. " + (nextCh + 1)) : "Play";
                if (Button(playLabel, cx, cy + 38, cardW - 72, true, 54, 10f)) Choose(nextCh);
                if (Button("Chapters", cx, cy + 100, cardW - 72, false, 44, 10f)) SetPage(Page.Chapters);

                // Star progress footer
                Image("star1", cx - 54, cy + 131, 20, 20);
                TextLeft(totalStars + " / 30 Stars", cx - 28, cy + 141, 130, 15, mutedInk);
                return;
            }

            // Chapters modal (crisp 14px radius, smooth scale-in)
            Dim(0.48f);
            float t = EaseOutBack(modalAnim);
            float mw = Min(980f, uiW - 48f), mh = Min(496f, uiH - 48f);
            float mx = cx - mw * 0.5f, my = uiH * 0.5f - mh * 0.5f;
            var prev = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(Lerp(0.94f, 1f, t), Lerp(0.94f, 1f, t)), new Vector2(cx, uiH * 0.5f));

            Card(mx, my, mw, mh, 14f);
            Text("Choose a Chapter", cx, my + 42, mw - 60, 34, ink, true);
            RoundRect(mx + 32, my + 68, mw - 64, 1.5f, 1f, cardBorder);

            float padX = 28f, gap = 12f;
            float slotW = (mw - padX * 2 - gap * 4) / 5f;
            float slotH = 148f;
            for (int i = 0; i < 10; i++)
            {
                int col = i % 5, row = i / 5;
                float sx = mx + padX + col * (slotW + gap);
                float sy = my + 86 + row * (slotH + 14);
                bool hover = uiMouse.X >= sx && uiMouse.X <= sx + slotW && uiMouse.Y >= sy && uiMouse.Y <= sy + slotH;
                RoundRect(sx, sy + 2, slotW, slotH, 10f, new Color(0.12f, 0.05f, 0.18f, 0.10f));
                RoundRect(sx, sy, slotW, slotH, 10f, hover ? Color.white : new Color(0.96f, 0.945f, 0.975f, 1f));
                RoundBorder(sx, sy, slotW, slotH, 10f, hover ? 2f : 1.5f, hover ? plum : cardBorder);

                RoundRect(sx + 10, sy + 10, 30, 22, 6f, new Color(0.45f, 0.24f, 0.78f, 0.14f));
                Text((i + 1).ToString(), sx + 25, sy + 21, 28, 14, plum);
                Text(campaign.levels[i].name, sx + slotW * 0.5f, sy + 68, slotW - 18, 17, ink);
                int stars = PlayerPrefs.GetInt("stars" + i);
                for (int k = 0; k < 3; k++) Image(k < stars ? "star1" : "star0", sx + slotW * 0.5f - 42 + k * 28, sy + 98, 26, 26);
                if (HitUI(sx, sy, slotW, slotH)) { Cue(1); Choose(i); }
            }
            if (Button("Back", cx, my + mh - 36, 176, false, 42, 10f)) SetPage(Page.Home);
            GUI.matrix = prev;
        }

        static float EaseOutBack(float x)
        {
            float c1 = 1.70158f, c3 = c1 + 1f;
            float u = Clamp01(x) - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        void Overlay()
        {
            float cx = uiW * 0.5f, cy = uiH * 0.5f;
            float t = EaseOutBack(modalAnim);
            var prev = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(Lerp(0.94f, 1f, t), Lerp(0.94f, 1f, t)), new Vector2(cx, cy));

            float mw = page == Page.Pause ? Min(420f, uiW - 40f) : Min(700f, uiW - 44f);
            float mh = page == Page.Pause ? 344f : page == Page.Results ? 390f : 454f;
            float mx = cx - mw * 0.5f, my = cy - mh * 0.5f;

            Card(mx, my, mw, mh, 14f);

            if (page == Page.Plans)
            {
                Text("Crabtree’s Routine", cx, my + 38, mw - 60, 32, ink, true);
                RoundRect(mx + 28, my + 62, mw - 56, 1.5f, 1f, cardBorder);
                int count = g.l.routine.Length;
                float rowStep = count > 6 ? 68 : 78;
                for (int i = 0; i < count; i++)
                {
                    var habit = g.l.routine[(i + g.index) % count];
                    float rx = mx + 28 + (i % 2) * ((mw - 68) * 0.5f + 12);
                    float ry = my + 78 + (i / 2) * rowStep;
                    float rw = (mw - 68) * 0.5f;
                    RoundRect(rx, ry, rw, rowStep - 10, 8f, i == 0 ? new Color(0.45f, 0.24f, 0.78f, 0.10f) : new Color(0.95f, 0.935f, 0.965f, 1f));
                    RoundBorder(rx, ry, rw, rowStep - 10, 8f, 1f, i == 0 ? plum : cardBorder);
                    Sprite("pose" + habit.icon, rx + 36, ry + rowStep - 14, 52, false, 56);
                    TextLeft((i == 0 ? "NOW  •  " : (i + 1) + ".  ") + habit.title, rx + 72, ry + 22, rw - 82, 17, i == 0 ? plum : ink);
                    TextLeft(CeilToInt(i == 0 && g.busy ? g.stay : habit.duration) + "s", rx + 72, ry + 43, rw - 82, 14, mutedInk);
                }
                if (Button("Resume", cx, my + mh - 36, 200, true, 44, 10f)) SetPage(Page.Play);
                GUI.matrix = prev;
                return;
            }

            string title = page == Page.Pause ? "Paused"
                : page == Page.Results ? (g.outcome == 1 ? "Bravo!" : "Busted!")
                : g.l.name;
            Text(title, cx, my + 38, mw - 56, 34, ink, true);
            RoundRect(mx + 28, my + 64, mw - 56, 1.5f, 1f, cardBorder);

            if (page == Page.Pause)
            {
                float bw = mw - 72;
                if (Button("Resume", cx, my + 108, bw, true, 46, 10f)) SetPage(Page.Play);
                if (Button(muted ? "Sound: Off" : "Sound: On", cx, my + 166, bw, false, 44, 10f)) { muted = !muted; music.mute = muted; if (!muted && !music.isPlaying) music.Play(); PlayerPrefs.SetInt("mute", muted ? 1 : 0); }
                if (Button("Restart Chapter", cx, my + 224, bw, false, 44, 10f)) Choose(level);
                if (Button("Chapters", cx, my + 282, bw, false, 44, 10f)) SetPage(Page.Chapters);
                GUI.matrix = prev;
                return;
            }

            if (page == Page.Results)
            {
                for (int i = 0; i < 3; i++)
                {
                    bool earned = g.outcome > 0 && i < g.Stars;
                    float pop = earned ? EaseOutBack(Clamp01((resultsAnim - i * 0.16f) * 3.2f)) : 1f;
                    float sz = 78f * pop;
                    Image(earned ? "star1" : "star0", cx - 96 + i * 96 - sz * 0.5f, my + 130 - sz * 0.5f, sz, sz);
                }
                Text(g.landed + " Pranks   •   " + g.score + " Points", cx, my + 216, mw - 60, 28, ink);
                Text(g.outcome > 0 ? "A standing ovation!" : g.clock > 0 ? "Break line of sight and hide before he catches you." : "Try another route before time runs out.", cx, my + 264, mw - 80, 19, mutedInk);
                if (Button("Chapters", cx - 122, my + mh - 46, 214, false, 46, 10f)) SetPage(Page.Chapters);
                if (Button(g.outcome > 0 && level < 9 ? "Next Chapter" : "Retry", cx + 122, my + mh - 46, 214, true, 46, 10f)) Choose(g.outcome > 0 && level < 9 ? level + 1 : level);
                GUI.matrix = prev;
                return;
            }

            // Brief / Tasks modal
            Text("Land " + g.l.required + " pranks, then reach the front door", cx, my + 88, mw - 60, 18, plum);
            int n = 0;
            float colW = (mw - 68) * 0.5f;
            foreach (var s in g.tasks)
            {
                float rx = mx + 28 + (n % 2) * (colW + 12);
                float ry = my + 112 + (n / 2) * 50; n++;
                bool hover = page == Page.Tasks && uiMouse.X >= rx && uiMouse.X <= rx + colW && uiMouse.Y >= ry && uiMouse.Y <= ry + 42;
                RoundRect(rx, ry, colW, 42, 8f, hover ? Color.white : new Color(0.955f, 0.94f, 0.97f, 1f));
                RoundBorder(rx, ry, colW, 42, 8f, 1f, s.done ? new Color(0.22f, 0.72f, 0.40f) : hover ? plum : cardBorder);
                Image("item" + s.id, rx + 8, ry + 5, 32, 32);
                Color tc = s.done ? new Color(0.16f, 0.60f, 0.32f) : s.armed ? plum : ink;
                TextLeft((s.done ? "✓ " : s.armed ? "Armed • " : "") + s.label, rx + 46, ry + 21, colW - 54, 17, tc);
                if (page == Page.Tasks && HitUI(rx, ry, colW, 42)) { Cue(1); g.focus = s; SetPage(Page.Play); g.Tell(s.found ? s.label : "Find " + s.item); }
            }
            RoundRect(mx + 28, my + mh - 122, mw - 56, 44, 8f, new Color(0.45f, 0.24f, 0.78f, 0.08f));
            Text("? Search    •    ! Prank    •    ~ Hide    •    + Distract", cx, my + mh - 108, mw - 80, 15, ink);
            Text("Click to walk  •  Double-click to run  •  Space to sneak or leave", cx, my + mh - 89, mw - 80, 14, mutedInk);
            if (Button("Chapters", cx - 118, my + mh - 38, 210, false, 44, 10f)) SetPage(Page.Chapters);
            if (Button(page == Page.Brief ? "Start" : "Resume", cx + 118, my + mh - 38, 210, true, 44, 10f)) SetPage(Page.Play);
            GUI.matrix = prev;
        }

        void DoorArt(Door d)
        {
            float x = d.x, y = d.y;
            var m = GUI.matrix;
            Matrix4x4 cur = m;
            if (d.vertical)
            {
                cur = cur * Matrix4x4.Translate(new Vector3(x, y, 0)) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, 90)) * Matrix4x4.Translate(new Vector3(-x, -y, 0));
                GUI.matrix = cur;
            }
            Image("sill", x - 49, y - 21, 98, 43);
            float swing = (d.vertical ? -1 : 1) * d.sign * 89 * SmoothStep(0, 1, d.open);
            GUI.matrix = cur * Matrix4x4.Translate(new Vector3(x - 42, y, 0)) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, swing)) * Matrix4x4.Translate(new Vector3(-(x - 42), -y, 0));
            Image("door", x - 44, y - 15, 88, 29);
            GUI.matrix = m;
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
            EnsureGLMaterial();
            if (glMat == null) return;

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
            Color innerCol = Color.Lerp(new Color(1.00f, 0.78f, 0.16f, 0.44f), new Color(1.00f, 0.25f, 0.20f, 0.52f + pulse), alertT);
            Color outerCol = Color.Lerp(new Color(1.00f, 0.76f, 0.18f, 0.22f), new Color(1.00f, 0.26f, 0.18f, 0.28f + pulse), alertT);
            Color rimCol = Color.Lerp(new Color(1.00f, 0.68f, 0.06f, 0.88f), new Color(1.00f, 0.22f, 0.16f, 0.94f), alertT);

            GL.PushMatrix();
            glMat.SetPass(0);
            GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);

            GL.Begin(GL.TRIANGLES);
            for (int i = 0; i < steps; i++)
            {
                GL.Color(innerCol); GL.Vertex3(oScr.x, oScr.y, 0);
                GL.Color(outerCol); GL.Vertex3(pts[i].x, pts[i].y, 0);
                GL.Color(outerCol); GL.Vertex3(pts[i + 1].x, pts[i + 1].y, 0);
            }
            GL.End();

            float rimW = Max(1.8f, 2.2f * camZoom);
            GL.Begin(GL.QUADS);
            GL.Color(rimCol);
            DrawThickSegment(oScr, pts[0], rimW);
            DrawThickSegment(oScr, pts[steps], rimW);
            for (int i = 0; i < steps; i++) DrawThickSegment(pts[i], pts[i + 1], rimW);
            GL.End();

            GL.PopMatrix();
        }

        void DrawRadialRing(float gx, float gy, float radius, float progress, Color col, float thickness = 4.5f)
        {
            if (Event.current.type != EventType.Repaint) return;
            EnsureGLMaterial();
            if (glMat == null) return;

            Vector2 c = ToScreen(gx, gy);
            float r = radius * camZoom;
            float w = thickness * camZoom;
            const int segs = 32;
            int filled = Max(1, RoundToInt(segs * Clamp01(progress)));

            GL.PushMatrix();
            glMat.SetPass(0);
            GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
            GL.Begin(GL.QUADS);

            // Background track
            Color bg = new Color(0.12f, 0.06f, 0.18f, 0.35f);
            for (int i = 0; i < segs; i++)
            {
                float a0 = -PI * 0.5f + 2f * PI * i / segs;
                float a1 = -PI * 0.5f + 2f * PI * (i + 1) / segs;
                GL.Color(bg);
                DrawRingQuad(c, r - w * 0.5f, r + w * 0.5f, a0, a1);
            }
            // Filled arc
            for (int i = 0; i < filled; i++)
            {
                float a0 = -PI * 0.5f + 2f * PI * i / segs;
                float a1 = -PI * 0.5f + 2f * PI * (i + 1) / segs;
                GL.Color(col);
                DrawRingQuad(c, r - w * 0.5f, r + w * 0.5f, a0, a1);
            }
            GL.End();
            GL.PopMatrix();
        }

        static void DrawRingQuad(Vector2 c, float rIn, float rOut, float a0, float a1)
        {
            float c0 = Cos(a0), s0 = Sin(a0), c1 = Cos(a1), s1 = Sin(a1);
            GL.Vertex3(c.x + c0 * rIn, c.y + s0 * rIn, 0);
            GL.Vertex3(c.x + c0 * rOut, c.y + s0 * rOut, 0);
            GL.Vertex3(c.x + c1 * rOut, c.y + s1 * rOut, 0);
            GL.Vertex3(c.x + c1 * rIn, c.y + s1 * rIn, 0);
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
            Image("house" + level, 0, 0, WORLD_W, WORLD_H, level == 8 ? new Color(.72f, .75f, .98f) : Color.white);
            foreach (var d in g.l.doors) DoorArt(d);

            // Exit door indicator
            if (g.landed < g.l.required) Sprite("trim3", exit.x, level == 1 ? 690 : 707, 90, false, 105);
            else
            {
                float pulse = 1f + 0.05f * Sin(g.time * 5f);
                float ew = 92 * pulse, eh = 34 * pulse;
                Card(exit.x - ew * 0.5f, 578 - eh * 0.5f, ew, eh, 8f, new Color(0.86f, 1f, 0.90f, 0.96f), new Color(0.16f, 0.68f, 0.36f));
                Text("EXIT", exit.x, 578, ew - 10, 20, new Color(0.08f, 0.50f, 0.24f));
            }

            // Dotted walk path preview + pulsing destination ring
            if (g.pip.path.Count > 0)
            {
                V a = g.pip.pos;
                V dest = a;
                foreach (var end in g.pip.path)
                {
                    float len = V.Distance(a, end);
                    for (float k = (g.time * 42f) % 15f; k < len; k += 15f)
                    {
                        V p = V.Lerp(a, end, k / len);
                        Image("dot", p.X - 3.5f, p.Y - 2f, 7.5f, 7.5f, new Color(0.18f, 0.08f, 0.04f, 0.28f));
                        Image("dot", p.X - 4f, p.Y - 4f, 7.5f, 7.5f, new Color(1f, 1f, 0.98f, 0.95f));
                    }
                    a = end; dest = end;
                }
                float ringSz = 16f + 3f * Sin(g.time * 7f);
                Image("dot", dest.X - ringSz * 0.5f, dest.Y - ringSz * 0.5f, ringSz, ringSz, new Color(1f, 0.88f, 0.30f, 0.50f));
                Image("dot", dest.X - 4f, dest.Y - 4f, 8f, 8f, new Color(1f, 1f, 1f, 0.96f));
            }

            // Wall-clipped Mr. Crabtree vision cone
            DrawVisionCone();

            // World props & active toy bubbles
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

            // Ground-level particles (footsteps, dust, rings)
            foreach (var p in particles)
            {
                float u = Clamp01(p.age / p.life);
                float a = 1f - u;
                if (p.kind == 2)
                {
                    float r = Lerp(8f, p.vx * 0.5f, u);
                    DrawRadialRing(p.x, p.y, r, 1f, new Color(p.color.r, p.color.g, p.color.b, a * 0.8f), 2.5f);
                }
                else if (p.kind == 0)
                {
                    float sz = p.size * (0.6f + 0.5f * u);
                    Image("dot", p.x - sz * 0.5f, p.y - sz * 0.5f, sz, sz, new Color(p.color.r, p.color.g, p.color.b, p.color.a * a));
                }
            }

            // Characters sorted by Y depth
            Character(g.dog, 2);
            if (g.man.pos.Y < g.pip.pos.Y) { Character(g.man, 1); Character(g.pip, 0); }
            else { Character(g.pip, 0); Character(g.man, 1); }

            // Interactive pins (disappearing cleanly once collected/armed/done/on cooldown!)
            foreach (var t in g.l.hotspots)
            {
                if (t.done || t == g.hide) continue;

                // Disappear ? once all items inside are taken
                if (t.type == "?" && !HasUnfoundItems(t)) continue;

                // Armed ! switches from red ! to a clean subtle green ready check badge
                if (t.type == "!" && t.armed)
                {
                    var ap = Pin(t);
                    float pulse = 1f + 0.08f * Sin(g.time * 4.5f + t.x);
                    float sz = 24f * pulse;
                    Image("dot", ap.X - sz * 0.65f, ap.Y - sz * 0.65f, sz * 1.3f, sz * 1.3f, new Color(0.22f, 0.86f, 0.44f, 0.35f));
                    RoundRect(ap.X - sz * 0.5f, ap.Y - sz * 0.5f, sz, sz, sz * 0.5f, new Color(0.16f, 0.72f, 0.36f, 0.96f));
                    Text("✓", ap.X, ap.Y, sz, 15, Color.white);
                    continue;
                }

                // Hide decoy pin while ringing or on cooldown (show small cooldown ring instead)
                if (t.type == "♪" && t.until > g.time)
                {
                    if (t.ring <= g.time)
                    {
                        float remain = Clamp01((t.until - g.time) / 9f);
                        DrawRadialRing(t.x, t.y - 26, 12f, 1f - remain, new Color(0.72f, 0.56f, 0.92f, 0.8f), 2.5f);
                    }
                    continue;
                }

                // Hide furniture star while its effect is active
                if (t.type == "toy")
                {
                    if (t.until > g.time) continue;
                    var tp = Pin(t);
                    bool hToy = page == Page.Play && Min(V.Distance(worldMouse, tp), V.Distance(t.Pos, worldMouse)) < 30;
                    float sz = hToy ? 27 : 22 + 2 * Sin(g.time * 4f + t.x);
                    Image("star1", tp.X - sz * 0.5f, tp.Y - sz * 0.5f, sz, sz);
                    continue;
                }

                var p = Pin(t);
                bool hover = page == Page.Play && Min(V.Distance(worldMouse, p), V.Distance(t.Pos, worldMouse)) < 32;
                float bob = Sin(g.time * 3.4f + t.x * 0.08f) * 2.5f;
                float x = p.X, y = p.Y + bob;

                int id = t.type == "!" ? 0 : t.type == "?" ? 1 : t.type == "~" ? 2 : 3;
                bool lit = g.focus != null && (g.focus.found ? t == g.focus : t.contains != null && System.Array.IndexOf(t.contains, g.focus.id) >= 0);
                bool readyPrank = t.type == "!" && t.found;

                if (lit || readyPrank)
                {
                    float halo = 46 + 6 * Sin(g.time * 5.5f);
                    Color hcol = lit ? new Color(1f, 0.90f, 0.32f, 0.72f) : new Color(1f, 0.45f, 0.32f, 0.38f);
                    Image("dot", x - halo * 0.5f, y - halo * 0.5f, halo, halo, hcol);
                }

                float sc = hover ? 1.12f : 1f;
                float alpha = (t.type == "!" && !t.found) ? 0.80f : 1f;
                Image("dot", x - 13 * sc, y + 22 * sc, 26 * sc, 8 * sc, new Color(0.14f, 0.06f, 0.02f, 0.28f));
                Image("pin" + id, x - 21 * sc, y - 19 * sc, 42 * sc, 49 * sc, new Color(1f, 1f, 1f, alpha));
                Text(id == 3 ? "+" : t.type, x, y - 1, 30 * sc, (int)(22 * sc), new Color(1f, 1f, 1f, alpha));
            }

            // Star burst particles on top of characters/pins
            foreach (var p in particles)
            {
                if (p.kind != 1) continue;
                float u = Clamp01(p.age / p.life);
                float sz = p.size * (1f - u * 0.4f);
                Image("star1", p.x - sz * 0.5f, p.y - sz * 0.5f, sz, sz, new Color(p.color.r, p.color.g, p.color.b, 1f - u));
            }

            // Animated radial progress ring while Pip searches / arms / hides
            if (g.target != null && g.work > 0)
            {
                Color ringCol = g.target.type == "?" ? new Color(0.20f, 0.72f, 1f) : g.target.type == "!" ? new Color(0.22f, 0.84f, 0.44f) : gold;
                DrawRadialRing(g.pip.pos.X, g.pip.pos.Y - 12, 24f, g.work / Max(0.01f, g.needed), ringCol, 4.5f);
            }

            // Crabtree thought bubble & alert badge
            V pos = ManPoint();
            if (g.chase || g.investigate > 0)
            {
                float pop = 1f + 0.14f * Abs(Sin(g.time * 10f));
                Color bcol = g.chase ? new Color(0.96f, 0.22f, 0.20f) : new Color(1f, 0.74f, 0.14f);
                float bs = 30f * pop;
                RoundRect(pos.X - bs * 0.5f, pos.Y - 94 - bs * 0.5f, bs, bs, bs * 0.5f, bcol);
                TextShadow(g.chase ? "!" : "?", pos.X, pos.Y - 94, bs, (int)(20 * pop), Color.white);
            }
            float bx = Clamp(pos.X + (pos.X < 1060 ? 92 : -92), 108, 1172);
            float by = Clamp(pos.Y - 82, 86, 610);
            Image("dot", pos.X + (bx - pos.X) * .32f - 3.5f, pos.Y - 44, 7, 7, cardFill);
            Image("dot", pos.X + (bx - pos.X) * .54f - 5.5f, pos.Y - 56, 11, 11, cardFill);
            Card(bx - 96, by - 20, 192, 40, 8f);
            Text(g.thought, bx, by - 3, 178, 16, ink);
            if (g.busy) DrawProgressBar(bx - 74, by + 11, 148, 4, 1 - g.stay / g.habit.duration, plum, 2f);
            if (g.alarm > 0.02f) DrawProgressBar(pos.X - 28, pos.Y - 52, 56, 6, g.alarm, Color.Lerp(gold, new Color(0.96f, 0.22f, 0.20f), g.alarm), 3f);

            // Floating world feedback popups
            foreach (var p in popups)
            {
                float u = Clamp01(p.age / p.life);
                float alpha = u < 0.7f ? 1f : 1f - (u - 0.7f) / 0.3f;
                float py = p.y - u * 34f;
                Color c = new Color(p.color.r, p.color.g, p.color.b, alpha);
                Text(p.text, p.x + 1.5f, py + 2f, 200, 20, new Color(0.10f, 0.04f, 0.14f, alpha * 0.85f));
                Text(p.text, p.x, py, 200, 20, c);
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
            float bounce = a.moving ? Abs(Sin(a.phase * 2 * PI)) * (running ? 5.5f : 2.5f) : Sin(g.time * 3 + p.X) * 0.8f;

            // Subtle squash & stretch for lively character animation
            float sx = 1f, sy = 1f;
            if (a.moving)
            {
                float wave = Sin(a.phase * 4 * PI);
                float amp = running ? 0.07f : 0.035f;
                sx = 1f - wave * amp;
                sy = 1f + wave * amp;
            }
            else if (who == 1 && g.stun > 0)
            {
                float wob = Sin(g.time * 18f) * 0.09f;
                sx = 1f + wob; sy = 1f - wob;
            }

            if (who == 2 && !a.moving)
            {
                key = g.bark > 0 ? "dog15" : "face8"; flip = false;
                if (g.bark > 0) TextShadow("Woof!", p.X + 26, p.Y - 40 + bounce * 3, 72, 18, gold);
                else
                {
                    float zt = (g.time * 0.65f) % 1f;
                    TextShadow("z", p.X + 20 + zt * 14, p.Y - 28 - zt * 24, 30, (int)Lerp(14, 20, zt), new Color(1, 1, 1, 1 - zt));
                    float zt2 = (g.time * 0.65f + 0.5f) % 1f;
                    TextShadow("Z", p.X + 26 + zt2 * 14, p.Y - 28 - zt2 * 24, 30, (int)Lerp(14, 22, zt2), new Color(1, 1, 1, 1 - zt2));
                }
            }
            if (who == 0)
            {
                Spot container = g.leaving ?? (g.work > 0 && g.target != null && g.target.type == "~" ? g.target : null);
                if (container != null)
                {
                    float t = Clamp01(g.leaving != null ? g.exitTime / .42f : g.work / g.needed);
                    p = V.Lerp(p, container.Pos, t); bounce += 24 * Sin(PI * t); h *= 1 - t * .92f;
                }
                else if (g.work > 0 && g.target != null)
                {
                    key = "run" + (12 + (int)(g.time * 5) % 2);
                    bounce += 3 * Sin(g.time * 18);
                    sx = 1f + 0.05f * Sin(g.time * 16);
                    sy = 1f - 0.05f * Sin(g.time * 16);
                }
            }
            if (who == 1 && g.stun > 0) { key = "pose9"; flip = false; bounce += Abs(Sin(g.time * 10)) * 10; }
            else if (who == 1 && g.busy)
            {
                float t = g.habit.duration - g.stay; int frame = g.habit.icon; flip = false;
                switch (g.habit.key)
                {
                    case "tv": frame = t < 2 ? 1 : t % 9 < 3 ? 2 : t > 20 ? 3 : 0; break;
                    case "sleep":
                        frame = 8; h = 52;
                        float zs = (g.time * 0.55f) % 1f;
                        TextShadow("Zzz", p.X + 28 + zs * 12, p.Y - 30 - zs * 18, 60, 18, new Color(1, 1, 1, 1 - zs * 0.85f));
                        break;
                    case "dinner": case "breakfast": case "dog": frame = t % 4 < 2 ? 6 : 7; break;
                    case "tea": frame = t % 5 < 3 ? 4 : 5; break;
                }
                key = "pose" + frame; bounce += Sin(t * 4) * 1.7f;
            }
            Image("dot", p.X - h * .34f, p.Y + h * .34f, h * .68f, h * .19f, new Color(.18f, .08f, .03f, .29f));
            Sprite(key, p.X, p.Y + h * .44f - bounce, h, flip, who == 2 ? 74 : 92, sx, sy);
        }

        V Pin(Spot s) => new V(s.x, Max(60, s.y - (s.type == "toy" ? 0 : s.prop >= 0 ? 52 : 18)));

        void DrawProgressBar(float x, float y, float w, float h, float value, Color col, float r = 4f)
        {
            RoundRect(x, y, w, h, r, new Color(0.86f, 0.82f, 0.90f, 1f));
            float fw = w * Clamp01(value);
            if (fw > 1f) RoundRect(x, y, fw, h, r, col);
        }

        void DrawCheckbox(float x, float y, bool done, bool armed)
        {
            Color col = done ? new Color(0.16f, 0.70f, 0.36f) : armed ? plum : new Color(0.68f, 0.60f, 0.76f);
            if (done || armed)
            {
                RoundRect(x, y, 16, 16, 4f, col);
                Text(done ? "✓" : "•", x + 8, y + 8, 16, 12, Color.white);
            }
            else
            {
                RoundRect(x, y, 16, 16, 4f, Color.white);
                RoundBorder(x, y, 16, 16, 4f, 1.5f, col);
            }
        }

        void DrawFlyingItems()
        {
            foreach (var f in flyingItems)
            {
                if (f.age < 0) continue;
                float u = Clamp01(f.age / f.life);
                float ease = 1f - Pow(1f - u, 3f);
                float x = Lerp(f.sx, f.ex, ease);
                float y = Lerp(f.sy, f.ey, ease) - Sin(PI * u) * 76f;
                float sz = Lerp(46f, 52f, Sin(PI * u));
                Image("dot", x - sz * 0.55f, y - sz * 0.55f, sz * 1.1f, sz * 1.1f, new Color(1f, 0.92f, 0.45f, 0.45f * (1f - u)));
                Image("item" + f.id, x - sz * 0.5f, y - sz * 0.5f, sz, sz);
            }
        }

        void Hud()
        {
            // 1. Top-Left Checklist Card (crisp 10px radius, safe padding from edges)
            float clX = 18, clY = 16, clW = 248, clH = 104;
            Card(clX, clY, clW, clH, 10f);
            TextLeft(g.l.name, clX + 14, clY + 20, clW - 44, 19, ink, true);
            RoundRect(clX + clW - 30, clY + 10, 20, 20, 5f, new Color(0.45f, 0.24f, 0.78f, 0.12f));
            Text("+", clX + clW - 20, clY + 20, 18, 16, plum);
            TextLeft("Pranks " + g.landed + "/" + g.l.required, clX + 14, clY + 41, clW - 28, 14, plum);
            int shown = 0;
            foreach (var s in g.tasks)
            {
                if (shown >= 2) break;
                if (s.done && g.tasks.Count > 2) continue;
                float ry = clY + 63 + 22 * shown++;
                DrawCheckbox(clX + 14, ry - 8, s.done, s.armed);
                TextLeft(s.label, clX + 36, ry, clW - 48, 15, s.done ? new Color(0.24f, 0.56f, 0.34f) : ink);
            }
            if (HitUI(clX, clY, clW, clH)) { Cue(1); SetPage(Page.Tasks); return; }

            // 2. Top-Center Compact Status Strip (responsive to actual uiW)
            float stripRight = uiW - 76;
            float stripLeft = clX + clW + 14;
            float avail = stripRight - stripLeft;
            float timerW = 106, audW = Min(244, avail * 0.36f), rageW = Min(264, avail * 0.40f);
            float totalStrip = timerW + audW + rageW + 24;
            float sx = stripLeft + Max(0, (avail - totalStrip) * 0.5f);
            float sy = 16, sh = 48;

            // Timer card
            Card(sx, sy, timerW, sh, 10f);
            int sec = CeilToInt(g.clock);
            bool lowTime = sec <= 30;
            Color tCol = lowTime ? (Sin(g.time * 8f) > 0 ? new Color(0.90f, 0.18f, 0.18f) : ink) : ink;
            Text((sec / 60).ToString("00") + ":" + (sec % 60).ToString("00"), sx + timerW * 0.5f, sy + sh * 0.5f, timerW - 14, 24, tCol);

            // Audience card
            float ax = sx + timerW + 12;
            Card(ax, sy, audW, sh, 10f);
            TextLeft("Audience", ax + 12, sy + 15, 110, 14, mutedInk);
            TextRight(g.score.ToString(), ax + audW - 12, sy + 15, 64, 14, plum);
            DrawProgressBar(ax + 12, sy + 28, audW - 24, 10, displayScoreFill, gold, 5f);
            for (int j = 0; j < 3; j++)
            {
                float stX = ax + 12 + (audW - 24) * (0.33f * (j + 1)) - 11;
                Image(g.landed >= g.l.required && j < g.Stars ? "star1" : "star0", stX, sy + 21, 22, 22);
            }

            // Rage / Plans card
            float rx = ax + audW + 12;
            Card(rx, sy, rageW, sh, 10f);
            Sprite("face4", rx + 26, sy + sh - 2, 42);
            TextLeft(g.chase ? "Chasing!" : g.investigate > 0 ? "Listening..." : "Rage", rx + 52, sy + 15, 105, 14, g.chase ? new Color(0.90f, 0.18f, 0.18f) : ink);
            TextRight("Plans ›", rx + rageW - 12, sy + 15, 66, 14, plum);
            DrawProgressBar(rx + 52, sy + 28, rageW - 64, 10, displayRageFill, new Color(0.94f, 0.26f, 0.28f), 5f);
            if (HitUI(rx, sy, rageW, sh)) { Cue(1); SetPage(Page.Plans); return; }

            // 3. Top-Right Pause Button (crisp 10px radius, safe right margin)
            if (Button("II", uiW - 42, 40, 48, false, 48, 10f)) { SetPage(Page.Pause); return; }

            // 4. Bottom-Left Inventory Slots (crisp 10px radius, bounce on pickup)
            int count = 0;
            float invY = uiH - 74;
            foreach (var t in g.tasks) if (t.found && !t.armed && !t.done)
                {
                    float ix = 18 + count++ * 64;
                    bool focused = g.focus == t;
                    float pop = 1f + invBounce * 0.10f * Sin(invBounce * PI);
                    float sz = 56f * pop;
                    float ox = ix + (56f - sz) * 0.5f, oy = invY + (56f - sz) * 0.5f;
                    Card(ox, oy, sz, sz, 10f, focused ? new Color(1f, 0.96f, 0.80f, 0.98f) : cardFill, focused ? gold : cardBorder);
                    Image("item" + t.id, ox + 5, oy + 5, sz - 10, sz - 10);
                    if (HitUI(ix, invY, 56, 56)) { Cue(1); g.focus = t; g.Tell(t.label); return; }
                }
            for (int i = count; i < 4; i++)
                Card(18 + i * 64, invY, 56, 56, 10f, new Color(0.98f, 0.97f, 0.96f, 0.72f), cardBorder);

            // 5. Bottom-Right Tiptoe Toggle or Hide Controls (crisp 10px radius)
            if (g.hide != null)
            {
                if (Button(g.fast ? "1x" : "3x", uiW - 224, uiH - 42, 68, g.fast, 46, 10f)) { g.fast = !g.fast; return; }
                if (Button("Leave • Space", uiW - 102, uiH - 42, 162, true, 46, 10f)) { g.Leave(); return; }
                Card(uiW * 0.5f - 156, uiH - 116, 312, 38, 10f);
                Text("Hidden  •  Click floor or Space to leave", uiW * 0.5f, uiH - 97, 294, 15, ink);
            }
            else
            {
                float tw = 192, th = 48;
                float tx = uiW - tw - 18, ty = uiH - th - 18;
                bool hover = uiMouse.X >= tx && uiMouse.X <= tx + tw && uiMouse.Y >= ty && uiMouse.Y <= ty + th;
                Color bg = g.quiet ? (hover ? new Color(0.50f, 0.29f, 0.84f) : plum) : (hover ? Color.white : cardFill);
                Card(tx, ty, tw, th, 10f, bg, g.quiet ? plumDark : cardBorder);
                TextLeft("Tiptoe", tx + 18, ty + th * 0.5f, 96, 19, g.quiet ? Color.white : ink);

                // Clean sliding switch
                float sw = 48, sh2 = 24, swx = tx + tw - sw - 14, swy = ty + (th - sh2) * 0.5f;
                Color track = Color.Lerp(new Color(0.76f, 0.72f, 0.82f), new Color(0.18f, 0.80f, 0.36f), tiptoeAnim);
                RoundRect(swx, swy, sw, sh2, 12f, track);
                float kx = Lerp(swx + 3, swx + sw - 21, tiptoeAnim);
                RoundRect(kx, swy + 3, 18, 18, 9f, Color.white);

                if (HitUI(tx, ty, tw, th)) { Cue(1); g.quiet = !g.quiet; return; }
            }

            // Toast notification banner (crisp 10px radius)
            if (g.notice > 0)
            {
                float nw = Min(440f, uiW - 80f);
                Card(uiW * 0.5f - nw * 0.5f, uiH - 124, nw, 38, 10f);
                Text(g.message, uiW * 0.5f, uiH - 105, nw - 24, 16, ink);
            }

            // World click handling (exact inverse camera conversion!)
            if (!clicked || worldMouse.X < 0 || worldMouse.X > WORLD_W || worldMouse.Y < 0 || worldMouse.Y > WORLD_H) return;

            SpawnRing(worldMouse, new Color(1f, 0.96f, 0.78f, 0.75f), 42f, 0.32f);
            if (g.landed >= g.l.required && V.Distance(exit.Pos, worldMouse) < 62) { g.Go(exit.Pos, exit); return; }

            float best = 36; Spot pick = null;
            foreach (var t in g.l.hotspots)
            {
                if (!IsSpotInteractive(t)) continue;
                float d = Min(V.Distance(worldMouse, Pin(t)), V.Distance(t.Pos, worldMouse));
                if (d < best) { best = d; pick = t; }
            }
            if (pick == null && g.hide == null) foreach (var d in g.l.doors) if (V.Distance(worldMouse, d.Pos) < 42)
                    {
                        d.hold = d.open > .5f ? 0 : 4; Cue(1); return;
                    }
            bool rush = Time.unscaledTime - lastTap < .34f && V.Distance(previousWorld, worldMouse) < 56;
            previousWorld = worldMouse; lastTap = Time.unscaledTime;
            g.Go(pick == null ? worldMouse : pick.Pos, pick, rush);
        }
    }
}
