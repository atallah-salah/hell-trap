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
        GUIStyle style, leftStyle, rightStyle, wrapStyle;
        bool tasksExpanded;
        Rect thoughtWorldRect;
        Texture2D gradPrimary, gradPrimaryHover, gradSecondary, gradSecondaryHover;
        Texture2D gradModal, gradHudCard, gradTiptoe, gradTiptoeOn, gradCream;
        Texture2D texLeaf, texCircle, icoClipboard, icoClock, icoPeople, icoFeet;
        Material glMat;

        // Camera state (world coords, zoomed & smoothly centered on Pip)
        V camPos = new V(WORLD_W * 0.5f, WORLD_H * 0.5f);
        float camZoom => Max(Screen.width / WORLD_W, Screen.height / WORLD_H) * 1.25f;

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

        // Storybook Lavender-Plum Palette (matching original Tiptoe Tricks)
        Color ink = new Color32(72, 38, 93, 255);          // #48265d
        Color mutedInk = new Color32(124, 98, 146, 255);
        Color plum = new Color32(101, 54, 153, 255);       // #653699
        Color plumBright = new Color32(142, 92, 214, 255);
        Color plumDark = new Color32(82, 42, 136, 255);
        Color warmBrown = new Color32(139, 90, 60, 255);   // #8b5a3c
        Color tanLine = new Color32(216, 180, 138, 255);   // #d8b48a
        Color creamFill = new Color32(253, 250, 240, 255); // #fdfaf0
        Color creamBorder = new Color32(185, 165, 127, 255);// #b9a57f
        Color cardFill = new Color32(247, 241, 252, 250);
        Color cardBorder = new Color(0.83f, 0.77f, 0.90f, 0.90f);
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
                    float endX = 16 + (baseSlot + k) * 78 + 34;
                    float endY = uiH - 48;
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
            tasksExpanded = false;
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

        void EnsureUiTextures()
        {
            if (gradPrimary != null) return;
            gradPrimary = MakeVertGradient(new Color32(161, 107, 234, 255), new Color32(114, 69, 183, 255));       // #a16bea -> #7245b7
            gradPrimaryHover = MakeVertGradient(new Color32(174, 122, 244, 255), new Color32(126, 80, 196, 255));
            gradSecondary = MakeVertGradient(new Color32(255, 250, 255, 255), new Color32(234, 220, 247, 255));     // #fffaff -> #eadcf7
            gradSecondaryHover = MakeVertGradient(new Color32(255, 255, 255, 255), new Color32(243, 232, 253, 255));
            gradModal = MakeVertGradient(new Color32(255, 255, 255, 255), new Color32(242, 235, 249, 255));         // #ffffff -> #f2ebf9
            gradHudCard = MakeVertGradient(new Color32(249, 244, 253, 246), new Color32(232, 220, 246, 246));       // #f7f1fc -> #e6d9f5
            gradTiptoe = MakeVertGradient(new Color32(228, 213, 247, 248), new Color32(213, 191, 242, 248));        // #e4d5f7 -> #d5bff2
            gradTiptoeOn = MakeVertGradient(new Color32(216, 192, 248, 250), new Color32(194, 160, 240, 250));
            gradCream = MakeVertGradient(new Color32(255, 253, 245, 255), new Color32(250, 244, 226, 255));         // #fdfaf0
            texLeaf = MakeOvalTex(32, 32, 0.92f, 0.88f);
            texCircle = MakeOvalTex(32, 32, 0.90f, 0.90f);
            icoClipboard = MakeIconClipboard();
            icoClock = MakeIconClock();
            icoPeople = MakeIconPeople();
            icoFeet = MakeIconFootprints();
        }

        static Texture2D MakeVertGradient(Color top, Color bottom)
        {
            var tex = new Texture2D(1, 64, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < 64; y++)
            {
                // Texture2D y=0 is bottom in Unity
                float t = y / 63f;
                tex.SetPixel(0, y, Color.Lerp(bottom, top, t));
            }
            tex.Apply();
            return tex;
        }

        static Texture2D MakeOvalTex(int w, int h, float rx, float ry)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h * 2f - 1f) / ry;
                for (int x = 0; x < w; x++)
                {
                    float nx = ((x + 0.5f) / w * 2f - 1f) / rx;
                    float d = Sqrt(nx * nx + ny * ny);
                    float a = Clamp01((1f - d) * 6f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        static void PutAA(Texture2D tex, int x, int y, Color col, float a)
        {
            if (x < 0 || y < 0 || x >= tex.width || y >= tex.height || a <= 0f) return;
            var dst = tex.GetPixel(x, y);
            float na = Clamp01(a);
            float oa = na + dst.a * (1f - na);
            if (oa <= 0.001f) return;
            Color res = (col * na + dst * dst.a * (1f - na)) / oa;
            res.a = oa;
            tex.SetPixel(x, y, res);
        }

        static Texture2D BlankIcon(int s = 48)
        {
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var clear = new Color32[s * s];
            tex.SetPixels32(clear);
            return tex;
        }

        static void FillCircleIcon(Texture2D tex, float cx, float cy, float r, Color col)
        {
            int s = tex.width;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    float a = Clamp01(r - d + 0.7f);
                    if (a > 0) PutAA(tex, x, y, col, a * col.a);
                }
        }

        static void FillOvalIcon(Texture2D tex, float cx, float cy, float rx, float ry, float angRad, Color col)
        {
            int s = tex.width;
            float ca = Cos(angRad), sa = Sin(angRad);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    float lx = (dx * ca + dy * sa) / rx;
                    float ly = (-dx * sa + dy * ca) / ry;
                    float d = Sqrt(lx * lx + ly * ly);
                    float a = Clamp01((1f - d) * Min(rx, ry) * 0.9f);
                    if (a > 0) PutAA(tex, x, y, col, a * col.a);
                }
        }

        static void StrokeRoundRectIcon(Texture2D tex, float rx, float ry, float rw, float rh, float rad, float stroke, Color col, bool fill = false)
        {
            int s = tex.width;
            float cx = rx + rw * 0.5f, cy = ry + rh * 0.5f;
            float hx = rw * 0.5f - rad, hy = rh * 0.5f - rad;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float qx = Abs(x + 0.5f - cx) - hx;
                    float qy = Abs(y + 0.5f - cy) - hy;
                    float d = Sqrt(Max(qx, 0) * Max(qx, 0) + Max(qy, 0) * Max(qy, 0)) + Min(Max(qx, qy), 0) - rad;
                    float a = fill ? Clamp01(0.7f - d) : Clamp01(stroke * 0.5f - Abs(d) + 0.6f);
                    if (a > 0) PutAA(tex, x, y, col, a * col.a);
                }
        }

        static void StrokeLineIcon(Texture2D tex, float x0, float y0, float x1, float y1, float thick, Color col)
        {
            int s = tex.width;
            float vx = x1 - x0, vy = y1 - y0, l2 = Max(0.001f, vx * vx + vy * vy);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float t = Clamp01(((x + 0.5f - x0) * vx + (y + 0.5f - y0) * vy) / l2);
                    float px = x0 + t * vx, py = y0 + t * vy;
                    float d = Sqrt((x + 0.5f - px) * (x + 0.5f - px) + (y + 0.5f - py) * (y + 0.5f - py));
                    float a = Clamp01(thick * 0.5f - d + 0.6f);
                    if (a > 0) PutAA(tex, x, y, col, a * col.a);
                }
        }

        static Texture2D MakeIconClipboard()
        {
            var tex = BlankIcon(48);
            Color c = new Color32(101, 54, 153, 255);
            // Note: Texture2D y=0 is bottom, y=47 is top
            StrokeRoundRectIcon(tex, 10, 6, 28, 33, 4.5f, 3.2f, c, false);
            StrokeRoundRectIcon(tex, 17, 36, 14, 6, 2.5f, 2.8f, c, true);
            StrokeLineIcon(tex, 16, 28, 32, 28, 2.8f, c);
            StrokeLineIcon(tex, 16, 21, 32, 21, 2.8f, c);
            StrokeLineIcon(tex, 16, 14, 27, 14, 2.8f, c);
            tex.Apply();
            return tex;
        }

        static Texture2D MakeIconClock()
        {
            var tex = BlankIcon(48);
            Color c = new Color32(72, 38, 93, 255);
            int s = 48;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Sqrt((x + 0.5f - 24f) * (x + 0.5f - 24f) + (y + 0.5f - 22f) * (y + 0.5f - 22f));
                    float a = Clamp01(1.8f - Abs(d - 14.5f) + 0.6f);
                    if (a > 0) PutAA(tex, x, y, c, a);
                }
            StrokeLineIcon(tex, 20, 40, 28, 40, 3.2f, c);
            StrokeLineIcon(tex, 24, 36, 24, 40, 3.0f, c);
            StrokeLineIcon(tex, 24, 22, 24, 31, 3.0f, c);
            StrokeLineIcon(tex, 24, 22, 30, 18, 2.8f, c);
            tex.Apply();
            return tex;
        }

        static Texture2D MakeIconPeople()
        {
            var tex = BlankIcon(48);
            Color c = new Color32(72, 38, 93, 255);
            // Center person
            FillCircleIcon(tex, 24, 31, 5.2f, c);
            FillOvalIcon(tex, 24, 17, 7.5f, 7f, 0, c);
            // Left person
            FillCircleIcon(tex, 12, 28, 4.2f, c);
            FillOvalIcon(tex, 12, 16, 5.8f, 5.8f, 0, c);
            // Right person
            FillCircleIcon(tex, 36, 28, 4.2f, c);
            FillOvalIcon(tex, 36, 16, 5.8f, 5.8f, 0, c);
            tex.Apply();
            return tex;
        }

        static Texture2D MakeIconFootprints()
        {
            var tex = BlankIcon(48);
            Color c = new Color32(72, 38, 93, 255);
            // Left shoe (higher)
            FillOvalIcon(tex, 18, 34, 4.6f, 7.8f, -0.22f, c);
            FillOvalIcon(tex, 16, 22, 3.6f, 4.4f, -0.22f, c);
            // Right shoe (lower)
            FillOvalIcon(tex, 30, 22, 4.6f, 7.8f, -0.22f, c);
            FillOvalIcon(tex, 28, 10, 3.6f, 4.4f, -0.22f, c);
            tex.Apply();
            return tex;
        }

        void GradRoundRect(float x, float y, float w, float h, float r, Texture2D grad, float shadowAlpha = 0.20f, float shadowY = 3.5f, float topHiAlpha = 0.55f)
        {
            float cr = Min(r, Min(w, h) * 0.5f);
            if (shadowAlpha > 0f)
                RoundRect(x, y + shadowY, w, h, cr, new Color(0.16f, 0.08f, 0.24f, shadowAlpha));
            GUI.DrawTexture(new Rect(x, y, w, h), grad, ScaleMode.StretchToFill, true, 0f, Color.white, Vector4.zero, new Vector4(cr, cr, cr, cr));
            if (topHiAlpha > 0f)
                RoundBorder(x + 0.5f, y + 0.5f, w - 1f, h - 1f, Max(0f, cr - 0.5f), 1.5f, new Color(1f, 1f, 1f, topHiAlpha));
        }

        void ModalCard(float x, float y, float w, float h, float r = 24f)
        {
            RoundRect(x, y + 8, w, h, r, new Color(0.14f, 0.08f, 0.24f, 0.26f));
            GUI.DrawTexture(new Rect(x, y, w, h), gradModal, ScaleMode.StretchToFill, true, 0f, Color.white, Vector4.zero, new Vector4(r, r, r, r));
            RoundBorder(x + 0.5f, y + 0.5f, w - 1f, h - 1f, r - 0.5f, 1.5f, new Color(1f, 1f, 1f, 0.85f));
        }

        void TextWrap(string value, float x, float y, float w, float h, int size, Color color, bool serif = false)
        {
            wrapStyle.font = serif ? book : font;
            wrapStyle.fontSize = size;
            wrapStyle.normal.textColor = color;
            GUI.Label(new Rect(x, y, w, h), value, wrapStyle);
        }

        void DrawOutlinedLogoLine(string text, float cx, float cy, float w, int size, Color fillCol)
        {
            // Soft drop shadow
            Text(text, cx + 2f, cy + 8f, w, size, new Color(0.28f, 0.15f, 0.36f, 0.28f), true);
            // Dark plum outer outline (#48265d)
            float outerR = Max(5.5f, size * 0.082f);
            for (int i = 0; i < 16; i++)
            {
                float a = i * (2f * PI / 16f);
                Text(text, cx + Cos(a) * outerR, cy + Sin(a) * outerR + 1.5f, w, size, ink, true);
            }
            // Thick white inner stroke
            float innerR = Max(3.2f, size * 0.048f);
            for (int i = 0; i < 12; i++)
            {
                float a = i * (2f * PI / 12f);
                Text(text, cx + Cos(a) * innerR, cy + Sin(a) * innerR, w, size, Color.white, true);
            }
            // Colored fill
            Text(text, cx, cy, w, size, fillCol, true);
        }

        void DrawHomeLeaves()
        {
            if (texLeaf == null) return;
            Color[] palette =
            {
                new Color32(255, 223, 102, 230), // #ffdf66 gold
                new Color32(145, 173, 79, 230),  // #91ad4f olive
                new Color32(255, 246, 214, 235), // #fff6d6 cream
                new Color32(247, 180, 162, 230), // #f7b4a2 pink
            };
            float sx = uiW / 1280f, sy = uiH / 720f;
            var baseMat = GUI.matrix;
            for (int i = 0; i < 34; i++)
            {
                float lx = (((i * 293f + homeTime * (12f + (i % 8))) % 1300f) + Sin(homeTime + i) * 17f) * sx;
                float ly = (((i * 159f + homeTime * 18f) % 760f) - 20f) * sy;
                float rw = (2.5f + (i % 5)) * 2.5f;
                float rh = (1.4f + (i % 3)) * 2.5f;
                float ang = (homeTime + i) * Rad2Deg;
                GUI.matrix = baseMat;
                GUIUtility.RotateAroundPivot(ang, new Vector2(lx, ly));
                GUI.color = palette[i & 3];
                GUI.DrawTexture(new Rect(lx - rw * 0.5f, ly - rh * 0.5f, rw, rh), texLeaf);
            }
            GUI.color = Color.white;
            GUI.matrix = baseMat;
        }

        static string RoomName(string id)
        {
            switch (id)
            {
                case "B": return "Bathroom";
                case "C": return "Playroom";
                case "D": return "Dining room";
                case "G": return "Garage";
                case "H": return "Hallway";
                case "K": return "Kitchen";
                case "L": return "Living room";
                case "R": return "Bedroom";
                case "W": return "Laundry";
                case "Y": return "Yard";
                default: return "House";
            }
        }

        void Card(float x, float y, float w, float h, float r = 16f, Color? fill = null, Color? border = null)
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

        bool Button(string label, float cx, float cy, float w, bool primary = false, float h = 52, float r = -1f)
        {
            float rad = r < 0f ? h * 0.5f : r;
            float x = cx - w * 0.5f, y = cy - h * 0.5f;
            bool hover = uiMouse.X >= x && uiMouse.X <= x + w && uiMouse.Y >= y && uiMouse.Y <= y + h;
            float lift = hover ? -1.5f : 0f;
            int fontSize = h >= 62 ? 28 : h >= 50 ? 22 : h >= 42 ? 19 : 17;
            if (primary)
            {
                GradRoundRect(x, y + lift, w, h, rad, hover ? gradPrimaryHover : gradPrimary, 0.28f, 4f, 0.35f);
                Text(label, cx, cy + lift, w - 24, fontSize, Color.white);
            }
            else
            {
                GradRoundRect(x, y + lift, w, h, rad, hover ? gradSecondaryHover : gradSecondary, 0.22f, 3.5f, 0.85f);
                Text(label, cx, cy + lift, w - 24, fontSize, ink);
            }
            if (HitUI(x, y, w, h)) { Cue(1); return true; }
            return false;
        }

        void Dim(float alpha = 0.45f) { RoundRect(0, 0, uiW, uiH, 0, new Color32(37, 27, 54, (byte)(Clamp01(alpha) * 255))); }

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
                wrapStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            }
            EnsureUiTextures();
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
                    Dim(0.45f);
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
            // Full-bleed cozy living room backdrop (no box behind title!)
            DrawCoverTexture("title", 0f, 0f, 1.0f);
            DrawHomeLeaves();

            float cx = uiW * 0.5f;
            if (page == Page.Home)
            {
                int nextCh = 0;
                while (nextCh < 9 && PlayerPrefs.GetInt("stars" + nextCh) > 0) nextCh++;

                // Bobbing & tilted two-line cartoon outlined title ("Tiptoe" / "Tricks")
                float titleY = uiH * 0.342f + Sin(homeTime * 1.8f) * 5f;
                var prevMat = GUI.matrix;
                GUIUtility.RotateAroundPivot(-3.9f, new Vector2(cx, titleY));
                int bigSz = RoundToInt(Min(110f, uiH * 0.152f));
                DrawOutlinedLogoLine("Tiptoe", cx, titleY - bigSz * 0.48f, 640f, bigSz, new Color32(106, 62, 161, 255)); // #6a3ea1
                DrawOutlinedLogoLine("Tricks", cx, titleY + bigSz * 0.48f, 640f, bigSz, new Color32(234, 91, 67, 255));  // #ea5b43
                GUI.matrix = prevMat;

                // Stacked pill buttons centered below title
                if (Button("Play", cx, uiH * 0.635f, 290f, true, 68f)) Choose(nextCh);
                if (Button("Chapters", cx, uiH * 0.765f, 240f, false, 56f)) SetPage(Page.Chapters);
                if (Button(muted ? "Sound off" : "Sound on", cx, uiH * 0.878f, 174f, false, 44f))
                {
                    muted = !muted;
                    music.mute = muted;
                    if (!muted && !music.isPlaying) music.Play();
                    PlayerPrefs.SetInt("mute", muted ? 1 : 0);
                }
                return;
            }

            // Chapters modal (5x2 warm cream cards with purple number badge & 3 stars)
            Dim(0.32f);
            float t = EaseOutBack(modalAnim);
            float mw = Min(996f, uiW - 56f), mh = Min(572f, uiH - 56f);
            float mx = cx - mw * 0.5f, my = uiH * 0.5f - mh * 0.5f;
            var prev = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(Lerp(0.94f, 1f, t), Lerp(0.94f, 1f, t)), new Vector2(cx, uiH * 0.5f));

            ModalCard(mx, my, mw, mh, 24f);
            Text("Choose a chapter", cx, my + 54f, mw - 64f, 44, plum, true);

            float padX = 32f, gapX = 14f, gapY = 16f;
            float slotW = (mw - padX * 2f - gapX * 4f) / 5f;
            float slotH = Min(160f, (mh - 196f - gapY) * 0.5f);
            float gridTop = my + 104f;
            for (int i = 0; i < 10; i++)
            {
                int col = i % 5, row = i / 5;
                float sx = mx + padX + col * (slotW + gapX);
                float sy = gridTop + row * (slotH + gapY);
                bool hover = uiMouse.X >= sx && uiMouse.X <= sx + slotW && uiMouse.Y >= sy && uiMouse.Y <= sy + slotH;
                float lift = hover ? -2f : 0f;

                RoundRect(sx, sy + 2f, slotW, slotH, 14f, new Color(0.28f, 0.20f, 0.34f, 0.08f));
                GUI.DrawTexture(new Rect(sx, sy + lift, slotW, slotH), gradCream, ScaleMode.StretchToFill, true, 0f, hover ? Color.white : new Color(0.995f, 0.99f, 0.97f, 1f), Vector4.zero, new Vector4(14f, 14f, 14f, 14f));
                RoundBorder(sx, sy + lift, slotW, slotH, 14f, hover ? 2f : 1.5f, hover ? plum : creamBorder);

                // Purple circle badge with white chapter number
                float bx = sx + slotW * 0.5f, by = sy + lift + 30f;
                GUI.color = plum;
                GUI.DrawTexture(new Rect(bx - 19f, by - 19f, 38f, 38f), texCircle);
                GUI.color = Color.white;
                Text((i + 1).ToString(), bx, by, 36f, 19, Color.white);

                // Centered wrapped chapter title
                TextWrap(campaign.levels[i].name, sx + 10f, sy + lift + 56f, slotW - 20f, 52f, 18, ink, true);

                // 3 stars below
                int stars = PlayerPrefs.GetInt("stars" + i);
                float starSz = 26f, starGap = 28f;
                float starStart = bx - starGap - starSz * 0.5f;
                for (int k = 0; k < 3; k++)
                    Image(k < stars ? "star1" : "star0", starStart + k * starGap, sy + lift + slotH - 38f, starSz, starSz);

                if (HitUI(sx, sy, slotW, slotH)) { Cue(1); Choose(i); }
            }

            if (Button("Back", cx, my + mh - 46f, 206f, false, 50f)) SetPage(Page.Home);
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

            if (page == Page.Plans)
            {
                float mw = Min(540f, uiW - 48f), mh = Min(532f, uiH - 52f);
                float mx = cx - mw * 0.5f, my = cy - mh * 0.5f;
                ModalCard(mx, my, mw, mh, 24f);

                Text("Crabtree’s plans", cx, my + 50f, mw - 56f, 36, ink);
                Text(g.thought, cx, my + 96f, mw - 56f, 21, plum);

                int count = g.l.routine.Length;
                int rows = Min(3, count);
                float rowW = mw - 64f, rowH = 82f, rowGap = 12f;
                float startY = my + 132f;
                string[] tags = { g.busy ? "Right now" : "Heading to", "Next", "Then" };
                for (int i = 0; i < rows; i++)
                {
                    var habit = g.l.routine[(i + g.index) % count];
                    float ry = startY + i * (rowH + rowGap);
                    Color rowBg = i == 0 ? (Color)new Color32(235, 223, 251, 255) : Color.white;
                    RoundRect(mx + 32f, ry, rowW, rowH, 16f, rowBg);
                    Sprite("pose" + habit.icon, mx + 74f, ry + rowH - 8f, 64f, false, 64f);
                    TextLeft(tags[i], mx + 116f, ry + 24f, rowW - 220f, 15, plum);
                    TextLeft(habit.title, mx + 116f, ry + 52f, rowW - 210f, 22, ink);
                    string rName = RoomName(habit.room != null ? habit.room.id : null);
                    TextRight(rName, mx + 32f + rowW - 20f, ry + 24f, 136f, 16, ink);
                    int secs = CeilToInt(i == 0 && g.busy ? g.stay : habit.duration);
                    TextRight(secs + "s", mx + 32f + rowW - 20f, ry + 52f, 80f, 21, plum);
                }

                if (Button("Resume", cx, my + mh - 50f, 214f, true, 54f)) SetPage(Page.Play);
                GUI.matrix = prev;
                return;
            }

            if (page == Page.Pause)
            {
                float mw = Min(600f, uiW - 48f), mh = Min(544f, uiH - 52f);
                float mx = cx - mw * 0.5f, my = cy - mh * 0.5f;
                ModalCard(mx, my, mw, mh, 24f);

                Text("CHAPTER " + (level + 1), cx, my + 52f, mw - 64f, 18, warmBrown, true);
                Text("Taking a break", cx, my + 104f, mw - 64f, 44, plum, true);
                RoundRect(mx + 64f, my + 148f, mw - 128f, 1.5f, 1f, tanLine);
                Text(g.l.name, cx, my + 196f, mw - 64f, 28, ink, true);

                if (Button(muted ? "Sound off" : "Sound on", cx, my + 272f, 246f, false, 54f))
                {
                    muted = !muted;
                    music.mute = muted;
                    if (!muted && !music.isPlaying) music.Play();
                    PlayerPrefs.SetInt("mute", muted ? 1 : 0);
                }
                if (Button("Restart", cx, my + 344f, 246f, false, 54f)) Choose(level);
                if (Button("Chapters", cx - 124f, my + mh - 68f, 196f, false, 54f)) SetPage(Page.Chapters);
                if (Button("Resume", cx + 114f, my + mh - 68f, 224f, true, 54f)) SetPage(Page.Play);
                GUI.matrix = prev;
                return;
            }

            if (page == Page.Results)
            {
                float mw = Min(580f, uiW - 48f), mh = Min(460f, uiH - 52f);
                float mx = cx - mw * 0.5f, my = cy - mh * 0.5f;
                ModalCard(mx, my, mw, mh, 24f);

                Text("CHAPTER " + (level + 1), cx, my + 48f, mw - 64f, 18, warmBrown, true);
                Text(g.outcome == 1 ? "Bravo!" : "Busted!", cx, my + 98f, mw - 64f, 44, plum, true);
                RoundRect(mx + 64f, my + 136f, mw - 128f, 1.5f, 1f, tanLine);

                for (int i = 0; i < 3; i++)
                {
                    bool earned = g.outcome > 0 && i < g.Stars;
                    float pop = earned ? EaseOutBack(Clamp01((resultsAnim - i * 0.16f) * 3.2f)) : 1f;
                    float sz = 72f * pop;
                    Image(earned ? "star1" : "star0", cx - 88f + i * 88f - sz * 0.5f, my + 198f - sz * 0.5f, sz, sz);
                }
                Text(g.landed + " Pranks   •   " + g.score + " Points", cx, my + 278f, mw - 64f, 25, ink, true);
                Text(g.outcome > 0 ? "A standing ovation!" : g.clock > 0 ? "Break line of sight and hide before he catches you." : "Try another route before time runs out.", cx, my + 322f, mw - 72f, 18, warmBrown);
                if (Button("Chapters", cx - 124f, my + mh - 56f, 198f, false, 52f)) SetPage(Page.Chapters);
                if (Button(g.outcome > 0 && level < 9 ? "Next chapter" : "Try again", cx + 116f, my + mh - 56f, 224f, true, 52f)) Choose(g.outcome > 0 && level < 9 ? level + 1 : level);
                GUI.matrix = prev;
                return;
            }

            // Chapter Brief modal (matching brief.png)
            {
                float mw = Min(620f, uiW - 48f), mh = Min(564f, uiH - 52f);
                float mx = cx - mw * 0.5f, my = cy - mh * 0.5f;
                ModalCard(mx, my, mw, mh, 24f);

                Text("CHAPTER " + (level + 1), cx, my + 52f, mw - 64f, 18, warmBrown, true);
                Text(g.l.name, cx, my + 104f, mw - 64f, 44, plum, true);
                RoundRect(mx + 64f, my + 146f, mw - 128f, 1.5f, 1f, tanLine);

                Text("Land " + g.l.required + " of " + g.tasks.Count + " pranks, then escape.", cx, my + 188f, mw - 64f, 24, ink, true);

                float legX = mx + 86f;
                float[] legY = { my + 244f, my + 296f, my + 348f };
                string[] pins = { "pin1", "pin0", "pin2" };
                string[] syms = { "?", "!", "~" };
                string[] legTxt = { "Search for an item.", "Set a prank. Wait for Crabtree.", "Climb inside a hiding spot." };
                for (int i = 0; i < 3; i++)
                {
                    Image(pins[i], legX, legY[i] - 21f, 34f, 42f);
                    Text(syms[i], legX + 17f, legY[i] - 5f, 30f, 18, Color.white);
                    TextLeft(legTxt[i], legX + 54f, legY[i], mw - 172f, 22, ink);
                }

                // Control hint cleanly sized inside the card
                Text("Tap to walk  •  Double-tap to run  •  Tap thoughts for plans", cx, my + 412f, mw - 64f, 17, warmBrown);

                if (Button("Chapters", cx - 124f, my + mh - 68f, 196f, false, 54f)) SetPage(Page.Chapters);
                if (Button("Start", cx + 114f, my + mh - 68f, 228f, true, 54f)) SetPage(Page.Play);
                GUI.matrix = prev;
            }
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

            // 18 subtle rising warm ambient motes (#fffac1ac)
            if (texCircle != null)
            {
                for (int i = 0; i < 18; i++)
                {
                    float mx2 = ((i * 197f + Sin(g.time * 0.7f + i) * 28f) % WORLD_W + WORLD_W) % WORLD_W;
                    float my2 = WORLD_H - (((i * 89f + g.time * (10f + (i % 5) * 3f)) % WORLD_H + WORLD_H) % WORLD_H);
                    float mr = 3.2f + (i % 3) * 1.4f;
                    GUI.color = new Color32(255, 250, 193, 145);
                    GUI.DrawTexture(new Rect(mx2 - mr, my2 - mr, mr * 2f, mr * 2f), texCircle);
                }
                GUI.color = Color.white;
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
            float bw = 206f, bh = 48f;
            float bx = Clamp(pos.X + (pos.X < 1040 ? 96f : -96f), bw * 0.5f + 12f, WORLD_W - bw * 0.5f - 12f);
            float by = Clamp(pos.Y - 82f, 66f, 610f);
            thoughtWorldRect = new Rect(bx - bw * 0.5f, by - bh * 0.5f, bw, bh);

            // Little white thought dots leading down to Crabtree
            if (texCircle != null)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.96f);
                GUI.DrawTexture(new Rect(pos.X + (bx - pos.X) * .28f - 4f, pos.Y - 46f, 8f, 8f), texCircle);
                GUI.DrawTexture(new Rect(pos.X + (bx - pos.X) * .48f - 6f, pos.Y - 58f, 12f, 12f), texCircle);
                GUI.color = Color.white;
            }
            RoundRect(thoughtWorldRect.x, thoughtWorldRect.y + 3f, bw, bh, 24f, new Color(0.16f, 0.08f, 0.26f, 0.22f));
            RoundRect(thoughtWorldRect.x, thoughtWorldRect.y, bw, bh, 24f, new Color(1f, 1f, 1f, 0.97f));
            Sprite("pose" + g.habit.icon, thoughtWorldRect.x + 26f, thoughtWorldRect.y + bh - 4f, 40f, false, 40f);
            Text(g.thought, thoughtWorldRect.x + 48f + (bw - 56f) * 0.5f, thoughtWorldRect.y + 18f, bw - 60f, 15, ink);
            float thoughtProg = g.busy ? Clamp01(1f - g.stay / Max(0.1f, g.habit.duration)) : 0.25f;
            DrawProgressBar(thoughtWorldRect.x + 52f, thoughtWorldRect.y + 34f, bw - 68f, 5f, thoughtProg, new Color32(150, 102, 216, 255), 2.5f);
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
            float idleCycle = (g.time + who * 1.3f) % 3.2f;
            int idleF = idleCycle < 1.1f ? 0 : idleCycle < 2.2f ? 1 : idleCycle < 2.38f ? 2 : 3;
            int f = a.moving ? (int)(a.phase * 4) % 4 : (who == 2 ? 1 : idleF);
            bool running = who == 0 ? g.run && !g.quiet : g.chase;
            string prefix = who == 2 ? "dog"
                : who == 1 ? (a.moving ? (running ? "rush" : "stroll") : "manidle")
                : (a.moving ? (g.quiet ? "tiptoe" : running ? "run" : "walk") : "idle");
            string key = prefix + (row + f);
            float bounce = a.moving ? Abs(Sin(a.phase * 2 * PI)) * (running ? 5.5f : 2.5f) : 0f;

            // Feet-anchored breathing (idle) + stride squash-and-stretch with breathing overlay (moving)
            float breath = Sin(g.time * 2.8f + who * 1.7f);
            float sx = 1f, sy = 1f;
            if (a.moving)
            {
                float wave = Sin(a.phase * 4 * PI);
                float amp = running ? 0.07f : 0.035f;
                sx = 1f - wave * amp - breath * 0.008f;
                sy = 1f + wave * amp + breath * 0.015f;
            }
            else if (who == 1 && g.stun > 0)
            {
                float wob = Sin(g.time * 18f) * 0.09f;
                sx = 1f + wob; sy = 1f - wob;
            }
            else
            {
                sx = 1f - breath * 0.014f;
                sy = 1f + breath * 0.028f;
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
            float pad = 14f;
            float pillH = 54f;

            // 1. Top-Left Expandable Checklist Card (matching gameplay.png & tasks.png)
            float clX = pad, clY = pad, clW = 296f;
            int rowCount = tasksExpanded ? g.tasks.Count : Min(2, g.tasks.Count);
            float clH = tasksExpanded ? (68f + rowCount * 31f + 12f) : (64f + rowCount * 24f + 10f);
            GradRoundRect(clX, clY, clW, clH, 18f, gradHudCard, 0.24f, 4f, 0.78f);

            // Clipboard icon + Chapter title + Pranks count + expand/collapse +/-
            if (icoClipboard != null) GUI.DrawTexture(new Rect(clX + 12f, clY + 11f, 30f, 30f), icoClipboard);
            TextLeft(g.l.name, clX + 48f, clY + 21f, clW - 86f, 19, ink);
            TextLeft("Pranks " + g.landed + "/" + g.l.required, clX + 48f, clY + 43f, clW - 86f, 16, ink);
            Text(tasksExpanded ? "−" : "+", clX + clW - 24f, clY + 38f, 28f, 22, plum);

            // Task rows
            int shown = 0;
            foreach (var s in g.tasks)
            {
                if (!tasksExpanded)
                {
                    if (shown >= 2) break;
                    if (s.done && g.tasks.Count > 2) continue;
                }
                float stepY = tasksExpanded ? 31f : 24f;
                float ry = clY + (tasksExpanded ? 76f : 72f) + stepY * shown++;
                DrawCheckbox(clX + 16f, ry - 8f, s.done, s.armed);
                Color lblCol = s.done ? new Color(0.22f, 0.56f, 0.34f) : ink;
                TextLeft(s.label, clX + 40f, ry, clW - (tasksExpanded ? 110f : 54f), 16, lblCol);
                if (tasksExpanded)
                {
                    string st = s.done ? "Done" : s.armed ? "Armed" : s.found ? "Arm" : "Find";
                    Color stCol = s.done ? new Color(0.16f, 0.60f, 0.32f) : plum;
                    TextRight(st, clX + clW - 18f, ry, 66f, 15, stCol);
                    if (HitUI(clX + 6f, ry - 14f, clW - 12f, 28f))
                    {
                        Cue(1);
                        g.focus = s;
                        g.Tell(s.found ? s.label : "Find " + s.item);
                        tasksExpanded = false;
                        return;
                    }
                }
            }
            if (HitUI(clX, clY, clW, tasksExpanded ? 60f : clH))
            {
                Cue(1);
                tasksExpanded = !tasksExpanded;
                return;
            }
            if (tasksExpanded && HitUI(clX, clY, clW, clH)) return;

            // 2. Top-Right Pause Squircle Button
            float pauseSz = 54f;
            float pauseX = uiW - pad - pauseSz, pauseY = pad;
            bool pauseHover = uiMouse.X >= pauseX && uiMouse.X <= pauseX + pauseSz && uiMouse.Y >= pauseY && uiMouse.Y <= pauseY + pauseSz;
            GradRoundRect(pauseX, pauseY + (pauseHover ? -1f : 0f), pauseSz, pauseSz, 18f, pauseHover ? gradSecondaryHover : gradHudCard, 0.24f, 4f, 0.80f);
            // Crisp || pause bars
            RoundRect(pauseX + 18f, pauseY + 15f + (pauseHover ? -1f : 0f), 6.5f, 24f, 3f, ink);
            RoundRect(pauseX + 29.5f, pauseY + 15f + (pauseHover ? -1f : 0f), 6.5f, 24f, 3f, ink);
            if (HitUI(pauseX, pauseY, pauseSz, pauseSz)) { Cue(1); SetPage(Page.Pause); return; }

            // 3. Top Status Pills (Timer, Audience, View plans) spaced evenly between Checklist and Pause
            float stripLeft = clX + clW + 16f;
            float stripRight = pauseX - 16f;
            float avail = stripRight - stripLeft;
            float gap = 14f;
            float timerW = Clamp(avail * 0.185f, 134f, 166f);
            float audW = Clamp(avail * 0.375f, 240f, 326f);
            float rageW = Clamp(avail * 0.405f, 250f, 344f);
            float totalStrip = timerW + audW + rageW + gap * 2f;
            if (totalStrip > avail)
            {
                float k = (avail - gap * 2f) / (timerW + audW + rageW);
                timerW *= k; audW *= k; rageW *= k;
                totalStrip = avail;
            }
            float sx = stripLeft + (avail - totalStrip) * 0.5f;
            float sy = pad;

            // Timer Pill
            GradRoundRect(sx, sy, timerW, pillH, pillH * 0.5f, gradHudCard, 0.22f, 4f, 0.80f);
            if (icoClock != null) GUI.DrawTexture(new Rect(sx + 14f, sy + 11f, 30f, 30f), icoClock);
            int sec = CeilToInt(g.clock);
            bool lowTime = sec <= 30;
            Color tCol = lowTime ? (Sin(g.time * 8f) > 0 ? new Color(0.90f, 0.18f, 0.18f) : ink) : ink;
            Text((sec / 60).ToString("00") + ":" + (sec % 60).ToString("00"), sx + 44f + (timerW - 54f) * 0.5f, sy + pillH * 0.5f, timerW - 56f, 26, tCol);

            // Audience Pill
            float ax = sx + timerW + gap;
            GradRoundRect(ax, sy, audW, pillH, pillH * 0.5f, gradHudCard, 0.22f, 4f, 0.80f);
            if (icoPeople != null) GUI.DrawTexture(new Rect(ax + 14f, sy + 11f, 32f, 32f), icoPeople);
            float aTrackX = ax + 54f, aTrackW = audW - 72f;
            TextLeft("Audience", aTrackX, sy + 16f, aTrackW, 15, ink);
            RoundRect(aTrackX, sy + 29f, aTrackW, 12f, 6f, new Color32(204, 187, 224, 255));
            if (displayScoreFill > 0.005f)
                RoundRect(aTrackX, sy + 29f, aTrackW * Clamp01(displayScoreFill), 12f, 6f, gold);
            float[] starMarks = { 0.32f, 0.60f, 0.90f };
            for (int j = 0; j < 3; j++)
            {
                float stX = aTrackX + aTrackW * starMarks[j] - 12f;
                Image(g.landed >= g.l.required && j < g.Stars ? "star1" : "star0", stX, sy + 22f, 24f, 24f);
            }

            // View Plans / Rage Pill
            float rx = ax + audW + gap;
            bool plansHover = uiMouse.X >= rx && uiMouse.X <= rx + rageW && uiMouse.Y >= sy && uiMouse.Y <= sy + pillH;
            GradRoundRect(rx, sy + (plansHover ? -1f : 0f), rageW, pillH, pillH * 0.5f, plansHover ? gradSecondaryHover : gradHudCard, 0.22f, 4f, 0.80f);
            Sprite("face4", rx + 34f, sy + pillH - 2f, 46f);
            float rTrackX = rx + 64f, rTrackW = rageW - 84f;
            TextLeft(g.chase ? "Chasing! ›" : "View plans ›", rTrackX, sy + 16f, rTrackW, 16, g.chase ? new Color(0.88f, 0.18f, 0.18f) : ink);
            RoundRect(rTrackX, sy + 29f, rTrackW, 12f, 6f, new Color32(204, 187, 224, 255));
            Color rageCol = g.chase ? new Color(0.92f, 0.24f, 0.26f) : new Color32(150, 102, 216, 255);
            if (displayRageFill > 0.005f)
                RoundRect(rTrackX, sy + 29f, rTrackW * Clamp01(displayRageFill), 12f, 6f, rageCol);
            if (HitUI(rx, sy, rageW, pillH)) { Cue(1); SetPage(Page.Plans); return; }

            // 4. Bottom-Left Inventory Slots (4 crisp rounded white-lilac squares)
            int count = 0;
            float slotSz = 68f, slotGap = 10f;
            float invY = uiH - slotSz - 14f;
            foreach (var t in g.tasks) if (t.found && !t.armed && !t.done)
                {
                    float ix = 16f + count++ * (slotSz + slotGap);
                    bool focused = g.focus == t;
                    float pop = 1f + invBounce * 0.10f * Sin(invBounce * PI);
                    float sz = slotSz * pop;
                    float ox = ix + (slotSz - sz) * 0.5f, oy = invY + (slotSz - sz) * 0.5f;
                    GradRoundRect(ox, oy, sz, sz, 16f, gradSecondary, 0.24f, 4f, 0.85f);
                    if (focused) RoundBorder(ox, oy, sz, sz, 16f, 2.5f, gold);
                    Image("item" + t.id, ox + 7f, oy + 7f, sz - 14f, sz - 14f);
                    if (HitUI(ix, invY, slotSz, slotSz)) { Cue(1); g.focus = t; g.Tell(t.label); return; }
                }
            for (int i = count; i < 4; i++)
                GradRoundRect(16f + i * (slotSz + slotGap), invY, slotSz, slotSz, 16f, gradSecondary, 0.20f, 3.5f, 0.80f);

            // 5. Bottom-Right Tiptoe Toggle Pill (or Hide Controls)
            if (g.hide != null)
            {
                if (Button(g.fast ? "1x" : "3x", uiW - 224f, uiH - 46f, 76f, g.fast, 52f)) { g.fast = !g.fast; return; }
                if (Button("Leave", uiW - 96f, uiH - 46f, 156f, true, 52f)) { g.Leave(); return; }
            }
            else
            {
                float tw = 278f, th = 64f;
                float tx = uiW - tw - 16f, ty = uiH - th - 14f;
                bool hover = uiMouse.X >= tx && uiMouse.X <= tx + tw && uiMouse.Y >= ty && uiMouse.Y <= ty + th;
                GradRoundRect(tx, ty + (hover ? -1f : 0f), tw, th, th * 0.5f, g.quiet ? gradTiptoeOn : gradTiptoe, 0.26f, 4f, 0.72f);
                if (icoFeet != null) GUI.DrawTexture(new Rect(tx + 18f, ty + 13f + (hover ? -1f : 0f), 36f, 36f), icoFeet);
                TextLeft("Tiptoe", tx + 64f, ty + th * 0.5f + (hover ? -1f : 0f), 116f, 26, ink);

                // Sliding toggle switch (white circular thumb on purple/lilac track)
                float sw = 72f, sh2 = 38f, swx = tx + tw - sw - 16f, swy = ty + (th - sh2) * 0.5f + (hover ? -1f : 0f);
                Color track = Color.Lerp(new Color32(162, 138, 192, 255), new Color32(106, 62, 178, 255), tiptoeAnim);
                RoundRect(swx, swy, sw, sh2, sh2 * 0.5f, track);
                float kx = Lerp(swx + 4f, swx + sw - 34f, tiptoeAnim);
                if (texCircle != null)
                {
                    GUI.color = new Color(0.14f, 0.08f, 0.22f, 0.18f);
                    GUI.DrawTexture(new Rect(kx, swy + 5f, 30f, 30f), texCircle);
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(kx, swy + 4f, 30f, 30f), texCircle);
                }
                else RoundRect(kx, swy + 4f, 30f, 30f, 15f, Color.white);

                if (HitUI(tx, ty, tw, th)) { Cue(1); g.quiet = !g.quiet; return; }
            }

            // 6. Bottom-Center Dark Plum Hint Pill
            string hint = g.notice > 0 && !string.IsNullOrEmpty(g.message) ? g.message
                : g.hide != null ? "Hidden • Tap floor or Space to leave"
                : g.landed >= g.l.required ? "Head to the front door to escape!"
                : count > 0 ? "Tap a red ! to set your prank."
                : "Tap a blue ? to find your first item.";
            float leftEdge = 16f + 4f * (slotSz + slotGap) + 12f;
            float rightEdge = uiW - 294f - 12f;
            float maxHintW = Max(260f, rightEdge - leftEdge);
            float hw = Min(430f, maxHintW);
            float hx = (leftEdge + rightEdge) * 0.5f - hw * 0.5f;
            float hy = uiH - 54f;
            RoundRect(hx, hy + 3f, hw, 40f, 20f, new Color(0.10f, 0.04f, 0.16f, 0.25f));
            RoundRect(hx, hy, hw, 40f, 20f, new Color(54f / 255f, 34f / 255f, 78f / 255f, 0.90f));
            Text(hint, hx + hw * 0.5f, hy + 20f, hw - 28f, 16, Color.white);

            // World click handling (exact inverse camera conversion!)
            if (!clicked || worldMouse.X < 0 || worldMouse.X > WORLD_W || worldMouse.Y < 0 || worldMouse.Y > WORLD_H) return;

            // Tapping Crabtree's thought bubble opens Plans
            if (thoughtWorldRect.Contains(new Vector2(worldMouse.X, worldMouse.Y)))
            {
                clicked = false;
                Cue(1);
                SetPage(Page.Plans);
                return;
            }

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
