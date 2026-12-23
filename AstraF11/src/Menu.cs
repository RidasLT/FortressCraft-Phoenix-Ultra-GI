using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Astra.ReflectionTest
{
    public sealed class ReflectionMenu : FortressCraftMod
    {
        static ReflectionMenu owner;
        readonly Controls controls = new Controls();
        const KeyCode Key = KeyCode.KeypadDivide;
        bool registered, running, open, drag, closing, failed, visible;
        CursorLockMode previous;
        float next;
        Camera target;
        public override ModRegistrationData Register()
        {
            registered = !Application.isBatchMode;
            OnEnable();
            return new ModRegistrationData();
        }
        void OnEnable()
        {
            if (!registered || failed || running || owner || !isActiveAndEnabled) return;
            owner = this; running = true;
            RenderPipelineManager.endCameraRendering += Rendered;
            Controls.Log("0.1.0 registered / Numpad Divide");
        }
        void Rendered(ScriptableRenderContext context, Camera cam)
        {
            if (!running || cam != target || (!open && controls.Ssr && controls.Spec)) return;
            try { controls.Sample(cam); } catch (Exception e) { Fail(e); }
        }
        void Fail(Exception e) { failed = true; Debug.LogException(e); OnDisable(); }
        void OnDisable()
        {
            if (!running) return;
            running = false;
            RenderPipelineManager.endCameraRendering -= Rendered;
            owner = null;
            try { Close(); } finally { controls.Release(); target = null; }
        }
        void OnDestroy() => OnDisable();
        void OnApplicationFocus(bool focused) { if (!focused) Close(); }
        static bool Busy()
        {
            var snapshot = PhoenixInput.CreateBindingSnapshot();
            foreach (var binding in PhoenixInput.Bindings)
                for (int i = 0; i < 2; i++)
                {
                    var path = snapshot.Get(binding.Id, i) ?? "";
                    if (path.IndexOf("numpadDivide", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       path.IndexOf("KeypadDivide", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            return false;
        }
        static bool Held() => PhoenixInput.PhysicalMouseButton(0, 0) ||
            PhoenixInput.PhysicalMouseButton(1, 0) || PhoenixInput.PhysicalMouseButton(2, 0);
        void Close()
        {
            if (!open) return;
            open = closing = drag = false;
            if (ReferenceEquals(PhoenixInput.TextInputOwner, this))
            {
                PhoenixInput.EndTextInput(this);
                Cursor.lockState = previous; Cursor.visible = visible;
            }
            Controls.Log("menu closed");
        }
        void LateUpdate()
        {
            if (!running) return;
            try { Tick(); } catch (Exception e) { Fail(e); }
        }
        void Tick()
        {
            var world = WorldScript.instance;
            var player = world == null ? null : world.localPlayerInstance;
            var cam = player == null ? null : player.PlayerCamera;
            if (GameState.State != GameStateEnum.Playing || !GameState.PlayerSpawnedAndHadUpdates ||
                !cam || !cam.isActiveAndEnabled || cam != Camera.main || cam.targetTexture ||
                !(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset) ||
                !cam.TryGetComponent<HDAdditionalCameraData>(out var hd))
            {
                Close(); controls.Release(); target = null; return;
            }
            if (target != cam) { Close(); controls.Release(); target = cam; next = 0; }
            if (!open && Application.isFocused && Cursor.lockState == CursorLockMode.Locked &&
                PhoenixInput.GameplayInputAllowed && PhoenixInput.TextInputOwner == null &&
                PhoenixInput.GetKeyDown(Key) && !Held())
            {
                if (Busy()) { Controls.Log("key already bound; blocked"); return; }
                previous = Cursor.lockState; visible = Cursor.visible;
                open = true; next = 0; controls.Sampled = false;
                PhoenixInput.BeginTextInput(this);
                Controls.Log("menu open");
            }
            else if (open && (PhoenixInput.TextKeyDown(Key, this) || PhoenixInput.TextKeyDown(KeyCode.Escape, this)))
                closing = true;
            if ((open || !controls.Ground || controls.Percent != 100 || !controls.Spec || !controls.Ssr)
                && Time.unscaledTime >= next)
            {
                controls.Sync(hd); next = Time.unscaledTime + 0.15f;
            }
            if (!open) return;
            if (!PhoenixInput.OwnsTextInput(this) || PhoenixInput.GameplayInputAllowed ||
                !Application.isFocused || (closing && !Held())) { Close(); return; }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (!closing) Pointer();
        }
        float Zoom => Mathf.Min(Screen.width / 1040f, Screen.height / 720f);
        Vector2 Origin => new Vector2((Screen.width / Zoom - 880) * .5f, (Screen.height / Zoom - 544) * .5f);
        Vector2 Mouse { get { var m = PhoenixInput.MousePosition; return new Vector2(m.x, Screen.height - m.y) / Zoom - Origin; } }
        static Rect Switch(int y) => new Rect(744, y, 98, 36);
        static Rect ResetButton => new Rect(572, 469, 270, 48);
        static Rect Exit => new Rect(818, 16, 44, 42);
        void Pointer()
        {
            var p = Mouse;
            if (PhoenixInput.PhysicalMouseButton(0, 1))
            {
                if (Exit.Contains(p)) closing = true;
                else if (ResetButton.Contains(p)) controls.Reset();
                else if (Switch(151).Contains(p) && (controls.Count > 0 || !controls.Ground))
                    controls.SetGround(!controls.Ground, controls.Percent);
                else if (Switch(285).Contains(p)) controls.Toggle(true);
                else if (Switch(348).Contains(p)) controls.Toggle(false);
                else if (controls.Count > 0 && controls.Ground && new Rect(488, 209, 268, 50).Contains(p)) drag = true;
            }
            if (!PhoenixInput.PhysicalMouseButton(0, 0)) drag = false;
            if (drag && controls.Count > 0)
            {
                int v = Mathf.Clamp(Mathf.RoundToInt((p.x - 498) / 2.48f), 0, 100);
                if (v != controls.Percent) controls.SetGround(true, v);
            }
        }

        // One transparent overlay. Input is sampled by Phoenix, independent of legacy IMGUI events.
        static readonly Color Orange = new Color(1, .42f, .065f), Ink = new Color(.046f, .055f, .07f),
            Rail = new Color(.19f, .21f, .24f), Muted = new Color(.69f, .74f, .8f), White = Color.white;
        GUIStyle style;
        void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); }
        void Label(float x, float y, string s, int size, Color color, bool bold = false)
        {
            GUI.color = White; style.normal.textColor = color; style.fontSize = size;
            style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            style.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(x, y, 868 - x, 34), s, style);
        }
        void Button(Rect r, string text, bool on, bool enabled = true)
        {
            Box(r, enabled && r.Contains(Mouse) ? White : on && enabled ? Orange : Rail);
            Label(r.x + 14, r.y + (r.height - 34) / 2, text, 17, enabled && (on || r.Contains(Mouse)) ? Ink : White, true);
        }
        void Gate(int y, string title, bool allowed, bool effective)
        {
            Label(233, y, title, 19, White);
            bool available = controls.Custom && controls.Sampled && (!allowed || effective);
            Label(552, y, !controls.Sampled ? "Reading…" : effective ? "Gate ON" : "Gate OFF", 16, Muted);
            Button(Switch(y), available ? (allowed ? "ON" : "OFF") : "GAME", allowed, available);
        }
        void OnGUI()
        {
            if (!running || !open || Screen.height < 1 || Screen.width < 1 || Event.current.type != EventType.Repaint) return;
            var matrix = GUI.matrix; var color = GUI.color; var depth = GUI.depth;
            try
            {
                style ??= new GUIStyle(GUI.skin.label) { clipping = TextClipping.Clip };
                GUI.depth = -990;
                GUI.matrix = Matrix4x4.TRS(Origin * Zoom, Quaternion.identity, new Vector3(Zoom, Zoom, 1));
                Box(new Rect(-1, -1, 882, 546), Rail); Box(new Rect(0, 0, 880, 544), Ink);
                Box(new Rect(0, 0, 880, 3), Orange);
                Label(25, 20, "FORTRESSCRAFT", 20, White, true); Label(216, 20, "PHOENIX", 20, Orange, true);
                Label(360, 20, "ULTRA GI    /    CONTROL CENTER", 16, Muted);
                Button(Exit, "×", false);
                Box(new Rect(0, 73, 880, 1), Rail);
                Box(new Rect(14, 95, 182, 48), new Color(.26f, .12f, .06f));
                Box(new Rect(14, 95, 4, 48), Orange); Label(34, 102, "Reflections", 19, Orange, true);
                Label(24, 465, "TEST   /   0.1.0", 15, Muted);
                Label(24, 491, "Num /   to close", 16, White);
                Label(233, 96, "SURFACE LIGHTING", 18, Orange, true);
                Label(233, 151, "Ground reflections", 19, White);
                Label(552, 151, "Planar probes", 16, Muted);
                Button(Switch(151), controls.Count == 0 && controls.Ground ? "N/A" : controls.Ground ? "ON" : "OFF", controls.Ground, controls.Count > 0 || !controls.Ground);
                Label(233, 216, "Floor intensity", 19, White);
                float w = 2.48f * controls.Percent;
                Box(new Rect(498, 231, 248, 6), Rail);
                Box(new Rect(498, 231, w, 6), controls.Ground && controls.Count > 0 ? Orange : Rail);
                Box(new Rect(491 + w, 223, 14, 22), White);
                Label(777, 216, controls.Percent + "%", 19, White, true);
                Gate(285, "Screen space reflections", controls.Ssr, controls.SsrEffective);
                Gate(348, "Direct specular", controls.Spec, controls.SpecEffective);
                Label(233, 405, controls.Status, 16, Muted);
                Box(new Rect(216, 449, 645, 1), Rail);
                Label(233, 476, "Session only", 16, Muted);
                Button(ResetButton, "Restore Game Defaults", true);
            }
            catch (Exception e) { Fail(e); }
            finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
        }
    }
}


