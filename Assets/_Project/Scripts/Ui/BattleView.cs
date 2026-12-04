// 戰場視覺：全部用幾何佔位圖 / 真美術檔即時畫，不建立任何場景物件。
using System.Collections.Generic;
using Profiteer.Net;
using Profiteer.Sim;
using UnityEngine;

namespace Profiteer
{
    public static class BattleView
    {
        public static void Draw(Rect area, SimSnapshotDto pub, List<FxEvent> fx, float now)
        {
            if (pub == null) { Ui.Rect(area, new Color(0.05f, 0.06f, 0.09f)); return; }

            // 天空與地面
            var sky = ArtCatalog.TryLoad("Battle", "sky_bg");
            if (sky != null) Ui.Tex(area, sky, Color.white);
            else
            {
                Ui.Rect(area, new Color(0.10f, 0.13f, 0.20f));
                Ui.Rect(new Rect(area.x, area.y, area.width, area.height * 0.35f),
                    new Color(0.13f, 0.17f, 0.26f));
            }

            float groundY = area.y + area.height * 0.62f;
            var ground = ArtCatalog.TryLoad("Battle", "ground_strip");
            var groundRect = new Rect(area.x, groundY, area.width, area.height - (groundY - area.y));
            if (ground != null) Ui.Tex(groundRect, ground, Color.white);
            else Ui.Rect(groundRect, new Color(0.22f, 0.24f, 0.18f));

            float zToX(float z) { return area.x + area.width * Mathf.Clamp01(z / 100f); }
            float unitH = Mathf.Clamp(area.height * 0.30f, 40f, 150f);

            // 據點
            float[] ops = { 25f, 50f, 75f };
            int[] owners = { pub.op0, pub.op1, pub.op2 };
            for (int i = 0; i < 3; i++)
            {
                float x = zToX(ops[i]);
                Color c = owners[i] == 0 ? new Color(0.65f, 0.65f, 0.6f)
                        : (owners[i] == 1 ? Ui.Red : Ui.Blue);
                c.a = 0.85f;
                float w = unitH * 0.62f;
                var tex = ArtCatalog.For("Battle", "outpost", "outpost");
                Ui.Tex(new Rect(x - w * 0.5f, groundY - w * 0.9f, w, w), tex, c);
                if (owners[i] != 0)
                {
                    var flag = ArtCatalog.Shape(owners[i] == 1 ? "flag_tri" : "flag_square");
                    Ui.Tex(new Rect(x - 12, groundY - w * 1.25f, 24, 18), flag, c);
                }
            }

            // 主城
            float castleW = Mathf.Clamp(area.width * 0.16f, 90f, 260f);
            float shakeR = SiegeShake(pub, 0, now);
            float shakeB = SiegeShake(pub, 1, now);
            var castleTex = ArtCatalog.For("Battle", "castle", "castle");
            Ui.Tex(new Rect(area.x + 8 + shakeR, groundY - castleW * 0.85f, castleW, castleW), castleTex, Ui.Red);
            Ui.Tex(new Rect(area.xMax - castleW - 8 + shakeB, groundY - castleW * 0.85f, castleW, castleW), castleTex, Ui.Blue);

            // 戰線
            float zx = zToX(pub.z);
            for (float y = area.y + 10; y < area.yMax - 6; y += 22)
                Ui.Rect(new Rect(zx - 2, y, 4, 12), new Color(1f, 1f, 1f, 0.22f));

            // 士兵：每一波從自己主城往戰線推進
            double tickFrac = pub.t % Balance.WarTick;
            float march = (float)(tickFrac / Balance.WarTick);
            DrawSoldiers(area, pub, 0, area.x + castleW * 0.9f, zx, groundY, unitH, march, now);
            DrawSoldiers(area, pub, 1, area.xMax - castleW * 0.9f, zx, groundY, unitH, march, now);

            // 炸膛 / 命中特效
            for (int i = 0; i < fx.Count; i++)
            {
                var e = fx[i];
                float age = now - e.time;
                if (age > 1.1f) continue;
                float k = age / 1.1f;
                if (e.kind == "backfire")
                {
                    float bx = e.a == 0 ? zx - 30 : zx + 30;
                    float s = Mathf.Lerp(30, unitH * 1.5f, k);
                    var burst = ArtCatalog.Shape("burst");
                    Ui.Tex(new Rect(bx - s * 0.5f, groundY - s * 0.9f, s, s), burst,
                        new Color(1f, 0.55f, 0.15f, 1f - k));
                    Ui.Tex(new Rect(bx - s * 0.3f, groundY - s * 0.7f, s * 0.6f, s * 0.6f), burst,
                        new Color(1f, 0.95f, 0.6f, (1f - k) * 0.9f));
                }
                else if (e.kind == "siege")
                {
                    bool redSide = e.a == 0;
                    float cx = redSide ? area.x + castleW * 0.5f + shakeR : area.xMax - castleW * 0.5f + shakeB;
                    float s = Mathf.Lerp(20, castleW * 0.7f, k);
                    var burst = ArtCatalog.Shape("burst");
                    Ui.Tex(new Rect(cx - s * 0.5f, groundY - castleW * 0.6f - s * 0.5f, s, s), burst,
                        new Color(1f, 0.75f, 0.3f, 1f - k));
                }
            }

            // 進攻方向提示
            float push = (float)System.Math.Sign(pub.z - 50);
            if (Mathf.Abs(pub.z - 50) > 4)
            {
                string arrow = push > 0 ? ">>>" : "<<<";
                Ui.Label(new Rect(area.x, area.y + 4, area.width, 34), arrow, 26, new Color(1f, 1f, 1f, 0.25f), TextAnchor.MiddleCenter);
            }
        }

        private static float SiegeShake(SimSnapshotDto pub, int faction, float now)
        {
            bool sieged = faction == 0 ? pub.z <= Balance.CastleRedZ : pub.z >= Balance.CastleBlueZ;
            if (!sieged) return 0f;
            return Mathf.Sin(now * 45f) * 4f;
        }

        private static void DrawSoldiers(Rect area, SimSnapshotDto pub, int faction,
            float homeX, float frontX, float groundY, float unitH, float march, float now)
        {
            int count = 2;
            float dir = faction == 0 ? 1f : -1f;
            var tex = ArtCatalog.For("Battle", "soldier", "soldier");
            Color tint = faction == 0 ? Ui.Red : Ui.Blue;
            float w = unitH * 0.52f;
            float h = unitH * 0.72f;

            for (int i = 0; i < count; i++)
            {
                float lag = i * 0.14f;
                float p = Mathf.Clamp01(march * 1.15f - lag);
                float x = Mathf.Lerp(homeX, frontX, p);
                float bob = Mathf.Sin((now * 9f) + i * 2f) * 3f;
                Ui.Tex(new Rect(x - w * 0.5f, groundY - h + bob, w, h), tex, tint);
                var flag = ArtCatalog.Shape(faction == 0 ? "flag_tri" : "flag_square");
                Ui.Tex(new Rect(x - 10, groundY - h - 14 + bob, 20, 14), flag, tint);
                _ = dir;
            }
        }
    }
}
