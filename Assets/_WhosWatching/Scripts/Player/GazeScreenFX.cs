using UnityEngine;

namespace WhosWatching
{
    // Local-only presentation of gaze effects for the person at this keyboard:
    // edge vignette, gain flash + pop text, multiplier chip, reticle rings and "who's watching me" eyes.
    // Reads replicated GazeState only; changes nothing on the network.
    public static class GazeScreenFX
    {
        const float Hold = 0.25f;      // keep an effect this long after it drops, so the 0.15 s lock edge can't flicker
        const float EaseIn = 0.22f, EaseOut = 0.32f;
        static float ally, enemy, allyTarget, enemyTarget, allyHoldUntil, enemyHoldUntil;
        static bool allyOn, enemyOn;
        static float flashAlly, flashEnemy, popUntil;
        static string popText = "";
        static Color popColor;

        public static Color AllyColor => GameSettings.ColorBlindFX ? new Color(0.25f, 0.6f, 1f) : GameUI.Mint;
        public static Color EnemyColor => GameSettings.ColorBlindFX ? new Color(1f, 0.55f, 0.1f) : new Color(0.95f, 0.16f, 0.36f);

        // Vignette strength for N watchers at an intensity (0 off, 0.5 low, 1 full).
        public static float Strength(int count, float intensity)
        {
            if (count <= 0 || intensity <= 0) return 0;
            float s = count == 1 ? 0.5f : count == 2 ? 0.75f : 0.9f;
            return Mathf.Clamp01(s * intensity);
        }

        // Two-beat pulse, ~55 bpm, in [0,1].
        public static float Heartbeat(float t)
        {
            float f = Mathf.Repeat(t, 1.1f) / 1.1f;
            float a = Mathf.Exp(-Mathf.Pow((f - 0.05f) / 0.045f, 2));
            float b = 0.6f * Mathf.Exp(-Mathf.Pow((f - 0.22f) / 0.05f, 2));
            return Mathf.Clamp01(a + b);
        }

        public static void Reset()
        {
            ally = enemy = allyTarget = enemyTarget = flashAlly = flashEnemy = 0;
            allyOn = enemyOn = false; popUntil = 0;
        }

        // Call once per OnGUI pass, before the rest of the HUD.
        public static void Draw(NetworkPlayer local)
        {
            if (!local) return;
            var state = local.Gaze.Value;
            float intensity = GameSettings.ScreenFXIntensity;
            if (Event.current.type == EventType.Repaint) Step(state, intensity);

            float W = GameUI.Width, H = GameUI.Height;
            float strength = Mathf.Max(ally, enemy);
            if (strength > 0.001f)
            {
                Color c = ally + enemy > 0 ? Color.Lerp(AllyColor, EnemyColor, enemy / (ally + enemy)) : AllyColor;
                float pulse = enemy > ally ? 0.8f + 0.2f * Heartbeat(Time.time) : 1f;
                c.a = Mathf.Clamp01(strength * 0.8f * pulse);
                HudTextures.DrawTinted(new Rect(0, 0, W, H), HudTextures.Vignette, c);
            }
            // Gain flash: a brief brighter edge
            if (flashAlly > 0) { var c = AllyColor; c.a = flashAlly * 0.55f * Mathf.Max(0.4f, intensity); HudTextures.DrawTinted(new Rect(0, 0, W, H), HudTextures.Vignette, c); }
            if (flashEnemy > 0) { var c = EnemyColor; c.a = flashEnemy * 0.6f * Mathf.Max(0.4f, intensity); HudTextures.DrawTinted(new Rect(0, 0, W, H), HudTextures.Vignette, c); }

            // Pop text when an effect starts
            if (Time.time < popUntil && intensity > 0)
            {
                float t = 1f - (popUntil - Time.time) / 1.2f;          // 0 → 1
                float rise = Mathf.SmoothStep(0, 1, t) * 14f;
                var c = popColor; c.a = t < 0.75f ? 1f : Mathf.InverseLerp(1f, 0.75f, t);
                var style = new GUIStyle(GameUI.Heading) { alignment = TextAnchor.MiddleCenter, fontSize = 22 };
                GameUI.OutlinedLabel(new Rect(0, H * 0.5f - 96 - rise, W, 32), popText, style, c, new Color(0, 0, 0, c.a * 0.85f), 2f);
            }
        }

        static void Step(GazeState state, float intensity)
        {
            float now = Time.time, dt = Time.unscaledDeltaTime;
            float a = Strength(state.Allies, intensity), e = Strength(state.Enemies, intensity);
            if (a > 0) { allyTarget = a; allyHoldUntil = now + Hold; } else if (now >= allyHoldUntil) allyTarget = 0;
            if (e > 0) { enemyTarget = e; enemyHoldUntil = now + Hold; } else if (now >= enemyHoldUntil) enemyTarget = 0;
            ally = Mathf.MoveTowards(ally, allyTarget, dt / (allyTarget > ally ? EaseIn : EaseOut));
            enemy = Mathf.MoveTowards(enemy, enemyTarget, dt / (enemyTarget > enemy ? EaseIn : EaseOut));

            // Edges on the held (debounced) state, not the raw lock flicker.
            bool aOn = state.Allies > 0 || now < allyHoldUntil, eOn = state.Enemies > 0 || now < enemyHoldUntil;
            if (aOn && !allyOn) { flashAlly = 1; Pop($"BOOSTED  ×{state.Move:0.0#}", AllyColor); }
            if (eOn && !enemyOn) { flashEnemy = 1; Pop($"WATCHED!  ×{state.Move:0.0#}", EnemyColor); }
            allyOn = aOn; enemyOn = eOn;
            flashAlly = Mathf.MoveTowards(flashAlly, 0, dt / 0.35f);
            flashEnemy = Mathf.MoveTowards(flashEnemy, 0, dt / 0.35f);
        }

        static void Pop(string text, Color c) { popText = text; popColor = c; popUntil = Time.time + 1.2f; }

        // Rings around the reticle: you are boosting an ally / staring down an enemy. Plus the movement multiplier chip.
        public static void DrawReticleState(NetworkPlayer local)
        {
            if (!local) return;
            var state = local.Gaze.Value;
            float cx = GameUI.Width * 0.5f, cy = GameUI.Height * 0.5f;
            if (state.OutgoingAllies > 0)
            {
                float r = 15 + Mathf.Sin(Time.time * 4f) * 1.5f;
                var c = AllyColor; c.a = 0.85f;
                HudTextures.DrawTinted(new Rect(cx - r, cy - r, r * 2, r * 2), HudTextures.Ring, c);
            }
            if (state.OutgoingEnemies > 0)
            {
                float r = 21;
                var c = EnemyColor; c.a = 0.8f;
                HudTextures.DrawTinted(new Rect(cx - r, cy - r, r * 2, r * 2), HudTextures.Ring, c);
            }
            if (Mathf.Abs(state.Move - 1f) > 0.01f)
            {
                bool up = state.Move > 1f;
                var style = new GUIStyle(GameUI.BoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 13 };
                GameUI.OutlinedLabel(new Rect(cx - 50, cy + 24, 100, 20), $"{(up ? "▲" : "▼")} {state.Move:0.0#}x", style,
                    up ? AllyColor : EnemyColor, new Color(0, 0, 0, 0.85f), 1.5f);
            }
        }

        // An eye for every player currently looking at the local player: above them if visible,
        // else on the screen edge in their direction. Team colour for allies, enemy colour for rivals.
        public static void DrawWatchers(NetworkPlayer local, Camera cam)
        {
            if (!local || !cam || NetworkGameManager.Instance == null) return;
            ulong me = local.NetworkObjectId;
            var lobby = TeamLobby.Instance;
            Vector2 size = new(GameUI.Width, GameUI.Height);
            foreach (var p in NetworkGameManager.Instance.Gaze.Players)
            {
                if (!p || p == local || !p.IsSpawned || !p.Gaze.Value.ContainsTarget(me)) continue;
                bool ally = p.Team.Value == local.Team.Value;
                Color c = ally ? (lobby ? Color.Lerp(lobby.Color(p.Team.Value), AllyColor, 0.35f) : AllyColor) : EnemyColor;
                Vector3 head = p.transform.position + Vector3.up * 1.95f;
                Vector2 gui = HudMath.ToGui(cam, head, out bool behind);
                bool off = HudMath.EdgeClamp(gui, behind, size, 56, out Vector2 at, out float angle);
                float pulse = 1f + Mathf.Sin(Time.time * 6f + p.NetworkObjectId) * 0.06f;
                float w = 34 * pulse, h = 21 * pulse;
                if (off)
                {
                    // Small pointer + eye, so you know which way to look.
                    Vector2 dir = new(Mathf.Sin(angle * Mathf.Deg2Rad), -Mathf.Cos(angle * Mathf.Deg2Rad));
                    Vector2 tip = at + dir * 20;
                    HudTextures.DrawRotated(new Rect(tip.x - 8, tip.y - 8, 16, 16), HudTextures.Arrow, c, angle);
                    HudTextures.DrawTinted(new Rect(at.x - 22, at.y - 16, 44, 32), HudTextures.Dot, new Color(0, 0, 0, 0.55f));
                }
                HudTextures.DrawTinted(new Rect(at.x - w * 0.5f, at.y - h * 0.5f, w, h), HudTextures.Eye, c);
            }
        }
    }
}
