// 素材入口：先找 Resources/Art/<bucket>/<key>，找不到就回傳程式生成的幾何佔位圖。
// 換美術 = 把 PNG 丟進 Resources/Art/ 對的資料夾，不用改任何程式碼（見 Assets/Design/素材清單.md）。
using System.Collections.Generic;
using UnityEngine;

namespace Profiteer
{
    public static class ArtCatalog
    {
        private static readonly Dictionary<string, Texture2D> _loaded = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Texture2D> _shapes = new Dictionary<string, Texture2D>();
        private static readonly HashSet<string> _missing = new HashSet<string>();

        public static Texture2D White { get; private set; }

        public static void Init()
        {
            if (White == null) White = MakeSolid(Color.white);
        }

        /// <summary>讀 Resources/Art/{bucket}/{key}（Sprite 或 Texture 都吃）。沒有就 null。</summary>
        public static Texture2D TryLoad(string bucket, string key)
        {
            Init();
            string path = "Art/" + bucket + "/" + key;
            if (_loaded.ContainsKey(path)) return _loaded[path];
            if (_missing.Contains(path)) return null;

            var sprite = Resources.Load<Sprite>(path);
            Texture2D tex = null;
            if (sprite != null) tex = sprite.texture;
            if (tex == null)
            {
                tex = Resources.Load<Texture2D>(path);
            }
            if (tex == null)
            {
                _missing.Add(path);
                Debug.Log("[Art] 使用替代美術：" + bucket + "/" + key);
                return null;
            }
            _loaded[path] = tex;
            return tex;
        }

        /// <summary>有真美術就用真美術，否則用幾何佔位圖。</summary>
        public static Texture2D For(string bucket, string key, string shape)
        {
            var t = TryLoad(bucket, key);
            if (t != null) return t;
            return Shape(shape);
        }

        // ====================================================================
        //  程序生成的幾何佔位圖（全部是白色，靠 GUI.color 上色）
        // ====================================================================
        public static Texture2D Shape(string name)
        {
            Init();
            if (name == null) name = "square";
            Texture2D t;
            if (_shapes.TryGetValue(name, out t)) return t;
            switch (name)
            {
                case "circle": t = MakeCircle(64); break;
                case "roundrect": t = MakeRounded(64, 64, 14); break;
                case "castle": t = MakeCastle(160, 160); break;
                case "outpost": t = MakeOutpost(96, 96); break;
                case "soldier": t = MakeSoldier(48, 64); break;
                case "flag_tri": t = MakeFlag(48, 32, true); break;
                case "flag_square": t = MakeFlag(48, 32, false); break;
                case "burst": t = MakeBurst(96); break;
                case "ring": t = MakeRing(64); break;
                case "diamond": t = MakeDiamond(64); break;
                default: t = MakeRounded(64, 64, 8); break;
            }
            _shapes[name] = t;
            return t;
        }

        public static Texture2D MakeSolid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, c);
            t.Apply();
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Repeat;
            return t;
        }

        private static Texture2D New(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(1, 1, 1, 0);
            t.SetPixels(px);
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            return t;
        }

        private static void Done(Texture2D t) { t.Apply(); }

        private static Texture2D MakeCircle(int d)
        {
            var t = New(d, d);
            float r = d * 0.5f - 1;
            var c = new Vector2(d * 0.5f, d * 0.5f);
            for (int y = 0; y < d; y++)
                for (int x = 0; x < d; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                    float a = Mathf.Clamp01(r - dist);
                    if (a > 0) t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            Done(t);
            return t;
        }

        private static Texture2D MakeRing(int d)
        {
            var t = New(d, d);
            float rOut = d * 0.5f - 1, rIn = rOut * 0.68f;
            var c = new Vector2(d * 0.5f, d * 0.5f);
            for (int y = 0; y < d; y++)
                for (int x = 0; x < d; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                    if (dist <= rOut && dist >= rIn) t.SetPixel(x, y, Color.white);
                    else if (dist < rIn + 1.5f && dist > rIn - 1.5f) t.SetPixel(x, y, new Color(1, 1, 1, 0.5f));
                }
            Done(t);
            return t;
        }

        private static Texture2D MakeRounded(int w, int h, int radius)
        {
            var t = New(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Min(x, w - 1 - x);
                    float dy = Mathf.Min(y, h - 1 - y);
                    float a = 1f;
                    if (dx < radius && dy < radius)
                    {
                        float d = Vector2.Distance(new Vector2(dx, dy), new Vector2(radius, radius));
                        a = Mathf.Clamp01(radius - d + 0.5f);
                    }
                    if (a > 0) t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            Done(t);
            return t;
        }

        private static Texture2D MakeDiamond(int d)
        {
            var t = New(d, d);
            var c = new Vector2(d * 0.5f, d * 0.5f);
            for (int y = 0; y < d; y++)
                for (int x = 0; x < d; x++)
                {
                    float m = Mathf.Abs(x + 0.5f - c.x) + Mathf.Abs(y + 0.5f - c.y);
                    if (m < d * 0.46f) t.SetPixel(x, y, Color.white);
                }
            Done(t);
            return t;
        }

        private static Texture2D MakeBurst(int d)
        {
            var t = New(d, d);
            var c = new Vector2(d * 0.5f, d * 0.5f);
            for (int y = 0; y < d; y++)
                for (int x = 0; x < d; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float ang = Mathf.Atan2(p.y - c.y, p.x - c.x);
                    float dist = Vector2.Distance(p, c);
                    float spikes = 0.52f + 0.22f * Mathf.Abs(Mathf.Sin(ang * 4.5f));
                    float a = Mathf.Clamp01(d * spikes - dist);
                    if (a > 0) t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            Done(t);
            return t;
        }

        private static Texture2D MakeCastle(int w, int h)
        {
            var t = New(w, h);
            System.Action<int, int, int, int> rect = (x0, y0, rw, rh) =>
            {
                for (int y = y0; y < Mathf.Min(h, y0 + rh); y++)
                    for (int x = x0; x < Mathf.Min(w, x0 + rw); x++)
                        if (x >= 0 && y >= 0) t.SetPixel(x, y, Color.white);
            };
            // 城牆主體
            rect(10, 10, w - 20, (int)(h * 0.52f));
            // 左右塔
            rect(4, 10, 26, (int)(h * 0.78f));
            rect(w - 30, 10, 26, (int)(h * 0.78f));
            // 中央高塔
            rect((int)(w * 0.38f), 10, (int)(w * 0.24f), (int)(h * 0.88f));
            // 城齒
            for (int i = 0; i < 6; i++) rect(14 + i * 22, (int)(h * 0.62f), 12, 12);
            // 大門（挖空）
            for (int y = 10; y < (int)(h * 0.34f); y++)
                for (int x = (int)(w * 0.42f); x < (int)(w * 0.58f); x++)
                    t.SetPixel(x, y, new Color(1, 1, 1, 0));
            Done(t);
            return t;
        }

        private static Texture2D MakeOutpost(int w, int h)
        {
            var t = New(w, h);
            System.Action<int, int, int, int> rect = (x0, y0, rw, rh) =>
            {
                for (int y = y0; y < Mathf.Min(h, y0 + rh); y++)
                    for (int x = x0; x < Mathf.Min(w, x0 + rw); x++)
                        if (x >= 0 && y >= 0) t.SetPixel(x, y, Color.white);
            };
            // 圍欄
            rect(8, 8, w - 16, 10);
            for (int i = 0; i < 5; i++) rect(10 + i * 17, 8, 6, 26);
            // 瞭望台
            rect((int)(w * 0.36f), 8, (int)(w * 0.28f), (int)(h * 0.62f));
            rect((int)(w * 0.30f), (int)(h * 0.6f), (int)(w * 0.4f), 10);
            Done(t);
            return t;
        }

        private static Texture2D MakeSoldier(int w, int h)
        {
            var t = New(w, h);
            System.Action<int, int, int, int> rect = (x0, y0, rw, rh) =>
            {
                for (int y = y0; y < Mathf.Min(h, y0 + rh); y++)
                    for (int x = x0; x < Mathf.Min(w, x0 + rw); x++)
                        if (x >= 0 && y >= 0) t.SetPixel(x, y, Color.white);
            };
            int cx = w / 2;
            rect(cx - 6, (int)(h * 0.52f), 12, 6);            // 肩
            rect(cx - 5, (int)(h * 0.3f), 10, (int)(h * 0.24f)); // 身體
            rect(cx - 7, (int)(h * 0.72f), 14, 14);            // 頭盔
            rect(cx - 9, 2, 7, (int)(h * 0.28f));              // 左腿
            rect(cx + 2, 2, 7, (int)(h * 0.28f));              // 右腿
            rect(cx + 6, (int)(h * 0.42f), 5, (int)(h * 0.42f)); // 武器
            Done(t);
            return t;
        }

        private static Texture2D MakeFlag(int w, int h, bool triangle)
        {
            var t = New(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool pole = x < 4;
                    bool cloth;
                    if (triangle)
                        cloth = x >= 4 && x < w - 2 && y > 3 && y < h - 3 &&
                                (x - 4) < (w - 6) * (1f - Mathf.Abs(y - h * 0.5f) / (h * 0.5f));
                    else
                        cloth = x >= 4 && x < w - 4 && y > 4 && y < h - 4;
                    if (pole || cloth) t.SetPixel(x, y, Color.white);
                }
            Done(t);
            return t;
        }
    }
}
