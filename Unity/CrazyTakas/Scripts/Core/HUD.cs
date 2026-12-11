using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CrazyTakas
{
    /// <summary>
    /// All on-screen UI, drawn with IMGUI so the project needs no Canvas/TextMeshPro setup:
    /// crosshair, interaction prompt + hold bar, objectives, subtitles, stamina/battery,
    /// fades, title card, newspaper reader, pause menu, death and escape screens.
    /// </summary>
    public class HUD : MonoBehaviour
    {
        public static HUD I { get; private set; }

        public string objective = "";
        public bool showVitals = true;
        public Texture2D newspaper;

        string prompt;
        float promptProgress = -1f;
        string subtitle;
        float subtitleUntil;
        readonly Queue<(string text, float dur)> subQueue = new Queue<(string, float)>();
        string centerMsg;
        float centerUntil;
        float fade = 1f, fadeTarget = 0f, fadeSpeed = 1f;
        Color fadeColor = Color.black;
        float redFlash;
        bool readingPaper;
        public bool ReadingPaper => readingPaper;
        public bool Paused { get; private set; }
        public bool BlockGameplay => readingPaper || Paused || bigScreen != null;

        string bigScreen, bigSub;
        string titleText, titleSub;
        Texture2D white;

        public PlayerController player;
        public Flashlight flashlight;

        GUIStyle sPrompt, sSub, sObj, sCenter, sBig, sBigSub, sSmall, sTitle;

        void Awake()
        {
            I = this;
            white = Texture2D.whiteTexture;
            if (newspaper == null) newspaper = Resources.Load<Texture2D>("Newspaper");
        }

        void Update()
        {
            fade = Mathf.MoveTowards(fade, fadeTarget, Time.unscaledDeltaTime * fadeSpeed);
            redFlash = Mathf.MoveTowards(redFlash, 0f, Time.unscaledDeltaTime * 0.8f);
            if (subtitle != null && Time.unscaledTime > subtitleUntil)
            {
                subtitle = null;
            }
            if (subtitle == null && subQueue.Count > 0)
            {
                var s = subQueue.Dequeue();
                subtitle = s.text;
                subtitleUntil = Time.unscaledTime + s.dur;
            }

            if (readingPaper && (InputWrap.InteractDown() || InputWrap.PauseDown() || InputWrap.SkipDown()))
            {
                readingPaper = false;
                AudioFX.Play2D(SoundSynth.Click(), 0.4f, 0.6f);
                return;
            }
            if (bigScreen == null && !readingPaper && InputWrap.PauseDown()) SetPaused(!Paused);
            if (bigScreen != null && InputWrap.RetryDown())
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
            Cursor.lockState = (Paused || bigScreen != null) ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = Paused || bigScreen != null;
        }

        void SetPaused(bool p)
        {
            Paused = p;
            Time.timeScale = p ? 0f : 1f;
            AudioListener.pause = p;
        }

        // ------------------------------------------------------------------ API
        public void Prompt(string text, float progress = -1f) { prompt = text; promptProgress = progress; }
        public void ClearPrompt() { prompt = null; promptProgress = -1f; }

        public void Subtitle(string text, float seconds = 4f, bool queue = true)
        {
            if (!queue || subtitle == null) { subtitle = text; subtitleUntil = Time.unscaledTime + seconds; }
            else subQueue.Enqueue((text, seconds));
        }

        public float SubtitleQueueTime()
        {
            float t = subtitle != null ? Mathf.Max(0, subtitleUntil - Time.unscaledTime) : 0;
            foreach (var s in subQueue) t += s.dur;
            return t;
        }

        public void Center(string text, float seconds = 3f) { centerMsg = text; centerUntil = Time.unscaledTime + seconds; }
        public void FadeTo(float alpha, float seconds, Color? color = null)
        {
            fadeTarget = alpha;
            fadeSpeed = seconds <= 0 ? 999f : Mathf.Abs(alpha - fade) / seconds + 0.0001f;
            if (color.HasValue) fadeColor = color.Value;
        }
        public void SetFade(float alpha) { fade = fadeTarget = alpha; }
        public void RedFlash(float amount = 1f) { redFlash = Mathf.Max(redFlash, amount); }
        public void ShowNewspaper() { readingPaper = true; }
        public void Title(string title, string sub) { titleText = title; titleSub = sub; }
        public void BigScreen(string title, string sub) { bigScreen = title; bigSub = sub; }

        // ------------------------------------------------------------------ drawing
        void Styles()
        {
            if (sPrompt != null) return;
            sPrompt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 20 };
            sPrompt.normal.textColor = new Color(0.92f, 0.9f, 0.85f);
            sSub = new GUIStyle(sPrompt) { fontSize = 24, wordWrap = true };
            sObj = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, fontSize = 18, wordWrap = true };
            sObj.normal.textColor = new Color(0.85f, 0.82f, 0.75f, 0.9f);
            sCenter = new GUIStyle(sPrompt) { fontSize = 30, fontStyle = FontStyle.Bold, wordWrap = true };
            sCenter.normal.textColor = new Color(0.85f, 0.12f, 0.1f);
            sBig = new GUIStyle(sPrompt) { fontSize = 64, fontStyle = FontStyle.Bold };
            sBig.normal.textColor = new Color(0.75f, 0.05f, 0.05f);
            sBigSub = new GUIStyle(sPrompt) { fontSize = 22, wordWrap = true };
            sSmall = new GUIStyle(sObj) { fontSize = 14 };
            sTitle = new GUIStyle(sPrompt) { fontSize = 92, fontStyle = FontStyle.Bold };
            sTitle.normal.textColor = new Color(0.7f, 0.04f, 0.04f);
        }

        void Shadowed(Rect r, string text, GUIStyle st)
        {
            var c = st.normal.textColor;
            st.normal.textColor = new Color(0, 0, 0, c.a * 0.85f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, st);
            st.normal.textColor = c;
            GUI.Label(r, text, st);
        }

        void OnGUI()
        {
            Styles();
            float W = Screen.width, H = Screen.height;
            float k = H / 1080f;
            sPrompt.fontSize = (int)(22 * k); sSub.fontSize = (int)(26 * k); sObj.fontSize = (int)(20 * k);
            sCenter.fontSize = (int)(34 * k); sBig.fontSize = (int)(80 * k); sBigSub.fontSize = (int)(26 * k);
            sSmall.fontSize = (int)(16 * k); sTitle.fontSize = (int)(110 * k);

            bool gameplay = bigScreen == null && titleText == null && !readingPaper;

            if (gameplay && player != null && !player.IsHidden && player.ControlEnabled)
            {
                // crosshair dot
                GUI.color = new Color(1, 1, 1, prompt != null ? 0.9f : 0.35f);
                float d = (prompt != null ? 6 : 4) * k;
                GUI.DrawTexture(new Rect(W / 2 - d / 2, H / 2 - d / 2, d, d), white);
                GUI.color = Color.white;
            }

            if (gameplay && prompt != null)
            {
                Shadowed(new Rect(0, H * 0.56f, W, 40 * k), prompt, sPrompt);
                if (promptProgress >= 0f)
                {
                    float bw = 260 * k, bh = 6 * k;
                    var r = new Rect(W / 2 - bw / 2, H * 0.56f + 44 * k, bw, bh);
                    GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(r, white);
                    GUI.color = new Color(0.85f, 0.75f, 0.5f);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(promptProgress), r.height), white);
                    GUI.color = Color.white;
                }
            }

            if (gameplay && !string.IsNullOrEmpty(objective))
                Shadowed(new Rect(28 * k, 24 * k, W * 0.45f, 200 * k), objective, sObj);

            if (gameplay && showVitals && player != null && player.ControlEnabled)
            {
                float bw = 180 * k, bh = 5 * k, x = 28 * k, y = H - 60 * k;
                Bar(new Rect(x, y, bw, bh), player.Stamina01, new Color(0.75f, 0.75f, 0.7f, 0.8f), "STAMINA");
                if (flashlight != null)
                    Bar(new Rect(x, y + 26 * k, bw, bh), flashlight.Battery01,
                        flashlight.Battery01 < 0.15f ? new Color(0.8f, 0.2f, 0.1f) : new Color(0.9f, 0.8f, 0.45f, 0.8f), "FLASHLIGHT");
            }

            if (subtitle != null && !readingPaper)
                Shadowed(new Rect(W * 0.15f, H * 0.8f, W * 0.7f, 100 * k), subtitle, sSub);

            if (centerMsg != null && Time.unscaledTime < centerUntil && !readingPaper)
            {
                float a = Mathf.Clamp01(centerUntil - Time.unscaledTime);
                var c = sCenter.normal.textColor; sCenter.normal.textColor = new Color(c.r, c.g, c.b, a);
                Shadowed(new Rect(W * 0.1f, H * 0.3f, W * 0.8f, 120 * k), centerMsg, sCenter);
                sCenter.normal.textColor = c;
            }

            if (player != null && player.IsHidden && gameplay)
                Shadowed(new Rect(0, H * 0.9f, W, 40 * k), "Hiding...  [E] leave", sPrompt);

            // red damage/scare flash + low-health vignette feel
            if (redFlash > 0f)
            {
                GUI.color = new Color(0.5f, 0f, 0f, redFlash * 0.6f);
                GUI.DrawTexture(new Rect(0, 0, W, H), white);
                GUI.color = Color.white;
            }

            if (fade > 0.001f)
            {
                GUI.color = new Color(fadeColor.r, fadeColor.g, fadeColor.b, fade);
                GUI.DrawTexture(new Rect(0, 0, W, H), white);
                GUI.color = Color.white;
            }

            if (titleText != null)
            {
                Shadowed(new Rect(0, H * 0.34f, W, 140 * k), titleText, sTitle);
                Shadowed(new Rect(0, H * 0.52f, W, 60 * k), titleSub ?? "", sBigSub);
                Shadowed(new Rect(0, H * 0.88f, W, 40 * k),
                    "Made with Unity + Blender  -  textures & props: Poly Haven (CC0)  -  base mesh: Blender Studio (CC0)", sSmall);
            }

            if (readingPaper && newspaper != null)
            {
                GUI.color = new Color(0, 0, 0, 0.85f);
                GUI.DrawTexture(new Rect(0, 0, W, H), white);
                GUI.color = Color.white;
                float ph = H * 0.94f, pw = ph * newspaper.width / newspaper.height;
                GUI.DrawTexture(new Rect(W / 2 - pw / 2, H * 0.03f, pw, ph), newspaper, ScaleMode.ScaleToFit);
                Shadowed(new Rect(0, H * 0.965f, W, 30 * k), "[E] put it down", sSmall);
            }

            if (bigScreen != null)
            {
                Shadowed(new Rect(0, H * 0.32f, W, 120 * k), bigScreen, sBig);
                Shadowed(new Rect(W * 0.2f, H * 0.48f, W * 0.6f, 160 * k), bigSub ?? "", sBigSub);
            }

            if (Paused) DrawPause(W, H, k);
        }

        void Bar(Rect r, float v, Color c, string label)
        {
            GUI.color = new Color(0, 0, 0, 0.5f); GUI.DrawTexture(r, white);
            GUI.color = c; GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(v), r.height), white);
            GUI.color = new Color(1, 1, 1, 0.55f);
            GUI.Label(new Rect(r.x, r.y - 20 * (Screen.height / 1080f), r.width, 20 * (Screen.height / 1080f)), label, sSmall);
            GUI.color = Color.white;
        }

        void DrawPause(float W, float H, float k)
        {
            GUI.color = new Color(0, 0, 0, 0.75f);
            GUI.DrawTexture(new Rect(0, 0, W, H), white);
            GUI.color = Color.white;
            Shadowed(new Rect(0, H * 0.25f, W, 100 * k), "PAUSED", sBig);
            float bw = 320 * k, bh = 48 * k, x = W / 2 - bw / 2, y = H * 0.42f;
            if (GUI.Button(new Rect(x, y, bw, bh), "Resume")) SetPaused(false);
            if (GUI.Button(new Rect(x, y + 60 * k, bw, bh), "Restart chapter"))
            {
                SetPaused(false);
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
            GUI.Label(new Rect(x, y + 125 * k, bw, 30 * k), "Mouse sensitivity: " + InputWrap.LookSensitivity.ToString("0.00"), sSmall);
            InputWrap.LookSensitivity = GUI.HorizontalSlider(new Rect(x, y + 150 * k, bw, 20 * k), InputWrap.LookSensitivity, 0.2f, 3f);
            if (GUI.Button(new Rect(x, y + 190 * k, bw, bh), "Quit")) Application.Quit();
            Shadowed(new Rect(0, H * 0.82f, W, 120 * k),
                "WASD move   SHIFT sprint   CTRL crouch   E interact   F flashlight   ESC pause", sSmall);
        }

        public IEnumerator Co_FadeOut(float seconds)
        {
            FadeTo(1f, seconds);
            yield return new WaitForSecondsRealtime(seconds);
        }
    }
}
