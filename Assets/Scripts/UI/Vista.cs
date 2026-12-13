using UnityEngine;

namespace MinecraftTetris
{
    // 只在换主题或宽高比变化时生成。天空和两层近景有独立的视差速度。
    sealed class Vista
    {
        const int H = 240;
        readonly Texture2D[] layers = new Texture2D[3];
        int width;
        bool day;
        float drift;

        public void Clear()
        {
            foreach (var t in layers)
                if (t != null) Object.Destroy(t);
        }

        static Color Rgb(int hex)
        {
            return new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
        }

        void Build(int w)
        {
            Clear();
            width = w;
            day = UiSkin.Light;
            var sky = new Color32[w * H];
            var random = new System.Random(628);
            Color zenith = Rgb(day ? 0x93d6f4 : 0x101333);
            Color horizon = Rgb(day ? 0xffedcf : 0xff9980);
            Color middle = Rgb(day ? 0xc7eff8 : 0x52559d);
            int sun = (int)(w * .79f);
            for (int y = 0; y < H; y++)
            {
                float k = Mathf.Clamp01((H-y)/164f);
                Color band = k < .64f ? Color.Lerp(zenith,middle,k/.64f)
                                     : Color.Lerp(middle,horizon,(k-.64f)/.36f);
                for (int x = 0; x < w; x++)
                {
                    float distance = Mathf.Sqrt((x-sun)*(x-sun)+(y-119)*(y-119));
                    Color c = Color.Lerp(band, Rgb(day ? 0xfffada : 0xffb567),
                        .56f*Mathf.Exp(-distance/38f));
                    if (distance < 17 && (y > 116 || y%4 != 0))
                        c = Rgb(day ? 0xfffef0 : 0xffedaf);
                    if (!day && y > 136 && random.Next(390) == 0)
                        c = Color.Lerp(c, Color.white, .54f);
                    sky[y*w+x] = c;
                }
            }
            // 长短不一的薄云，底部带一线逆光。
            for (int i = 0; i < w/13; i++)
            {
                int x0 = random.Next(w), y0 = random.Next(95,177);
                int length = random.Next(9,52);
                for (int x=x0; x<Mathf.Min(w,x0+length); x++)
                {
                    int depth = x-x0>length/3 && x-x0<length*.78f ? 3 : 1;
                    for (int j=0; j<depth; j++)
                    {
                        int p = (y0+j)*w+x;
                        sky[p] = Color.Lerp(sky[p],Rgb(day ? 0xffffff : 0xffc4bd),j==0 ? .32f : .17f);
                    }
                }
            }
            for (int layer=0; layer<3; layer++)
            {
                var pixels = layer==0 ? sky : new Color32[w*H];
                Color cliff = Rgb(day ? new[]{0x8eb3cd,0x4a8fa3,0x205469}[layer]
                                      : new[]{0x55548a,0x293667,0x121934}[layer]);
                Color lip = Rgb(day ? new[]{0xfff5da,0x92d5be,0x52aea0}[layer]
                                    : new[]{0xcc8ab1,0x7670b8,0x386988}[layer]);
                int step = 4+layer*2;
                for (int x0=0; x0<w; x0+=step)
                {
                    float edge = Mathf.Abs(2f*x0/w-1);
                    float ridge = 60-26*layer+edge*edge*65
                        + 17*Mathf.Sin(x0*.047f+layer*3)+8*Mathf.Sin(x0*.109f+layer);
                    int top = Mathf.Clamp(Mathf.RoundToInt(ridge/step)*step, 0, 148);
                    float shade = (float)random.NextDouble()*.14f;
                    for (int x=x0; x<Mathf.Min(w,x0+step); x++)
                        for (int y=0; y<top; y++)
                        {
                            int d = top-y;
                            pixels[y*w+x] = d<=2 ? lip : Color.Lerp(cliff,lip,
                                shade+Mathf.Max(0,.21f-d*.012f)+(d%step==0 ? .04f : 0));
                        }
                    if (layer==0 || top<12 || random.Next(3)!=0) continue;
                    int h = random.Next(9,18+7*layer);
                    for (int j=0; j<h; j++)
                    {
                        int half = j<3 ? 0 : Mathf.Max(0,(h-j)/4-(j%6)/2);
                        for (int dx=-half; dx<=half; dx++)
                        {
                            int x = x0+step/2+dx;
                            if (x>=0 && x<w)
                                pixels[(top+j)*w+x] = Color.Lerp(cliff,lip,dx<0 ? .16f : .04f);
                        }
                    }
                }
                var tex = new Texture2D(w,H,TextureFormat.RGBA32,false);
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.SetPixels32(pixels);
                tex.Apply(false,true);
                layers[layer] = tex;
            }
        }

        public void Draw()
        {
            if (Event.current.type != EventType.Repaint) return;
            int w = Mathf.Clamp(Mathf.RoundToInt(Screen.width*(float)H/Screen.height/8)*8,96,1024)+16;
            if (layers[0]==null || day!=UiSkin.Light || width!=w) Build(w);
            float aim = MobileMode.Enabled ? 0 : Mathf.Clamp(Event.current.mousePosition.x/Screen.width*2-1,-1,1);
            drift = Mathf.Lerp(drift,aim,1-Mathf.Exp(-5*Time.unscaledDeltaTime));
            float unit = Screen.width/(float)(w-16);
            for (int i=0; i<3; i++)
            {
                float dx = (drift*2.6f+Mathf.Sin(Time.unscaledTime*.31f)*.8f)*i;
                GUI.DrawTexture(new Rect(Mathf.Round((-8-dx)*unit),0,w*unit,Screen.height),layers[i]);
            }
        }
    }
}
