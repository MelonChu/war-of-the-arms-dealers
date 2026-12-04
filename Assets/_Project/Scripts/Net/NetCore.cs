// 連線層共用：封包格式（長度前綴 + UTF-8 JSON）與所有 DTO。
// 用 Unity 內建的 JsonUtility，不需要任何外部套件。
using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Profiteer.Net
{
    public static class Framing
    {
        public static void WriteFrame(Stream s, string json)
        {
            byte[] payload = Encoding.UTF8.GetBytes(json);
            byte[] head = BitConverter.GetBytes(payload.Length);
            s.Write(head, 0, 4);
            s.Write(payload, 0, payload.Length);
            s.Flush();
        }

        /// <summary>回傳 null 表示連線結束。</summary>
        public static string ReadFrame(Stream s)
        {
            byte[] head = new byte[4];
            if (!ReadExact(s, head, 4)) return null;
            int len = BitConverter.ToInt32(head, 0);
            if (len <= 0 || len > 8 * 1024 * 1024) return null;
            byte[] payload = new byte[len];
            if (!ReadExact(s, payload, len)) return null;
            return Encoding.UTF8.GetString(payload);
        }

        private static bool ReadExact(Stream s, byte[] buf, int count)
        {
            int got = 0;
            while (got < count)
            {
                int n;
                try { n = s.Read(buf, got, count - got); }
                catch { return false; }
                if (n <= 0) return false;
                got += n;
            }
            return true;
        }
    }

    [Serializable]
    public class NetMsg
    {
        public string t;
        public string body;
    }

    [Serializable]
    public class CommandDto
    {
        public string cmd;
        public int i1, i2, i3;
        public bool b1;
        public int[] arr;
    }

    [Serializable]
    public class LobbyDto
    {
        public bool started;
        public int[] ids;
        public string[] names;
    }

    [Serializable]
    public class OrderDto
    {
        public int id;
        public int seller;
        public int faction;
        public int bp;
        public int price;
        public float age;
    }

    [Serializable]
    public class PlayerPubDto
    {
        public int id;
        public string name;
        public int cash;
        public float blR, blB, shield;
        public bool online;
        public bool surrendered;
        // 結算前一律 0（債券是私密資訊），對局結束才公開勝方債券張數，
        // 讓結算畫面能顯示「現金 + 債券」的組成。
        public int bondWin;

        // ---- v2.7 隱藏個人任務 ----
        // 對局中一律 0 / null（任務是私密的，和假貨旗標同等嚴格）；
        // 只有 sim.Finished 之後才由主機一次性填進來，供結算畫面揭露。
        // 只送 id / 對象 / 達成了沒 —— 文字由客機自己用 Loc 組（才不會跟著主機的語言跑）。
        public int mBonus;      // 任務獎金
        public int mDone;       // 達成幾張
        public int[] mId;       // 三張卡的 MissionId
        public int[] mGot;      // 三張卡的達成狀態（1 = 達成）
        public int[] mTarget;   // 三張卡的對象（-1 / 0,1 陣營 / 玩家 id）
    }

    /// <summary>v2.7 任務卡（只走定向私密快照，絕不進公開快照）。</summary>
    [Serializable]
    public class MissionDto
    {
        public int id;        // MissionId
        public int tier;      // 1..3
        public int target;    // -1 無 / 0,1 陣營 / >=0 玩家 id
        public int need;      // 數字門檻
        public int need2;     // 第二門檻（0 = 沒有）
        public int cur;       // 目前進度
        public bool done;
        public bool locked;   // true = ✅ 達成即鎖定；false = 🎲 看最後結果
    }

    [Serializable]
    public class ItemDto
    {
        public int id;
        public int bp;
        public bool fake;
        public int state;   // 0 倉庫 / 1 掛單中 / 2 暗標鎖定
    }

    [Serializable]
    public class CraftDto
    {
        public int bp;
        public int slot;
        public bool fake;
        public float remain;
        public float total;
    }

    [Serializable]
    public class SimSnapshotDto
    {
        public double t;
        public int phase;
        public bool finished;
        public int winner;          // -1 停戰
        public float hpR, hpB, hpRMax, hpBMax, z;
        public int op0, op1, op2;
        public int arsenalR, arsenalB;
        public int[] matStock;
        public int[] matMax;
        public int[] matPrice;
        public OrderDto[] orders;
        public PlayerPubDto[] players;
        public int bondR, bondB;        // 真實買入價
        public int bondRs, bondBs;      // 顯示價（可能被謠言篡改）
        public int buyPowR, buyPowB;    // 0..2 購買力
        public float distR, distB;      // 吃緊程度（算付價上限用）
        public int sealedActive, sealedEventId, sealedFaction, sealedBp, sealedQty, sealedBudget;
        public float sealedRemain;
        public bool sprintActive;
        public int[] ranking;
        public string[] events;

        // ---- v2.4 當期急需（主機每 0.1 秒一起廣播，零額外封包）----
        public int redUrgentBp, redUrgentTag;
        public float redUrgentTimer;
        public int blueUrgentBp, blueUrgentTag;
        public float blueUrgentTimer;

        // ---- v2.5 戰爭市場（規格 v2.5_WarMarket.md §7.2）----
        // ⚠️ 只放「種類」與「剩餘秒數」，絕不放注資者／破壞者的 playerId（匿名，§10.1 第 13 條）
        public int fundItemR, fundItemB;        // 該國正在生效的注資項目（-1 無；優先顯示 軍餉>城防>徵兵）
        public float fundLeftR, fundLeftB;
        public int[] fundCostR, fundCostB;      // 三個注資項目「按下去的實際價格」（含連注遞增，主機算好）
        public int wsabItemR, wsabItemB;        // 該國正在被哪種破壞（-1 無）
        public float wsabLeftR, wsabLeftB;
        public int exclOwnerR, exclOwnerB;      // 獨家權得標者 uid（-1 無；公開指名）
        public float exclLeftR, exclLeftB;
        public int exclAucFaction;              // 拍賣中的標的（-1 沒在拍）
        public int exclAucMin;                  // 底價
        public float exclAucRemain;
        public int exclAucId;                   // 這次拍賣的編號（出價時帶回）
    }

    [Serializable]
    public class PrivDto
    {
        public int id;
        public int cash;
        public int[] mats;
        public int[] bonds;
        public int[] caps;
        public int[] vol;
        public float[] susp;
        public float[] bl;
        public float shield;
        public float cd;
        public float sabotageCdRemain;
        public ItemDto[] items;
        public CraftDto[] crafts;
        public int slots;
        public int ordersUsed;
        public int spyTarget;
        public int spyR, spyB;
        public float spyRemain;
        public int sealedSubmittedEvent;
        public float reliefIn;

        // ---- v2.5 戰爭市場 ----
        public float fundCdRemain;      // 注資個人冷卻
        public float wsabCdRemain;      // 破壞個人冷卻
        public int exclMyBidR;          // 我對紅國這一標出過的價（0 = 沒投）— 私密
        public int exclMyBidB;

        // ---- v2.7 隱藏個人任務（私密：只有本人拿得到）----
        public MissionDto[] missions;
        public int mBonus;              // 結算後的任務獎金（對局中 = 0）
        public int mDone;               // 結算後達成的張數
    }

    public static class Json
    {
        public static string To<T>(T obj) { return JsonUtility.ToJson(obj); }

        public static T From<T>(string s) where T : class
        {
            if (string.IsNullOrEmpty(s)) return null;
            try { return JsonUtility.FromJson<T>(s); }
            catch (Exception e) { Debug.LogWarning("[Net] JSON 解析失敗：" + e.Message); return null; }
        }
    }
}
