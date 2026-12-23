using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Astra.ControlCenter
{
    // Retained Toolkit surface. PhoenixInput is the sole pointer source; no duplicate legacy events.
    internal sealed class Surface : IDisposable
    {
        static readonly Color Ink = new Color(.045f, .054f, .067f, .985f), Card = new Color(.082f, .096f, .115f),
            Line = new Color(.19f, .215f, .25f), Orange = new Color(1, .43f, .07f), Glow = new Color(.30f, .145f, .065f),
            White = new Color(.96f, .97f, 1), Muted = new Color(.69f, .73f, .79f);
        static readonly Color Red = new Color(1, .33f, .29f); // 0.3.17: refused settings code
        readonly ISection[] sections;
        readonly SettingsShare share; // 0.3.17: own category, opened from the footer because both tab rows are full
        bool sharing;
        ISection Current => sharing ? share : sections[selected];
        readonly List<Label> tabs = new List<Label>();
        readonly List<Row> rows = new List<Row>();
        PanelSettings panel;
        GameObject host;
        UIDocument document;
        const int Width = 732, BodyWidth = Width - 32, RowHeight = 65, VisibleRows = 6;
        const int RowGap = 4, ExpandedRowHeight = 69;
        const int FixedHeight = 4 + 60 + 50 + 40 + 62;
        VisualElement root, window, header, viewport, content, rail, thumb;
        Label status, reset, exit, more, shareTab;
        readonly Action defaults;
        readonly Func<string> timing;
        bool graphics;
        int split=>sections.Length-6;
        bool chosen;
        int selected, first, lastCount = -1;
        Row drag;
        bool moving, scrolling;
        Vector2 grab;
        float thumbGrab;
        // Relative travel persists across menu opens, without adding a graphics preference.
        static Vector2? placement;
        readonly List<Row> available = new List<Row>();
        internal Surface(ISection[] modules,SettingsShare share,Func<string> timing,Action defaults) { this.share=share; this.timing=timing; sections = modules; this.defaults=defaults; }
        internal bool Alive => host && document && document.isActiveAndEnabled &&
            document.rootVisualElement == root && root?.panel != null;
        internal bool Open()
        {
            PanelSettings source = null;
            float top = 0;
            foreach (var doc in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                var settings = doc.panelSettings;
                if (!doc.isActiveAndEnabled || !settings || settings.targetTexture || settings.targetDisplay != 0) continue;
                top = Mathf.Max(top, settings.sortingOrder);
                if (settings.themeStyleSheet && (!source || settings.sortingOrder > source.sortingOrder)) source = settings;
            }
            if (!source) return false;
            panel = Object.Instantiate(source);
            panel.sortingOrder = top + 1; panel.clearColor = false; panel.clearDepthStencil = false;
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.scale = Zoom();
            host = new GameObject("Phoenix Ultra GI • Control Center") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            document = host.AddComponent<UIDocument>(); document.panelSettings = panel; host.SetActive(true);
            root = document.rootVisualElement;
            if (root == null) { Dispose(); return false; }
            root.style.flexGrow = 1;
            root.pickingMode = PickingMode.Position;
            window = Box(root, Width, FixedHeight, Ink, 14);
            window.style.position = Position.Absolute;
            window.style.overflow = Overflow.Hidden;
            Box(window, Width, 4, Orange);
            header = Strip(window, Width, 60);
            header.style.paddingLeft = 18; header.style.paddingRight = 14;
            var grip = Box(header, 30, 18, Ink);
            for (int i = 0; i < 3; i++) Box(grip, 16, 2, Muted).style.marginBottom = 4;
            Text(header, "PHOENIX", 118, 23, Orange, true);
            Text(header, "ULTRA GI", 132, 23, White, true);
            Text(header, "CONTROL CENTER", 236, 18, Muted, true);
            Spacer(header);
            exit = Chip(header, "×", 44);
            var nav = Strip(window, Width, 50);
            nav.style.paddingLeft = 16;
            foreach (var module in sections)
            {
                var tab = Chip(nav, module.Title, module.Title=="Surface Lighting"?164:128);
                tab.style.marginRight = 4;
                if(tabs.Count>=split || split>5){tab.style.width=112;tab.style.fontSize=14;tab.style.whiteSpace=WhiteSpace.Normal;}
                tabs.Add(tab);
            }
            viewport = Strip(window, Width, 0);
            viewport.style.paddingLeft = 16;
            viewport.style.overflow = Overflow.Hidden;
            content = Box(viewport, BodyWidth, 0, Ink);
            rail = Box(viewport, 10, 0, Line, 5);
            rail.style.marginLeft = 6;
            thumb = Box(rail, 10, 0, Orange, 5);
            thumb.style.position = Position.Absolute;
            status = Text(window, "", BodyWidth, 18, Muted);
            status.style.marginLeft = 16;
            var footer = Strip(window, Width, 62);
            footer.style.paddingLeft = 18; footer.style.paddingRight = 16;
            more=Chip(footer,"Graphics  >",186);
            more.style.marginRight=8;
            shareTab=Chip(footer,"Share Settings",160);
            Show(shareTab,share!=null);
            Text(footer,"   NUM /",96,18,Muted,true);
            Spacer(footer);
            reset = Chip(footer, "Restore Game Defaults", 230);
            Select(0);
            return true;
        }

        void PositionWindow(Vector2 point, bool down, bool held, int bodyHeight)
        {
            float height = FixedHeight + bodyHeight;
            var travel = new Vector2(Mathf.Max(0, Screen.width / panel.scale - Width),
                                     Mathf.Max(0, Screen.height / panel.scale - height));
            if (down && header.worldBound.Contains(point))
            {
                moving = true;
                grab = point - window.worldBound.position;
            }
            if (!held) moving = false;
            if (moving)
            {
                var to = point - grab;
                placement = new Vector2(Mathf.Clamp01(to.x / Mathf.Max(1, travel.x)),
                                        Mathf.Clamp01(to.y / Mathf.Max(1, travel.y)));
            }
            var pos = placement.HasValue ? Vector2.Scale(placement.Value, travel)
                : new Vector2(Mathf.Max(0, travel.x - 24), travel.y * .5f);
            window.style.left = pos.x;
            window.style.top = pos.y;
            window.style.height = height;
        }

        void Scroll(Vector2 point, bool down, bool held, int visible, int height)
        {
            int extra = available.Count - visible;
            viewport.style.height = content.style.height = rail.style.height = height;
            Show(rail, extra > 0);
            if (extra <= 0) { scrolling = false; first = 0; return; }
            float size = Mathf.Max(24, height * (float)visible / available.Count);
            if (down && rail.worldBound.Contains(point))
            {
                scrolling = true;
                thumbGrab = thumb.worldBound.Contains(point) ? point.y - thumb.worldBound.yMin : size / 2;
            }
            if (!held) scrolling = false;
            if (scrolling)
            {
                float offset = point.y - rail.worldBound.yMin - thumbGrab;
                first = Mathf.RoundToInt(extra * Mathf.Clamp01(offset / (height - size)));
            }
            else if (!held && viewport.worldBound.Contains(point))
            {
                float wheel = PhoenixInput.MouseScrollDelta.y;
                if (wheel != 0) first += wheel > 0 ? -1 : 1;
            }
            first = Mathf.Clamp(first, 0, extra);
            thumb.style.height = size;
            thumb.style.top = first * (height - size) / extra;
        }

        // Scale Toolkit text, geometry and pointer coordinates together.
        static float Zoom() => Mathf.Max(.1f, .5f * Mathf.Min(Screen.width / 1500f, Screen.height / 920f));
        static VisualElement Box(VisualElement parent, int w, int h, Color color, int radius = 0)
        {
            var v = new VisualElement(); parent.Add(v);
            v.style.width = w; v.style.height = h; v.style.flexShrink = 0; v.style.backgroundColor = color;
            Round(v, radius); return v;
        }
        static void Round(VisualElement v, int r)
        {
            v.style.borderBottomLeftRadius = v.style.borderBottomRightRadius = v.style.borderTopLeftRadius = v.style.borderTopRightRadius = r;
        }
        static VisualElement Strip(VisualElement parent, int w, int h)
        {
            var v = Box(parent, w, h, Ink);
            v.style.flexDirection = FlexDirection.Row; v.style.alignItems = Align.Center; return v;
        }
        static void Spacer(VisualElement p) { var v = new VisualElement(); v.style.flexGrow = 1; p.Add(v); }
        static Label Text(VisualElement p, string text, int width, int size, Color color, bool bold = false)
        {
            var v = new Label(text); p.Add(v); v.style.width = width; v.style.height = 40; v.style.flexShrink = 0;
            v.style.fontSize = size * .85f; v.style.color = color; v.style.unityTextAlign = TextAnchor.MiddleLeft;
            v.style.marginTop = v.style.marginBottom = v.style.marginLeft = v.style.marginRight = 0;
            v.style.whiteSpace = WhiteSpace.NoWrap; v.style.overflow = Overflow.Hidden;
            if (bold) v.style.unityFontStyleAndWeight = FontStyle.Bold;
            return v;
        }
        static Label Chip(VisualElement p, string text, int width)
        {
            var v = Text(p, text, width, 20, White, true); v.style.backgroundColor = Line;
            v.style.unityTextAlign = TextAnchor.MiddleCenter; Round(v, 8); return v;
        }
        static void Paint(Label chip, Vector2 point, bool active = false)
        {
            bool hover = chip.worldBound.Contains(point);
            chip.style.backgroundColor = hover ? Orange : active ? Glow : Card;
            chip.style.color = hover ? Ink : active ? Orange : White;
        }
        sealed class Row
        {
            int previous = int.MinValue;
            internal readonly Parameter Parameter;
            internal readonly VisualElement LineBox, Track, Fill, Thumb, Marker, Undo;
            const int Span=306;
            internal bool Hint(Vector2 point)=>Undo!=null && LineBox.worldBound.Contains(point);
            internal static void Arrow(MeshGenerationContext context)
            {
                var pen=context.painter2D;
                pen.strokeColor=White;pen.lineWidth=2.5f;pen.BeginPath();
                pen.MoveTo(new Vector2(12,16));pen.LineTo(new Vector2(28,16));
                pen.BezierCurveTo(new Vector2(41,16),new Vector2(41,32),new Vector2(28,32));
                pen.LineTo(new Vector2(18,32));pen.Stroke();
                pen.BeginPath();pen.MoveTo(new Vector2(20,8));pen.LineTo(new Vector2(12,16));
                pen.LineTo(new Vector2(20,24));pen.Stroke();
            }
            internal readonly Label Applied, Value, Caption;
            internal Row(VisualElement parent, Parameter p)
            {
                Parameter = p; LineBox = Strip(parent, BodyWidth, RowHeight - RowGap);
                LineBox.style.marginTop = LineBox.style.marginBottom = RowGap / 2;
                LineBox.style.backgroundColor = Card; Round(LineBox, 8);
                LineBox.style.paddingLeft = 14;
                if(p.Name=="Spotlight highlight softness")
                {
                    Caption=Text(LineBox,"Spotlight highlight\nsoftness",220,19,White,true);
                    Caption.style.height=58;
                    Caption.style.whiteSpace=WhiteSpace.Normal;
                }
                else if(p.Heading)
                {
                    LineBox.style.backgroundColor=Color.clear;LineBox.style.alignItems=Align.FlexEnd;
                    Caption=Text(LineBox,p.Name,600,20,Muted);
                }
                else if(p.Button!=null)Caption=Text(LineBox,p.Name,340,22,White,true);
                else if(p.Wide)Caption=Text(LineBox,p.Name,290,20,White);
                else Caption=Text(LineBox, p.Name, p.IsSwitch || p.Cycle ? 346 : 220, 22, White, true);
                bool arrow=p.IsSwitch && p.ResetOne!=null && (p.Tooltip!=null || p.Name.StartsWith("GI ",StringComparison.Ordinal));
                Applied = Text(LineBox, "", p.Wide?360:p.Diagnostic?320:p.Cycle?136:arrow?140:180, 18, Muted);
                if(p.Diagnostic)return;
                if (p.IsSwitch || p.Cycle)
                {
                    Spacer(LineBox);
                    Value = Chip(LineBox, p.Button ?? "", p.Cycle?142:p.Button!=null?118:102);
                    Value.style.marginRight = 14;
                    if(arrow || p.ResetOne!=null && p.Name.StartsWith("GI ",StringComparison.Ordinal)){
                        Undo=Box(LineBox,46,42,Ink,7);
                        Undo.generateVisualContent+=Arrow;
                    }
                }
                else
                {
                    Applied.style.display = DisplayStyle.None;
                    Track = Box(LineBox, Span, 56, Card);
                    Track.style.justifyContent = Justify.Center;
                    var rail = Box(Track, Span, 7, Line, 4);
                    Fill = Box(rail, Span, 7, Orange, 4);
                    Thumb = Box(Track, 18, 18, White, 9);
                    Thumb.style.position = Position.Absolute; Thumb.style.top = 19;
                    if(p.Native!=null)
                    {
                        Marker=Box(Track,12,10,Color.clear);
                        Marker.style.position=Position.Absolute;Marker.style.top=6;
                        Marker.style.alignItems=Align.Center;
                        for(int n=5;n>0;n--)Box(Marker,2*n,2,White);
                    }
                    Spacer(LineBox);
                    Value = Text(LineBox, "", 94, 22, White, true);
                    Value.style.unityTextAlign = TextAnchor.MiddleCenter;
                    if(p.ResetOne!=null)
                    {
                        Undo=Box(LineBox,46,42,Ink,7);
                        Undo.generateVisualContent+=Arrow;
                    }
                }
            }
            internal void Refresh(Reading r, Vector2 point)
            {
                LineBox.style.opacity = Parameter.Diagnostic || r.Enabled ? 1 : .48f;
                if (Applied.text != r.Applied) Applied.text = r.Applied;
                if(Parameter.Diagnostic)return;
                if(Parameter.ResetEffect!=null)
                    Caption.style.color=Caption.worldBound.Contains(point) || r.Applied=="Override"?Orange:White;
                if(Parameter.Swatch!=null)
                {
                    int rgb=Parameter.Swatch();
                    Fill.style.backgroundColor=new Color(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f);
                    Track.style.borderBottomWidth=5;
                    Track.style.borderBottomColor=Fill.style.backgroundColor;
                }
                if(Parameter.Cycle)
                {
                    Value.text=Parameter.Format(r.Value)+" >"; Paint(Value,point,true);return;
                }
                if(Parameter.Button!=null){Paint(Value,r.Enabled?point:new Vector2(-1,-1),r.Enabled);return;}
                if (Parameter.IsSwitch)
                {
                    Value.text = r.Value == 1 ? "ON" : "OFF";
                    Paint(Value, point, r.Value == 1);
                }
                else
                {
                    float t = Mathf.InverseLerp(Parameter.Min, Parameter.Max, r.Value);
                    if (previous != r.Value) Value.text = Parameter.Format!=null?Parameter.Format(r.Value):r.Value + Parameter.Unit;
                    previous = r.Value;
                    Fill.style.width = Length.Percent(100 * t); Thumb.style.left = (Span-18) * t;
                    if(Marker!=null)
                    {
                        int native=Parameter.Native();
                        Marker.style.left=3+(Span-18)*Mathf.InverseLerp(Parameter.Min,Parameter.Max,native);
                        bool changed=r.Value!=native || r.Applied=="Override";
                        Value.style.color=changed?Orange:White;
                        Caption.style.color=changed || (Parameter.ResetEffect!=null && Caption.worldBound.Contains(point))?Orange:White;
                        Undo.style.backgroundColor=Undo.worldBound.Contains(point)?Glow:Ink;
                    }
                }
            }
        }
        void Select(int index)
        {
            drag = null; first = 0; lastCount = -1; selected = index; content.Clear(); rows.Clear();
            scrolling = false;
            foreach (var p in Current.Parameters) rows.Add(new Row(content, p));
        }
        static void Show(VisualElement v, bool on) => v.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        internal bool Update(Vector2 pixel, bool down, bool held)
        {
            float zoom = Zoom();
            if (!Mathf.Approximately(panel.scale, zoom)) panel.scale = zoom;
            var point = RuntimePanelUtils.ScreenToPanel(root.panel, pixel);
            Paint(exit, point); Paint(reset, point, true);
            if (down && exit.worldBound.Contains(point)) return false;
            bool hasGraphics=false;
            for(int j=split;j<sections.Length;j++)
                foreach(var item in sections[j].Parameters)if(item.Read().Supported){hasGraphics=true;break;}
            Show(more,hasGraphics);
            Paint(more,point);
            if(!hasGraphics)graphics=false;
            if(hasGraphics && down && more.worldBound.Contains(point))
            {
                if(!sharing)graphics=!graphics;
                chosen=false;down=false;drag=null;
                if(sharing){sharing=false;Select(selected);chosen=true;}
            }
            if(share!=null)
            {
                Paint(shareTab,point,sharing);
                if(down && !sharing && shareTab.worldBound.Contains(point)){sharing=true;down=false;Select(selected);}
            }
            more.text=sharing?"<  Back":graphics?"<  Lighting & probes":"Graphics  >";
            int fallback=-1;
            bool selectedVisible=false;
            for(int i=0;i<tabs.Count;i++)
            {
                if((i>=split)!=graphics){Show(tabs[i],false);continue;}
                bool visibleTab=false;
                foreach(var parameter in sections[i].Parameters)
                    if(parameter.Read().Supported){visibleTab=true;break;}
                Show(tabs[i],visibleTab);
                if(!visibleTab)continue;
                if(fallback<0)fallback=i;
                if(i==selected)selectedVisible=true;
            }
            if(!sharing && fallback>=0 && (!selectedVisible || (!chosen && fallback<selected)))Select(fallback);
            for (int i = 0; i < tabs.Count; i++)
            {
                if(tabs[i].style.display.value==DisplayStyle.None)continue;
                Paint(tabs[i], point, i == selected && !sharing);
                if (down && (i != selected || sharing) && tabs[i].worldBound.Contains(point)) { sharing=false; chosen=true; Select(i); down = false; }
            }
            var module = Current;
            if (down && reset.worldBound.Contains(point)) { drag = null; defaults(); if(!sharing && !(module is Reflections.Page) && selected<split)module.RestoreDefaults(); down = false; }
            available.Clear();
            foreach (var row in rows)
            {
                if (row.Parameter.Read().Supported) available.Add(row);
                else Show(row.LineBox, false);
            }
            // Reserve space for all existing settings without moving the panel as targets appear.
            bool expanded = sections[0] is Reflections.Page page && page.Owner.HasSsrRow;
            int visible = expanded ? VisibleRows + 1 : VisibleRows;
            int pitch = expanded ? ExpandedRowHeight : RowHeight;
            int bodyHeight = visible * pitch;
            bool changed = lastCount != available.Count;
            lastCount = available.Count;
            PositionWindow(point, down, held, bodyHeight);
            Scroll(point, down && !moving && !changed, held, visible, bodyHeight);
            if (!held || !available.Contains(drag)) drag = null;
            Parameter hint=null;
            for (int i = 0; i < available.Count; i++)
            {
                var row = available[i];
                bool shown = i >= first && i < first + visible;
                Show(row.LineBox, shown);
                if (!shown) continue;
                row.LineBox.style.height = pitch - RowGap;
                row.LineBox.style.width = available.Count > visible ? BodyWidth - 16 : BodyWidth;
                var p = row.Parameter; var state = p.Read();
                int prior=state.Value;
                if(row.Hint(point))hint=p;
                if(down && !moving && !scrolling && !changed && row.Undo!=null && row.Undo.worldBound.Contains(point))
                {
                    drag=null;down=false;p.ResetOne();
                }
                if (down && !moving && !scrolling && !changed && state.Enabled)
                {
                    if(p.ResetEffect!=null && row.Caption.worldBound.Contains(point))p.ResetOne();
                    else if(p.Cycle){if(row.Value.worldBound.Contains(point))p.Set(state.Value>=p.Max?p.Min:state.Value+1);}
                    else if (p.IsSwitch && row.Value.worldBound.Contains(point)) p.Set(1 - state.Value);
                    else if (!p.IsSwitch && row.Track.worldBound.Contains(point)) drag = row;
                }
                if (row == drag && state.Enabled)
                {
                    var rect = row.Track.worldBound;
                    float t = Mathf.InverseLerp(rect.xMin, rect.xMax, point.x);
                    p.Set(Mathf.RoundToInt(Mathf.Lerp(p.Min, p.Max, t)));
                }
                var actual=p.Read();
                row.Refresh(actual, point);
                if(!sharing && selected<split && actual.Value!=prior)
                    Astra.ReflectionTest.Controls.Log($"{module.Title}/{p.Name} previousUI={prior} requestedUI={actual.Value} target=player session frame={Time.frameCount} {timing()}");
            }
            string current = module.Status;
            if(hint!=null)current=hint.Name+(module is PhoenixUltraGI.NativeObserver || module.Title=="Eye Adaptation" || hint.Name.StartsWith("GI ",StringComparison.Ordinal)?"    /    Default: ":"    /    Game: ")+(hint.NativeLabel?.Invoke()??hint.Display(hint.Native()))+(hint.Tooltip==null?"":"    /    "+hint.Tooltip())+"    /    Reset one";
            if (status.text != current) status.text = current;
            // Share messages use both lines of the status area, which is always visible.
            status.style.whiteSpace = sharing ? WhiteSpace.Normal : WhiteSpace.NoWrap;
            status.style.color = sharing && share.Warning ? Red : Muted;
            return true;
        }
        public void Dispose()
        {
            if (host) { host.SetActive(false); Object.Destroy(host); }
            if (panel) Object.Destroy(panel);
            host = null; document = null; root = null; panel = null; drag = null;
            tabs.Clear(); rows.Clear(); available.Clear();
        }
    }
}

