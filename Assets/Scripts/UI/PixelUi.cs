using UnityEngine;

namespace MinecraftTetris
{
    static class PixelUi
    {
        static readonly int[][] Icons = {
            new[]{32,48,60,63,60,48,32},       // play
            new[]{66,98,114,122,114,98,66},    // continue
            new[]{8,54,65,73,107,62,8},        // workshop
            new[]{0,119,73,73,73,119,8},       // rules
            new[]{8,62,99,107,99,62,8},       // settings
            new[]{8,42,73,73,65,34,28},        // quit
            new[]{15,9,9,9,57,57,0},
            new[]{0,62,127,93,119,99,0},
            new[]{127,65,65,65,127,8,62},
            new[]{24,24,0,102,102,0,0},
            new[]{0,16,32,127,32,16,0},
            new[]{8,28,62,127,54,54,54},
            new[]{30,33,64,112,65,33,30}
        };

        static int Icon(string name)
        {
            switch (name)
            {
                case "开始游戏": return 0;
                case "继续游戏": return 1;
                case "创意工坊": return 2;
                case "游戏规则": return 3;
                case "设置": return 4;
                case "退出": return 5;
                case "音乐": return 6;
                case "操作": return 7;
                case "屏幕": return 8;
                case "玩法": return 9;
                case "返回": return 10;
                case "退出到主界面": return 11;
                case "再来一局":
                case "重新开始": return 12;
                default: return -1;
            }
        }

        public static void Fill(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = old * color;
            GUI.DrawTexture(r,Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void Plate(Rect r, float cut, Color c)
        {
            Fill(new Rect(r.x,r.y+cut,r.width,r.height-2*cut),c);
            Fill(new Rect(r.x+cut,r.y,r.width-2*cut,cut),c);
            Fill(new Rect(r.x+cut,r.yMax-cut,r.width-2*cut,cut),c);
        }

        public static void Panel(Rect r, Color fill)
        {
            float s = Mathf.Max(2,Mathf.Round(UiSkin.P(3)));
            Color shadow = new Color(.02f,.05f,.16f,UiSkin.Light ? .15f : .38f);
            Plate(new Rect(r.x,r.y+2*s,r.width,r.height),s*2,shadow);
            Plate(r,s*2,UiSkin.PanelBorder);
            Plate(new Rect(r.x+1,r.y+1,r.width-2,r.height-2),s*2,fill);
            float x = r.x+4*s;
            for (int i=0;i<3;i++)
                Fill(new Rect(x+i*3*s,r.y,2*s,s),Color.Lerp(UiSkin.Accent,fill,i*.24f));
        }

        static GUIStyle caption;
        public static bool Button(Rect r, string name, int fontSize, bool primary, float hover, bool allowed=true)
        {
            bool clicked = allowed && GUI.Button(r, GUIContent.none, GUIStyle.none);
            if (Event.current.type != EventType.Repaint) return clicked;
            if (caption==null)
                caption = new GUIStyle { alignment=TextAnchor.MiddleCenter, font=UiSkin.Font, clipping=TextClipping.Clip };
            bool light = UiSkin.Light;
            bool held = allowed && GUI.enabled && r.Contains(Event.current.mousePosition) && GUIUtility.hotControl!=0;
            float s = Mathf.Max(1,Mathf.Round(r.height/16));
            r = new Rect(Mathf.Round(r.x), Mathf.Round(r.y), Mathf.Round(r.width), Mathf.Round(r.height));
            float lift = held ? s : -Mathf.Round(hover*s*.7f);
            Color ink = new Color(.055f,.105f,.19f);
            Color mint = new Color(.68f,.94f,.32f);
            Color baseColor = primary ? mint : light ? new Color(.97f,.99f,1,.97f) : new Color(.115f,.17f,.18f,.96f);
            Color accent = primary ? ink : light ? new Color(.19f,.38f,.20f) : mint;
            Color edge = primary ? new Color(.24f,.48f,.13f) :
                light ? new Color(.43f,.61f,.49f) : new Color(.30f,.43f,.38f);
            Plate(new Rect(r.x,r.y+s,r.width,r.height),s,new Color(.02f,.04f,.14f,.32f));
            Plate(r,s,Color.Lerp(edge,accent,hover*.78f));
            r.y += lift;
            r.height -= s-lift*.15f;
            float border = Mathf.Max(1,Mathf.Round(s*.35f));
            r.xMin+=border;
            r.xMax-=border;
            r.yMin+=border;
            Plate(r,s,Color.Lerp(baseColor,primary ? Color.white : accent,hover*(primary ? .26f : .13f)));
            Fill(new Rect(r.x+s,r.y,r.width-2*s,border),new Color(1,1,1,.38f));
            int icon = Icon(name);
            if (icon>=0 && r.width > fontSize*name.Length+r.height*2)
            {
                float x = Mathf.Round(r.x+r.height*.41f);
                float y = Mathf.Round(r.center.y-3.5f*s);
                for (int row=0;row<7;row++)
                {
                    int bits = Icons[icon][row];
                    for (int col=0;col<7;col++)
                    {
                        if ((bits & (64>>col))==0) continue;
                        int first=col;
                        while (col<6 && (bits & (32>>col))!=0) col++;
                        Fill(new Rect(x+first*s,y+row*s,(col-first+1)*s,s),accent);
                    }
                }
                if (name != "返回")
                {
                    float tip = r.xMax-r.height*.55f+hover*s;
                    for (int i=-2;i<=2;i++)
                        Fill(new Rect(tip-Mathf.Abs(i)*s,r.center.y+(i-.5f)*s,s,s),accent);
                }
            }
            caption.fontSize = fontSize;
            caption.normal.textColor = primary || light ? ink : Color.white;
            GUI.Label(r,name,caption);
            if (primary && !held)
            {
                float k = Mathf.Repeat(Time.unscaledTime,4.8f)/.95f;
                if (k<1)
                {
                    for (int j=0;j<6;j++)
                    {
                        float x = r.x+s+(r.width-6*s)*k+(5-j)*s*.5f;
                        Fill(new Rect(x,r.y+j*r.height/6,2*s,r.height/6),new Color(1,1,1,.22f*Mathf.Sin(k*Mathf.PI)));
                    }
                }
            }
            return clicked;
        }

        // 折线前缘沿面板扫过，动画结束后没有常驻遮罩。
        // Shared phone motion. A single transform keeps text and controls together.
        public static float Arrival(float t)
        {
            float r = 1f-Mathf.Clamp01(t);
            return 1f-r*r*r;
        }

        public static void Lift(float t)
        {
            float y = (1-Arrival(t))*Mathf.Min(Screen.height,Screen.width)*.028f;
            GUI.matrix *= Matrix4x4.Translate(new Vector3(0,y,0));
        }

        public static void Sweep(Rect r, float k, int direction)
        {
            if (MobileMode.Enabled)
            {
                if (k>=1 || Event.current.type!=EventType.Repaint) return;
                Color wash = UiSkin.PanelSolid;
                wash.a = .60f*(1-Arrival(k));
                Fill(r,wash);
                float w = r.width*Arrival(k);
                Color edge = UiSkin.Accent;
                edge.a = .75f*(1-k);
                Fill(new Rect(direction>0 ? r.x : r.xMax-w,r.y,w,Mathf.Max(2,UiSkin.P(2))),edge);
                return;
            }
            if (k>=1 || k<=0 || Event.current.type!=EventType.Repaint) return;
            float h = r.height/16;
            for (int i=0;i<16;i++)
            {
                float t = Mathf.Clamp01(k*1.32f-Mathf.Abs(i-7.5f)*.041f);
                float w = (1-t)*r.width;
                if (w<1) continue;
                float x = direction>0 ? r.xMax-w : r.x;
                Fill(new Rect(x,r.y+i*h,w,h+.5f),new Color(.08f,.17f,.15f,.74f*(1-k)));
                Fill(new Rect(direction>0 ? x : x+w-3,r.y+i*h,3,h+.5f),
                    new Color(.70f,1,.38f,.78f*(1-k)));
            }
        }
    }
}
